// The worn_regen check's plan (WC 0.6.64): Regen from equipment ticks on the SNES status clock.
using System;
using System.Collections.Generic;
using System.Linq;
using Last.Battle;
using Last.Management;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        // The kit's SnesStatusTicks read only a fighter's current statuses, not its worn ones (equipment's Auto-Regen
        // sits in the equipment list), so a worn Regen never ticked and never healed (BNW 0.26.102, the user's Deck
        // 2026-12-11). The party's first member wears content 288 (armor 92, Regen in WC's data) through the equip
        // menu's own path; formation 7 with the monsters stopped (HP held), Active mode on auto, the wearer at a quarter of its HP.
        // Checked: Regen among the wearer's statuses as the game counts them, the clock reading it, Regen ticks at the
        // SNES's 8.519 s, and the wearer's HP up.
        static List<(float, Func<bool>)> Plan_worn_regen(string name)
        {
            const int Relic = 288, Slot = 5;
            const double Regen = 512 / 60.0988;
            int savedMode = -1, hpAt = 0;
            float t0 = 0;
            BattlePlayerData wearer = null;
            void Hold()
            {
                var foes = BattlePlugManager.Instance()?.GetEnemyUnits();
                if (foes == null) return;
                foreach (var e in foes)
                {
                    var ep = e?.BattleUnitDataInfo?.Parameter;
                    if (ep == null) continue;
                    if (!(ep.CurrentConditionList?.ToArray().Any(c => c != null && c.ConditionType == 17) ?? false))
                        BattleUtility.AddCondition(e, (Last.Defaine.ConditionType)17);
                    if (ep.BaseMaxHp < 60000) ep.BaseMaxHp = 60000;   // the party is on auto: the monsters stay
                    ep.CurrentHP = 60000;
                }
            }
            void Restore()
            {
                var cfg = UserDataManager.Instance()?.Config;
                if (cfg != null && savedMode >= 0) cfg.BattleModeIndex = savedMode;
            }
            var steps = new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    var udm = UserDataManager.Instance();
                    var first = udm?.GetPartyMemberData();
                    var m = first != null && first.Count > 0 ? udm.OwnedCharacterList.ToArray().FirstOrDefault(o => o != null && o.Id == first[0].Id) : null;
                    if (m == null) { Check(false, "worn_regen: a party member to wear the relic"); return false; }
                    var item = udm.SearchOwnedItem(Relic);
                    if (item == null) { new OwnedItemClient().AddOwnedItem(Relic, 1); item = udm.SearchOwnedItem(Relic); }
                    new OwnedCharacterClient().SetEquip(m.Id, (Last.Defaine.EquipSlotType)Slot, item, false, false);
                    m.UpdateEquipParameter();
                    var eq = m.EquipmentData;
                    var key = (Last.Defaine.EquipSlotType)Slot;
                    Check(eq != null && eq.ContainsKey(key) && eq[key]?.ContentId == Relic, $"worn_regen: {m.Name} wears content {Relic}");
                    WcBattles.Queue(7);
                    return true;
                }),
                (8, () =>
                {
                    var battle = BattlePlugManager.Instance();
                    var cfg = UserDataManager.Instance()?.Config;
                    wearer = battle?.GetPlayerUnits()?.ToArray().FirstOrDefault(u => u != null);
                    if (battle == null || !battle.IsBattle() || cfg == null || wearer == null) { Check(false, "worn_regen: in battle"); return false; }
                    Check(SnesStatusTicks.Active, "worn_regen: the status clock is on (a WC seed)");
                    var worn = wearer.BattleUnitDataInfo.GetConfirmedConditionType()?.ToArray().Select(t => (int)t).ToList() ?? new List<int>();
                    bool current = wearer.BattleUnitDataInfo.Parameter.CurrentConditionList?.ToArray().Any(c => c != null && c.ConditionType == 25) ?? false;
                    Check(worn.Contains(25), $"worn_regen: Regen among the wearer's statuses ({string.Join(",", worn)}; in the current list too: {current})");
                    Check((SnesStatusTicks.Read(wearer) & SnesStatus.Regen) != 0, $"worn_regen: the clock reads Regen ({SnesStatusTicks.Read(wearer)})");
                    savedMode = cfg.BattleModeIndex;
                    cfg.BattleModeIndex = 0;   // Active
                    Last.UI.BattleUIManager.Instance?.SetIsAuto(true);   // a headless battle's time stands still without auto
                    Hold();
                    var p = wearer.BattleUnitDataInfo.Parameter;
                    p.CurrentHP = Math.Max(1, p.ConfirmedMaxHp() / 4);
                    hpAt = p.CurrentHP;
                    SnesStatusTicks.Log.Clear();
                    t0 = SnesStatusTicks.BattleTime;
                    return true;
                }),
            };
            for (int i = 0; i < 90; i++)
                steps.Add((1, () =>
                {
                    var battle = BattlePlugManager.Instance();
                    if (battle == null || !battle.IsBattle()) { Check(false, "worn_regen: the battle ended early"); Restore(); return false; }
                    Hold();
                    if (SnesStatusTicks.BattleTime - t0 < 30) return true;
                    var ts = SnesStatusTicks.Log.Where(x => x.Slot == 0 && x.Kind == "Regen").Select(x => (double)x.Time).ToList();
                    var gaps = ts.Zip(ts.Skip(1), (a, b) => b - a).ToList();
                    Check(ts.Count >= 3 && gaps.All(g => Math.Abs(g - Regen) < 0.1),
                          $"worn_regen: worn Regen ticks every {Regen:0.000} s ({ts.Count}: {string.Join(" ", gaps.Select(g => g.ToString("0.000")))})");
                    int hp = wearer.BattleUnitDataInfo.Parameter.CurrentHP;
                    Check(hp > hpAt, $"worn_regen: the wearer healed ({hpAt} -> {hp})");
                    Restore();
                    return false;
                }));
            steps.Add((1, () => { Check(false, "worn_regen: didn't finish in 90 s"); Restore(); return false; }));
            return steps;
        }
    }
}
