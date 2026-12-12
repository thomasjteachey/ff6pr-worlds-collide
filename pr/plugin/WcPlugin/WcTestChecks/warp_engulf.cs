// The warp_engulf check (2026-12-12): Warp out of the Zone Eater's Belly goes back to the World of Ruin. A player
// (WC 0.6.66, seed r8spo3v65wxh, Moogle Cup): "teleport (stone) out ... the game gets stuck on the transition screen".
using System;
using System.Collections.Generic;
using System.Linq;
using Last.Management;
using Last.Map;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        // The World of Ruin (WcPractice.SetRuin); the party leaves the world map at point 1 for Kohlingen (WcWarp notes
        // that cell), comes back out at point 25 (Triangle Island), and the Zone Eater swallows it the game's own way:
        // its script sc_e_0832 (AddTelepoCache [2, 25, 500, 1], ChangeMap 500 1). The stack must start with the
        // event's point (map 2, point 25), not the older cell. Then Warp's own script (sc_tlp: CastTelepo 0) must
        // land the party on the world map where point 25 put it, with the field free (0.6.66: the older place, and the
        // map change never finished).
        static List<(float, Func<bool>)> Plan_warp_engulf(string name)
        {
            UnityEngine.Vector3? triangle = null, kohlingenDoor = null;
            ITelepoCacheAccessor Cache() => global::PrKit.FieldMaps.Controller?.Cast<IMapAccessor>()?.GetTelepoCasheAccessor();
            int Map() => UserDataManager.Instance()?.CurrentMapId ?? -1;
            string Stack()
            {
                var c = Cache();
                if (c == null) return "no cache";
                return string.Join(" ", Enumerable.Range(0, c.GetCacheSize()).Select(i => c.GetCacheItem(i)).Select(t => $"({t?.MapId},{t?.PointInObjectId})"));
            }
            return new List<(float, Func<bool>)>
            {
                (2f, () =>
                {
                    WcPractice.SetRuin(true);
                    Check(WcEvents.GotoMap(WcEvents.WorMap, 1), "warp_engulf: to the World of Ruin map, point 1");
                    return true;
                }),
                (8f, () =>
                {
                    kohlingenDoor = WcEvents.PlayerCell();
                    Check(Map() == WcEvents.WorMap && kohlingenDoor.HasValue, $"warp_engulf: on map 2 at {kohlingenDoor}");
                    Check(WcEvents.GotoMap(262, 1), "warp_engulf: into Kohlingen (WoR, map 262)");
                    return true;
                }),
                (8f, () =>
                {
                    Check(WcWarp.Last.StartsWith("left world map 2"), $"warp_engulf: the departure noted: {WcWarp.Last}");
                    Check(WcEvents.GotoMap(WcEvents.WorMap, 25), "warp_engulf: back out to map 2 point 25 (Triangle Island)");
                    return true;
                }),
                (8f, () =>
                {
                    triangle = WcEvents.PlayerCell();
                    Check(Map() == WcEvents.WorMap && triangle.HasValue, $"warp_engulf: on map 2 at {triangle}");
                    Cache()?.RemoveAll();
                    Check(WcEvents.RunScript("sc_e_0832"), "warp_engulf: the Zone Eater's swallow (sc_e_0832)");
                    return true;
                }),
                (10f, () =>
                {
                    Check(Map() == 500, $"warp_engulf: in the Zone Eater's Belly (map {Map()})");
                    var c = Cache();
                    var bottom = c != null && c.GetCacheSize() > 0 ? c.GetCacheItem(0) : null;
                    bool eventPoint = bottom?.MapId == WcEvents.WorMap && bottom?.PointInObjectId == 25;
                    Plugin.L.LogInfo($"[wc test] warp_engulf: stack {Stack()} ({WcWarp.Last})");
                    Check(eventPoint, $"warp_engulf: the stack starts with the event's point (2,25): {Stack()}");
                    Check(WcEvents.RunScript("sc_tlp"), "warp_engulf: Warp (sc_tlp)");
                    return true;
                }),
                (12f, () =>
                {
                    var at = WcEvents.PlayerCell();
                    bool field = UnityEngine.Object.FindObjectOfType<FieldMap>() != null && at.HasValue;
                    Plugin.L.LogInfo($"[wc test] warp_engulf: after Warp: map {Map()}, field {field}, at {at}, busy {WcEvents.EventBusy()} ({WcWarp.Last})");
                    bool there = at.HasValue && triangle.HasValue && Math.Abs(at.Value.x - triangle.Value.x) < 1.5f && Math.Abs(at.Value.y - triangle.Value.y) < 1.5f;
                    Check(Map() == WcEvents.WorMap && field, $"warp_engulf: back on the World of Ruin map with the field up (map {Map()}, at {at})");
                    Check(there, $"warp_engulf: where point 25 put the party (at {at}, point 25 at {triangle}, Kohlingen's door {kohlingenDoor})");
                    Check(!WcEvents.EventBusy(), "warp_engulf: the field is free after Warp (no script still running)");
                    return false;
                }),
            };
        }
    }
}
