// The pr_combat check's plan: a -prc seed (WcPrCombat) fights by the PR's own rules, every SNES rule WC puts back off.
using System;
using System.Collections.Generic;
using Last.Battle;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> Plan_pr_combat(string name)
        {
            return new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    Check(WcPrCombat.On, $"pr_combat: the seed's flags have -prc ({WcSeeds.Active?.Flags})");
                    var plus = PrKit.Ff6.SnesHitRates.Names(CalcExecuteFF6.HitRatePlusConditions);
                    Check(plus.Contains("Temptation"), $"pr_combat: the x1.25 hit-rate list is the PR's, with Charm: {plus}");
                    Check(!PrKit.Ff6.SnesAtb.On(), "pr_combat: the kit's SNES ATB is off");
                    Check(!PrKit.Ff6.SnesStatusTicks.Active, "pr_combat: the kit's SNES status ticks are off");
                    Check(!PrKit.Ff6.SnesAutobattle.On(), "pr_combat: the kit's SNES auto-battle is off");
                    var odds = PrKit.Ff6.SnesUmaro.Check();
                    Plugin.L.LogInfo(odds);
                    Check(odds.Contains("the game's own"), "pr_combat: Umaro's odds " + odds);
                    WcBattles.Queue(7);
                    return true;
                }),
                (8, () =>
                {
                    var battle = BattlePlugManager.Instance();
                    Check(battle != null && battle.IsBattle(), "pr_combat: a battle runs");
                    foreach (var line in new[] { PrKit.Ff6.SnesUmaro.TossSelfTest(), PrKit.Ff6.SnesRelicPenalties.SelfTest(),
                                                 PrKit.Ff6.SnesSuplex.SelfTest() })
                    {
                        Plugin.L.LogInfo("[wc test] " + line);
                        Check(line != null && line.EndsWith(": off"), "pr_combat: " + line);
                    }
                    return true;
                }),
            };
        }
    }
}
