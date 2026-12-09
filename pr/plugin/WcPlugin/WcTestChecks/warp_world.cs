// The warp_world check (2026-12-09): Warp / Warp Stones take a WC party back to the world map cell it left it from.
using System;
using System.Collections.Generic;
using Last.Management;
using Last.Map;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        // WcWarp: on the World of Balance map, then into Tzen (132) the way an exit does (EventGotoMap); a dungeon
        // point stacked there (TelepoCacheLogic.StackCache, the game's own) starts the stack with the world map cell;
        // then the map change Warp's CastTelepo 0 makes from the stack's bottom item lands on that cell, on map 1.
        static List<(float, Func<bool>)> Plan_warp_world(string name)
        {
            UnityEngine.Vector3? leftAt = null;
            ITelepoCacheAccessor Cache() => global::PrKit.FieldMaps.Controller?.Cast<IMapAccessor>()?.GetTelepoCasheAccessor();
            return new List<(float, Func<bool>)>
            {
                (2f, () => { Check(WcEvents.GotoMap(WcEvents.WobMap, 1), "warp_world: to the World of Balance map"); return true; }),
                (8f, () =>
                {
                    leftAt = WcEvents.PlayerCell();
                    Check(UserDataManager.Instance()?.CurrentMapId == WcEvents.WobMap && leftAt.HasValue, $"warp_world: on map 1 at {leftAt}");
                    Check(WcEvents.GotoMap(132, 1), "warp_world: into Tzen (map 132)");
                    return true;
                }),
                (8f, () =>
                {
                    Check(WcWarp.Last.StartsWith("left world map 1"), $"warp_world: the departure noted: {WcWarp.Last}");
                    var cache = Cache();
                    if (cache == null) { Check(false, "warp_world: the field's telepo cache"); return false; }
                    cache.RemoveAll();
                    var logic = Serial.ProviderManager.Instance?.TelepoCacheLogic;
                    logic.StackCache(cache, 132, 1, 132, 1);
                    var bottom = cache.GetCacheSize() > 0 ? cache.GetCacheItem(0) : null;
                    int want = leftAt.HasValue ? WcWarp.Encode(leftAt.Value) : -1;
                    Check(cache.GetCacheSize() == 2 && bottom?.MapId == WcEvents.WobMap && bottom?.PointInObjectId == want,
                          $"warp_world: the stack ({cache.GetCacheSize()} items) starts with map {bottom?.MapId} point {bottom?.PointInObjectId} (want 1, {want})");
                    // Warp: CastTelepo 0 = NextMapData(the bottom item) and the map change
                    var ep = UnityEngine.Object.FindObjectOfType<MainGame>()?.eventProcedure;
                    var ld = new LoadData();
                    ld.NextMapData(bottom.MapId, bottom.PointInObjectId, (ViewType)0);
                    Check(ld.MapId == WcEvents.WobMap && ld.TransportationId == 1, $"warp_world: the load data: map {ld.MapId}, transportation {ld.TransportationId} ({WcWarp.Last})");
                    ep?.EventGotoMap(ld, false, false);
                    return true;
                }),
                (8f, () =>
                {
                    var at = WcEvents.PlayerCell();
                    bool same = at.HasValue && leftAt.HasValue && Math.Abs(at.Value.x - leftAt.Value.x) < 0.5f && Math.Abs(at.Value.y - leftAt.Value.y) < 0.5f;
                    Check(UserDataManager.Instance()?.CurrentMapId == WcEvents.WobMap && same,
                          $"warp_world: landed on map {UserDataManager.Instance()?.CurrentMapId} at {at} (left from {leftAt})");
                    return false;
                }),
            };
        }
    }
}
