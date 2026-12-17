// The minimap check (2026-12-09): what the world map's minimap is made of (WC's -wmhc, "high contrast world
// minimap"), with pictures before and after WcMinimap.
using System;
using System.Collections.Generic;
using Last.UI;
using PrKit;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> Plan_minimap(string name)
        {
            return new List<(float, Func<bool>)>
            {
                (2f, () => { WcMinimap.Off = true; Check(WcEvents.GotoMap(WcEvents.WobMap, 1), "minimap: to the World of Balance map"); return true; }),
                (8f, () =>
                {
                    var maps = UnityEngine.Object.FindObjectsOfType<GpsOverlayController>();
                    Check(maps.Length > 0, $"minimap: {maps.Length} GpsOverlayController(s)");
                    foreach (var m in maps) Plugin.L.LogInfo("[wc test] minimap before: " + WcMinimap.Describe(m));
                    TestShot("minimap_before");
                    WcMinimap.Off = false;
                    foreach (var m in maps) WcMinimap.Apply(m);
                    return true;
                }),
                (3f, () =>
                {
                    foreach (var m in UnityEngine.Object.FindObjectsOfType<GpsOverlayController>()) Plugin.L.LogInfo("[wc test] minimap after: " + WcMinimap.Describe(m));
                    TestShot("minimap_after");
                    Check(WcMinimap.Last.StartsWith("high contrast"), $"minimap: {WcMinimap.Last}");
                    foreach (var m in UnityEngine.Object.FindObjectsOfType<GpsOverlayController>())
                        Check(WcMinimap.Describe(m).Contains("_hc;"), "minimap: the opaque high contrast picture is shown");
                    return false;
                }),
            };
        }

        // 0.6.72: with another plugin deciding (Extra Options' High Contrast Map), the minimap follows that setting over
        // -wmhc, and two plugins drawing it share one copy (0.6.71 with EO's switch on: each copied the other's copy
        // again, gps_overlay_0_hc_hc_hc..., and the world map lagged)
        static List<(float, Func<bool>)> Plan_minimap_decides(string name)
        {
            return new List<(float, Func<bool>)>
            {
                (2f, () => { Check(WcEvents.GotoMap(WcEvents.WobMap, 1), "minimap: to the World of Balance map"); return true; }),
                (10f, () =>
                {
                    var decider = AppDomain.CurrentDomain.GetData("prkit.minimap.hc.decider") as Func<bool>;
                    bool flag = HighContrastMinimap.Current(), want = decider != null ? decider() : flag;
                    Plugin.L.LogInfo($"[wc test] minimap decides: decider {(decider != null ? decider().ToString() : "none")}, -wmhc {flag}, want high contrast {want}");
                    var maps = UnityEngine.Object.FindObjectsOfType<GpsOverlayController>();
                    Check(maps.Length > 0, $"minimap: {maps.Length} GpsOverlayController(s)");
                    foreach (var m in maps)
                    {
                        var d = WcMinimap.Describe(m);
                        Plugin.L.LogInfo("[wc test] minimap shown: " + d);
                        Check(d.Contains("_hc;") == want, $"minimap: high contrast {want}, as decided");
                        Check(!d.Contains("_hc_hc"), "minimap: one high contrast copy, not a copy of a copy");
                    }
                    TestShot("minimap_decides");
                    return false;
                }),
            };
        }
    }
}
