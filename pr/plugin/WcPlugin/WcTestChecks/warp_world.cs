// The warp_world check (2026-12-09): Warp / Warp Stones take a WC party back to the world map where it left it.
// 2026-12-12 (issue 14): Warp's real script (sc_tlp), and the field must come back free: 0.6.39-0.6.66 sent Warp to a
// cell, and with the real script the map change never finished (this check called the map change itself then).
using System;
using System.Collections.Generic;
using Last.Management;
using Last.Map;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        // WcWarp: on a world map (warp_world: the World of Balance, point 1, then Tzen 132; warp_world_wor: the World
        // of Ruin, point 1, then Kohlingen 262) the way an exit does (EventGotoMap); a dungeon point stacked there
        // (TelepoCacheLogic.StackCache, the game's own) starts the stack with the world map's point-in nearest the
        // cell the party left from; then Warp's script (sc_tlp: CastTelepo 0) lands the party next to that cell,
        // the field free (no script left running).
        static List<(float, Func<bool>)> Plan_warp_world(string name)
        {
            bool wor = name.EndsWith("_wor");
            int world = wor ? WcEvents.WorMap : WcEvents.WobMap, town = wor ? 262 : 132;
            UnityEngine.Vector3? leftAt = null;
            ITelepoCacheAccessor Cache() => global::PrKit.FieldMaps.Controller?.Cast<IMapAccessor>()?.GetTelepoCasheAccessor();
            int Map() => UserDataManager.Instance()?.CurrentMapId ?? -1;
            return new List<(float, Func<bool>)>
            {
                (2f, () =>
                {
                    WcPractice.SetRuin(wor);
                    Check(WcEvents.GotoMap(world, 1), $"{name}: to world map {world}");
                    return true;
                }),
                (8f, () =>
                {
                    leftAt = WcEvents.PlayerCell();
                    Check(Map() == world && leftAt.HasValue, $"{name}: on map {world} at {leftAt}");
                    Check(WcEvents.GotoMap(town, 1), $"{name}: into map {town}");
                    return true;
                }),
                (8f, () =>
                {
                    Check(WcWarp.Last.StartsWith($"left world map {world}") && WcWarp.LeftPoint > 0 && WcWarp.LeftPoint < 1_000_000_000,
                          $"{name}: the departure noted: {WcWarp.Last}");
                    var cache = Cache();
                    if (cache == null) { Check(false, $"{name}: the field's telepo cache"); return false; }
                    cache.RemoveAll();
                    var logic = Serial.ProviderManager.Instance?.TelepoCacheLogic;
                    logic.StackCache(cache, town, 1, town, 1);
                    var bottom = cache.GetCacheSize() > 0 ? cache.GetCacheItem(0) : null;
                    Check(cache.GetCacheSize() == 2 && bottom?.MapId == world && bottom?.PointInObjectId == WcWarp.LeftPoint,
                          $"{name}: the stack ({cache.GetCacheSize()} items) starts with map {bottom?.MapId} point {bottom?.PointInObjectId} (want {world}, {WcWarp.LeftPoint})");
                    Check(WcEvents.RunScript("sc_tlp"), $"{name}: Warp (sc_tlp)");
                    return true;
                }),
                (12f, () =>
                {
                    var at = WcEvents.PlayerCell();
                    bool near = at.HasValue && leftAt.HasValue && Math.Abs(at.Value.x - leftAt.Value.x) + Math.Abs(at.Value.y - leftAt.Value.y) <= 3;
                    Check(Map() == world && near, $"{name}: landed on map {Map()} at {at} (left from {leftAt})");
                    Check(!WcEvents.EventBusy(), $"{name}: the field is free after Warp (no script still running)");
                    return false;
                }),
            };
        }
    }
}
