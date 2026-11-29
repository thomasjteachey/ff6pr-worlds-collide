// The mp_numbers check: MP damage and MP healing popups in their own colours (the kit's SnesMpNumbers; every
// FF6 mod since 2026-11-28). A real battle, then an MP damage and an MP healing popup made the way the game's
// BattleBasicFunction makes them; a moment later their images must carry the colours.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> Plan_mp_numbers(string name)
        {
            return new List<(float, Func<bool>)>
            {
                (0, () => { WcBattles.Queue(7); return true; }),
                (8, () =>
                {
                    var made = PrKit.Ff6.SnesMpNumbers.Make();
                    Plugin.L.LogInfo("[wc test] " + made);
                    Check(made.Contains("damage True, healing True"), "mp_numbers: " + made);
                    return true;
                }),
                (0.5f, () =>
                {
                    var report = PrKit.Ff6.SnesMpNumbers.Report();
                    Plugin.L.LogInfo("[wc test] " + report);
                    Check(Regex.IsMatch(report, @"MP damage popup: [1-9]\d* of \d+ digit materials coloured") &&
                          Regex.IsMatch(report, @"MP healing popup: [1-9]\d* of \d+ digit materials coloured"), "mp_numbers: " + report);
                    return true;
                }),
            };
        }
    }
}
