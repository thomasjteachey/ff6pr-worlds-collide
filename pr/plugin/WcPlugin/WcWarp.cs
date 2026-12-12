using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Management;
using Last.Map;
using Last.Interpreter;

namespace WorldsCollide.PR
{
    // Warp (Teleport) and Warp Stones go back to the world map, as on the SNES. A player (2026-12-09): "Various
    // locations that, in regular WC put you back on the world map don't do this in WC-PR: Mt. Kolts, South Figaro
    // Cave (WoB), Owzer's Mansion (this one puts you outside the entrance to the mansion, still in town), Cave on
    // the Veldt (WoR)". The SNES's Warp loads the parent map: the world map cell the party left it from (field
    // event CA/0108). The PR keeps a stack of "telepo" points instead (Last.Map.TelepoCache, saved with the game):
    // FieldController.OnCacheTelepoPoint pushes a point each time the party passes a dungeon's marked exit
    // (Serial.FF6.Map.TelepoCacheLogic.StackCache), and it is cleared when the party enters an area of another kind.
    // Warp's script (sc_tlp: CastTelepo 0) loads the bottom item, NextMapData(map, point-in): the first point the
    // party passed, often the dungeon's door (Owzer's: Jidoor's street). Decompiled: tools/decomp/wc_warp.
    // Here: when the party leaves a world map (EventGotoMap), the world map's point-in nearest the cell it left from
    // (the PR's own arrival point for that place) is noted, and becomes the stack's bottom item whenever a stack
    // starts. A stack started in the other world (the collapse) keeps the PR's own points.
    // 0.6.39-0.6.66 stacked the cell itself (a point number that encodes it) and sent Warp there through
    // LoadData.NextMapData's cell overload: with Warp's real script the map change never finished (the world map's
    // map script never ran; a player, WC 0.6.66, issue 14: "stuck on the transition screen"). A stack saved by those
    // versions still holds such a number: it goes to the nearest point-in this session has seen on that map.
    static class WcWarp
    {
        const int Code = 1_000_000_000;          // 0.6.39-0.6.66: point-in numbers from here up encode a cell
        const int OnFoot = 1;                    // MapConstants.TransportationType.Player
        internal static string Last = "";
        static int leftMap;                      // the world map the party last left (0: none this session)
        static int leftPoint;                    // the point-in nearest the cell it left from
        internal static int LeftPoint => leftPoint;
        // each world map's point-ins (object id, cell), read whenever the party leaves it
        static readonly Dictionary<int, List<(int Id, UnityEngine.Vector3 Cell)>> points = new();

        public static void Patch(Harmony h)
        {
            var stack1 = AccessTools.Method(typeof(Serial.FF6.Map.TelepoCacheLogic), "StackCache",
                new[] { typeof(TelepoCache), typeof(int), typeof(int), typeof(int), typeof(TelepoPointData) });
            var stack2 = AccessTools.Method(typeof(Serial.FF6.Map.TelepoCacheLogic), "StackCache",
                new[] { typeof(ITelepoCacheAccessor), typeof(int), typeof(int), typeof(int), typeof(int) });
            var next = AccessTools.Method(typeof(LoadData), "NextMapData", new[] { typeof(int), typeof(int), typeof(ViewType) });
            if (stack1 == null || stack2 == null || next == null) throw new MissingMethodException("TelepoCacheLogic.StackCache / LoadData.NextMapData");
            h.Patch(stack1, prefix: new HarmonyMethod(typeof(WcWarp), nameof(Stack_Prefix)));
            h.Patch(stack2, prefix: new HarmonyMethod(typeof(WcWarp), nameof(Stack2_Prefix)));
            h.Patch(next, prefix: new HarmonyMethod(typeof(WcWarp), nameof(NextMapData_Prefix)));
            Plugin.L.LogInfo("[wc] warp: Teleport / Warp Stones go to the world map point nearest where the party left it");
        }

        static bool IsWorld(int map) => map == WcEvents.WobMap || map == WcEvents.WorMap;

        // the world the game is in now: the World of Ruin after the collapse
        static int WorldNow() =>
            (DataStorage.Instance?.Get(DataStorage.Category.kScenarioFlag2, WcEvents.CollapseFlag) ?? 0) == 1 ? WcEvents.WorMap : WcEvents.WobMap;

        internal static UnityEngine.Vector3 Decode(int point)
        {
            int v = point - Code;
            return new UnityEngine.Vector3(v / 1_000_000, v / 1_000 % 1_000, v % 1_000);
        }

        static bool WcGame() => Plugin.WcMode && WcSeeds.Active != null && (DataStorage.Instance?.Get(DataStorage.Category.kScenarioFlag4, 0) ?? 0) == 1;

        // the loaded field's point-ins (MapConstants.ObjectType.PointIn) and their cells
        static List<(int Id, UnityEngine.Vector3 Cell)> FieldPoints()
        {
            var found = new List<(int, UnityEngine.Vector3)>();
            var fc = global::PrKit.FieldMaps.Controller;
            var list = fc?.entityList;
            if (list == null) return found;
            int pointIn = (int)MapConstants.ObjectType.PointIn;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                var p = e?.Property;
                if (p == null || p.ObjectType != pointIn) continue;
                var c = fc.ConvertWorldPositionToCellPosition(e.transform.position);
                found.Add((p.ObjectId, new UnityEngine.Vector3(UnityEngine.Mathf.Round(c.x), UnityEngine.Mathf.Round(c.y), c.z)));
            }
            return found;
        }

        // the point nearest a cell (city-block distance) -> (id, distance); id 0: none
        static (int Id, float Distance) Nearest(List<(int Id, UnityEngine.Vector3 Cell)> list, UnityEngine.Vector3 cell)
        {
            int best = 0;
            float dist = float.MaxValue;
            if (list != null)
                foreach (var (id, c) in list)
                {
                    float d = Math.Abs(c.x - cell.x) + Math.Abs(c.y - cell.y);
                    if (d < dist) { dist = d; best = id; }
                }
            return (best, dist);
        }

        // EventGotoMap (WcEntrances' hook): the party leaves a world map for another map (the world map still loaded)
        internal static void Leaving(int from, int to)
        {
            try
            {
                if (!IsWorld(from) || IsWorld(to) || !WcGame()) return;
                var cell = WcEvents.PlayerCell();
                if (!cell.HasValue) return;
                var list = FieldPoints();
                if (list.Count > 0) points[from] = list;
                var (id, dist) = Nearest(list, cell.Value);
                if (id == 0) { Last = $"left world map {from} for map {to}: no point-in found ({list.Count})"; return; }
                leftMap = from;
                leftPoint = id;
                Last = $"left world map {from} at {cell.Value.x:0},{cell.Value.y:0} for map {to}: point {id}, {dist:0} cells away";
            }
            catch (Exception e) { WcRunner.WarnOnce("warp-leave", e); }
        }

        // a new stack starts with the noted world map point under it. Not when the item being stacked is itself a
        // world map point: an event names the place Warp goes back to (AddTelepoCache), before its ChangeMap, so the
        // departure noted above is an older one. The Zone Eater's swallow (sc_e_0832: AddTelepoCache [2, 25, 500, 1],
        // then ChangeMap 500) got the place the party had last left the World of Ruin from under the event's point
        // (issue 14); also Vector's and the Magitek Factory's (sc_e_0461_0, sc_e_0383_1: map 1 point 27).
        static void Seed(ITelepoCacheAccessor cache, int stackMap)
        {
            try
            {
                if (cache == null || leftMap == 0 || !WcGame() || cache.GetCacheSize() != 0) return;
                if (IsWorld(stackMap))                                   // the event's own world map point
                {
                    Last = $"warp stack starts at the event's world map {stackMap} point";
                    Plugin.L.LogInfo("[wc] " + Last);
                    return;
                }
                if (leftMap != WorldNow()) return;                       // left in the other world: the PR's own points
                cache.Add(leftMap, leftPoint);
                Last = $"warp stack starts at world map {leftMap} point {leftPoint}";
                Plugin.L.LogInfo("[wc] " + Last);
            }
            catch (Exception e) { WcRunner.WarnOnce("warp-seed", e); }
        }

        // StackCache(cache, curMapId, curPointInId, stackMapId, point): __3 is the map of the item being stacked
        public static void Stack_Prefix(TelepoCache __0, int __3) { if (__0 != null) Seed(__0.Cast<ITelepoCacheAccessor>(), __3); }
        public static void Stack2_Prefix(ITelepoCacheAccessor __0, int __3) => Seed(__0, __3);

        // a cell number from a 0.6.39-0.6.66 stack (a save from inside a dungeon): the nearest point-in this session
        // has seen on that map; none seen yet: the cell, as those versions did. Not tied to WcMode: only a WC game's
        // stack holds such numbers.
        public static bool NextMapData_Prefix(LoadData __instance, int __0, int __1, ViewType __2)
        {
            if (__1 < Code || !IsWorld(__0)) return true;
            try
            {
                var cell = Decode(__1);
                var (id, dist) = Nearest(points.TryGetValue(__0, out var list) ? list : null, cell);
                if (id != 0)
                {
                    __instance.NextMapData(__0, id, __2);
                    Last = $"warp to world map {__0} point {id} ({dist:0} cells from an old stack's {cell.x:0},{cell.y:0})";
                }
                else
                {
                    __instance.NextMapData(__0, cell, OnFoot, Down(), __2);
                    Last = $"warp to world map {__0} {cell.x:0},{cell.y:0},{cell.z:0} (an old stack's cell; no point-in seen)";
                }
                Plugin.L.LogInfo("[wc] " + Last);
                return false;
            }
            catch (Exception e) { WcRunner.WarnOnce("warp-goto", e); return true; }
        }

        static int down = -1;
        static int Down()
        {
            if (down < 0)
                try { down = MapUtility.TransformDirectionToInt(new UnityEngine.Vector2(0, -1)); }
                catch (Exception) { down = 2; }
            return down;
        }
    }
}
