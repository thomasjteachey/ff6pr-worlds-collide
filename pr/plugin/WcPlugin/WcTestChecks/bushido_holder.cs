// The bushido_holder check (2026-12-10, a Moogle Cup player): with Bushido on someone other than Cyan (seed
// r8spo3v65wxh: Edgar), Bushido "still requires a katana". Here: the holder joins, and the game's own question
// (CommandUtility.IsAvailable) is asked for the holder with what it holds, with a dagger, before and after it
// knows a technique, on the field and in a battle.
using System;
using System.Collections.Generic;
using System.Linq;
using Last.Battle;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> Plan_bushido_holder(string name)
        {
            const int Dagger = 95;
            Last.Data.User.OwnedCharacterData Holder() =>
                Last.Management.UserDataManager.Instance()?.GetPartyMemberData()?.ToArray()
                    .FirstOrDefault(c => c != null && StartSkills.Has(c, StartSkills.Bushido));
            string Ask(string stage, Last.Data.User.OwnedCharacterData c, bool withParty)
            {
                var cmd = Last.Data.Master.MasterManager.Instance?.GetData<Last.Data.Master.Command>(StartSkills.Bushido);
                var um = Last.Management.UserDataManager.Instance();
                var held = new List<string>();
                if (c.EquipmentData != null)
                    foreach (var kv in c.EquipmentData)
                        if (kv.Value != null && kv.Value.ContentId > 0) held.Add($"{kv.Key}:{kv.Value.ContentId}");
                var known = StartSkills.Known(c, 124, 131);
                string answer;
                try
                {
                    answer = withParty
                        ? Last.Systems.CommandUtility.IsAvailable(c, cmd,
                            um.GetPartyMemberData().Cast<Il2CppSystem.Collections.Generic.IEnumerable<Last.Data.User.OwnedCharacterData>>(),
                            um.GetOwnedItemsClone().Cast<Il2CppSystem.Collections.Generic.IEnumerable<Last.Data.User.OwnedItemData>>()).ToString()
                        : Last.Systems.CommandUtility.IsAvailable(c, cmd, null, null).ToString();
                }
                catch (Exception e) { answer = e.GetType().Name; }
                var line = $"bushido_holder ({stage}): {c.Name} (status {c.characterStatusId}) holds [{string.Join(" ", held)}], knows [{string.Join(",", known)}]: Bushido available {answer}";
                Plugin.L.LogInfo("[wc test] " + line);
                return answer;
            }
            // the holder with a dagger in its weapon hand (restored after)
            string WithDagger(string stage, Last.Data.User.OwnedCharacterData c, bool withParty)
            {
                var dagger = Last.Management.UserDataManager.Instance()?.GetOwnedItemsClone()?.ToArray().FirstOrDefault(i => i != null && i.ContentId == Dagger);
                if (dagger == null || c.EquipmentData == null) return "no dagger";
                var hand = c.EquipmentData.ContainsKey((Last.Defaine.EquipSlotType)1) ? (Last.Defaine.EquipSlotType)1 : default;
                var own = c.EquipmentData.ContainsKey(hand) ? c.EquipmentData[hand] : null;
                try { c.EquipmentData[hand] = dagger; return Ask(stage + ", dagger in hand", c, withParty); }
                finally { if (own != null) c.EquipmentData[hand] = own; }
            }
            return new List<(float, Func<bool>)>
            {
                (2f, () =>
                {
                    Check(WcSeeds.Active?.Flags?.Split(' ').Contains("-stra") ?? false, "bushido_holder: the seed has -stra");
                    // the seed's Bushido holder: the one whose master command list has Bushido (r8spo3v65wxh: Edgar, 5)
                    if (Holder() == null) WcEvents.Join(5);
                    return true;
                }),
                (3f, () =>
                {
                    var h = Holder();
                    Check(h != null, $"bushido_holder: a party member holds Bushido ({h?.Name})");
                    if (h == null) return false;
                    Plugin.L.LogInfo($"[wc test] bushido_holder: Runic/Bushido weapons {WcItems.LastWeapons}; skills {WcSkills.LastSync}");
                    // the SNES's learners are the command's holders (WC's learners table): the holder joins knowing the
                    // techniques of its level (Fang at 1), so Bushido is usable with any weapon (-stra)
                    var known = StartSkills.Known(h, 124, 131);
                    Check(known.Contains(124), $"bushido_holder: {h.Name} (level {h.Parameter?.BaseLevel}) joins knowing Bushido techniques [{string.Join(",", known)}]");
                    var own = Ask("field, as joined", h, false);
                    var dagger = WithDagger("field, as joined", h, false);
                    Check(own == "True" && dagger == "True", $"bushido_holder: the holder may use Bushido with any weapon (own {own}, dagger {dagger})");
                    // Cyan, no longer a learner in this seed, learns none by level
                    var cyan = StartSkills.Owned().FirstOrDefault(c => c.characterStatusId == 3);
                    Plugin.L.LogInfo($"[wc test] bushido_holder: Cyan owned {cyan != null}, knows [{(cyan == null ? "" : string.Join(",", StartSkills.Known(cyan, 124, 131)))}]");
                    WcBattles.Queue(7);
                    return true;
                }),
                (8f, () =>
                {
                    var h = Holder();
                    if (h == null) return false;
                    var own = Ask("in battle", h, true);
                    var dagger = WithDagger("in battle", h, true);
                    Check(own == "True" && dagger == "True", $"bushido_holder (in battle): own {own}, dagger {dagger}");
                    return false;
                }),
            };
        }
    }
}
