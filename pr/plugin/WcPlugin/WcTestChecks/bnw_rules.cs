// The bnw_rules check's plan: a seed made with -bnw ("Use BNW rules", WcBnwRules) plays by Brave New World's rules.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Last.Battle;
using Last.Data.Master;
using Last.Management;
using UnityEngine;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> Plan_bnw_rules(string name)
        {
            // the seed's tables carry BNW's cells (tools/wc_bnw_overlay.py: Fire 32 costs 18 MP at power 25 in BNW,
            // vanilla 4 / 22), the switch follows the seed's flags, BNW's ATB numbers and enemy AI are the ones in use,
            // and a battle runs on BNW's formulas (its damage log grows)
            long logAt = 0;
            string log = Path.Combine(BepInEx.Paths.BepInExRootPath, "bnw_damage.csv");
            long Lines()
            {
                if (!File.Exists(log)) return 0;
                using var s = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);   // the game keeps it open
                using var r = new StreamReader(s);
                long n = 0;
                while (r.ReadLine() != null) n++;
                return n;
            }
            return new List<(float, Func<bool>)>
            {
                (0f, (Func<bool>)(() =>
                {
                    Check(WcBnwRules.Installed, $"bnw_rules: BNW's rules installed ({WcBnwRules.Error})");
                    Check(WcBnwRules.HasFlag(WcSeeds.Active?.Flags), $"bnw_rules: the seed has -bnw ({WcSeeds.Active?.Flags})");
                    Check(WcBnwRules.On, "bnw_rules: BNW's rules on");
                    var fire = MasterManager.Instance.GetData<Ability>(32);
                    Check(fire != null && fire.UseValue == 18 && fire.StandardValue == 25,
                          $"bnw_rules: Fire = BNW's ({fire?.UseValue} MP, power {fire?.StandardValue})");
                    Check(SnesAtbRules.NormalK == BraveNewWorld.Rules.BnwAtb.NormalK,
                          $"bnw_rules: ATB K = BNW's ({SnesAtbRules.NormalK} vs {BraveNewWorld.Rules.BnwAtb.NormalK})");
                    var ai = SnesAiHost.Mod;
                    Check(ai != null && ai.GetType().FullName.Contains("BnwEnemyAi"), $"bnw_rules: enemy AI = BNW's ({ai?.GetType().FullName})");
                    logAt = Lines();
                    WcBattles.Queue(7);
                    return true;
                })),
                (8f, (Func<bool>)(() =>
                {
                    var b = BattlePlugManager.Instance();
                    Check(b != null && b.IsBattle(), "bnw_rules: in battle");
                    Last.UI.BattleUIManager.Instance?.SetIsAuto(true);
                    return true;
                })),
                (20f, (Func<bool>)(() =>
                {
                    long n = Lines() - logAt;
                    Check(n > 0, $"bnw_rules: BNW's damage log took {n} hits");
                    Plugin.L.LogInfo($"[wc test] bnw_rules: {n} hits logged, AI {SnesAiHost.Mod?.GetType().Name}");
                    return true;
                })),
            };
        }
    }
}
