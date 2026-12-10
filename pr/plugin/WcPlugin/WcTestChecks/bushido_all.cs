// The bushido_all check (2026-12-09): WC's -stra (SwdTech Runic All) keeps every weapon allowed for Bushido and
// Runic through a new game, a battle and a map change, asked for the seed's Bushido holder (Cyan until 0.6.49).
using System;
using System.Collections.Generic;
using System.Linq;
using Last.Battle;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        // A Moogle Cup player (2026-12-09): "Moogle Cup flags set the SwdTech All (Bushido All) flag, but Bushido still
        // requires a katana." The game asks KillingSwordProvider.IsValidKillingSword(the weapon's content id) from
        // CommandUtility.IsAvailable (decompiled tools/decomp/wc_bushido_all); WcItems.Apply fills the provider's list
        // from the seed. Here: the provider's answer for a dagger (94, not a vanilla Bushido weapon) and the list's size
        // at each stage.
        static List<(float, Func<bool>)> Plan_bushido_all(string name)
        {
            const int Dagger = 94;
            string Read(string stage)
            {
                var pm = Serial.ProviderManager.Instance;
                var ks = pm?.KillingSwordProvider;
                var bm = pm?.BlockMagicSwordProvider;
                int kc = ks?.serialData?.TryCast<Serial.FF6.Management.KillingSwordData>()?.ValidWeaponContentId?.Count ?? -1;
                int bc = bm?.serialData?.TryCast<Serial.FF6.Management.BlockMagicSwordData>()?.ValidWeaponContentId?.Count ?? -1;
                bool k = ks != null && ks.IsValidKillingSword(Dagger);
                bool r = bm != null && bm.IsValidBlockMagicSword(Dagger);
                string line = $"bushido_all ({stage}): Bushido list {kc}, Runic list {bc}; dagger {Dagger}: Bushido {k}, Runic {r}";
                Check(kc == 90 && bc == 90 && k && r, line);
                return line;
            }
            return new List<(float, Func<bool>)>
            {
                // the seed's Bushido holder in the party (seed r8spo3v65wxh: Edgar, who learns the techniques by level since
                // 0.6.49; Cyan learns none there)
                (2f, () =>
                {
                    var members = Last.Management.UserDataManager.Instance()?.GetPartyMemberData()?.ToArray();
                    if (members != null && !members.Any(c => c != null && PrKit.Ff6.StartSkills.Has(c, PrKit.Ff6.StartSkills.Bushido))) WcEvents.Join(5);
                    return true;
                }),
                (2f, () =>
                {
                    Check(WcSeeds.Active?.Flags?.Split(' ').Contains("-stra") ?? false, "bushido_all: the seed has -stra");
                    Read("new game");
                    // the game's own question, per party member (Last.Systems.CommandUtility.IsAvailable), with the
                    // weapons each holds (content ids)
                    var cmd = Last.Data.Master.MasterManager.Instance?.GetData<Last.Data.Master.Command>(12);
                    var party = Last.Management.UserDataManager.Instance()?.GetPartyMemberData();
                    if (cmd != null && party != null)
                        foreach (var c in party)
                        {
                            if (c == null) continue;
                            var held = new List<string>();
                            if (c.EquipmentData != null)
                                foreach (var kv in c.EquipmentData)
                                    if (kv.Value != null && kv.Value.ContentId > 0) held.Add($"{kv.Key}:{kv.Value.ContentId}");
                            string answer;
                            try { answer = Last.Systems.CommandUtility.IsAvailable(c, cmd, null, null).ToString(); }
                            catch (Exception e) { answer = e.GetType().Name; }
                            Plugin.L.LogInfo($"[wc test] bushido_all: {c.Name} (status {c.characterStatusId}) holds [{string.Join(" ", held)}]: Bushido available {answer}");
                        }
                    // the Bushido holder (knows techniques) with other weapons in hand: the party's, and each weapon in the bag
                    var cyan = party?.ToArray().FirstOrDefault(c => c != null && PrKit.Ff6.StartSkills.Has(c, PrKit.Ff6.StartSkills.Bushido));
                    if (cmd != null && cyan?.EquipmentData != null)
                    {
                        Last.Defaine.EquipSlotType hand = default;
                        Last.Data.User.OwnedItemData own = null;
                        foreach (var kv in cyan.EquipmentData)
                            if (kv.Value != null && Last.Data.Master.MasterManager.Instance.GetData<Last.Data.Master.Content>(kv.Value.ContentId)?.TypeId == 2) { hand = kv.Key; own = kv.Value; break; }
                        var tries = new List<Last.Data.User.OwnedItemData>();
                        foreach (var c in party) if (c != null && c != cyan && c.EquipmentData != null && c.EquipmentData.ContainsKey(hand)) tries.Add(c.EquipmentData[hand]);
                        var bag = Last.Management.UserDataManager.Instance()?.GetOwnedItemsClone();
                        if (bag != null) foreach (var it in bag) if (it != null && Last.Data.Master.MasterManager.Instance.GetData<Last.Data.Master.Content>(it.ContentId)?.TypeId == 2) tries.Add(it);
                        var rows = new List<string>();
                        bool allOk = true;
                        try
                        {
                            foreach (var it in tries)
                            {
                                if (it == null) continue;
                                cyan.EquipmentData[hand] = it;
                                bool ok = Last.Systems.CommandUtility.IsAvailable(cyan, cmd, null, null);
                                if (it.ContentId != 93) allOk &= ok;
                                rows.Add($"{it.ContentId}:{ok}");
                            }
                        }
                        finally { if (own != null) cyan.EquipmentData[hand] = own; }
                        Check(rows.Count > 1 && allOk, $"bushido_all: the holder's Bushido with each weapon in hand ({hand}; content:available) {string.Join(" ", rows)}");
                    }
                    WcBattles.Queue(7);
                    return true;
                }),
                (8f, () =>
                {
                    Read("in battle");
                    // the battle menu's question (BattleCommandSelectController -> CommandUtility.IsAvailable with the party
                    // and the bag): the holder with a dagger (95) in hand
                    var um = Last.Management.UserDataManager.Instance();
                    var party = um?.GetPartyMemberData();
                    var cyan = party?.ToArray().FirstOrDefault(c => c != null && PrKit.Ff6.StartSkills.Has(c, PrKit.Ff6.StartSkills.Bushido));
                    var dagger = um?.GetOwnedItemsClone()?.ToArray().FirstOrDefault(i => i != null && i.ContentId == 95);
                    var cmd = Last.Data.Master.MasterManager.Instance?.GetData<Last.Data.Master.Command>(12);
                    if (cyan?.EquipmentData == null || dagger == null || cmd == null) { Check(false, $"bushido_all (in battle): a Bushido holder {cyan != null}, a dagger {dagger != null}"); return true; }
                    var hand = cyan.EquipmentData.ContainsKey((Last.Defaine.EquipSlotType)1) ? (Last.Defaine.EquipSlotType)1 : default;
                    var own = cyan.EquipmentData[hand];
                    try
                    {
                        cyan.EquipmentData[hand] = dagger;
                        var members = party.Cast<Il2CppSystem.Collections.Generic.IEnumerable<Last.Data.User.OwnedCharacterData>>();
                        var items = um.GetOwnedItemsClone().Cast<Il2CppSystem.Collections.Generic.IEnumerable<Last.Data.User.OwnedItemData>>();
                        bool ok = Last.Systems.CommandUtility.IsAvailable(cyan, cmd, members, items);
                        Check(ok, $"bushido_all (in battle): the holder's Bushido with a dagger (95) in hand, the party and bag passed: {ok}");
                    }
                    finally { cyan.EquipmentData[hand] = own; }
                    return true;
                }),
                (2f, () =>
                {
                    var battle = BattlePlugManager.Instance();
                    var foes = battle != null && battle.IsBattle() ? battle.GetEnemyUnits() : null;
                    if (foes != null)
                        foreach (var e in foes)
                        {
                            var ep = e?.BattleUnitDataInfo?.Parameter;
                            if (ep == null || ep.CurrentHP <= 0) continue;
                            ep.CurrentHP = 0;
                            BattleUtility.AddCondition(e, (Last.Defaine.ConditionType)5);   // KO: a won fight
                        }
                    return true;
                }),
                (12f, () => { Read("after the battle"); Check(WcEvents.GotoMap(1, 1), "bushido_all: warp to the world map"); return true; }),
                (8f, () => { Read("after a map change"); WcSoftReset.TestHold = true; return true; }),
                // a soft reset to the title (the game rebuilds its data there; a save loaded from the title keeps it)
                Until(0, 45, () => WcSoftReset.Last == "title", () => $"bushido_all: back at the title ({WcSoftReset.Last})", () => WcSoftReset.TestHold = false),
                (8f, () => { Read("at the title after a soft reset"); return false; }),
            };
        }
    }
}
