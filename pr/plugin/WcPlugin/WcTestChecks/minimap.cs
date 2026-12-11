// The minimap check (2026-12-09): what the world map's minimap is made of (WC's -wmhc, "high contrast world
// minimap"), with pictures before and after WcMinimap.
using System;
using System.Collections.Generic;
using Last.UI;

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
    }
}
