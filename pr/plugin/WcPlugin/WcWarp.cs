using System;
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
    // Here: the cell the party left a world map from (EventGotoMap) becomes the stack's bottom item whenever the
    // stack starts, as the world map's id and a point number that encodes the cell (so a save keeps it); the map
    // change that item asks for goes to that cell instead (LoadData.NextMapData's cell overload, on foot, facing
    // down). A stack started in the other world (the collapse) keeps the PR's own points.
    static class WcWarp
    {
        const int Code = 1_000_000_000;          // point-in numbers from here up encode a cell: x * 1e6 + y * 1e3 + z
        const int OnFoot = 1;                    // MapConstants.TransportationType.Player
        internal static string Last = "";
        static int leftMap;                      // the world map the party last left (0: none this session)
        static int leftPoint;                    // its cell, encoded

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
            Plugin.L.LogInfo("[wc] warp: Teleport / Warp Stones go to the world map cell the party left it from");
        }

        static bool IsWorld(int map) => map == WcEvents.WobMap || map == WcEvents.WorMap;

        // the world the game is in now: the World of Ruin after the collapse
        static int WorldNow() =>
            (DataStorage.Instance?.Get(DataStorage.Category.kScenarioFlag2, WcEvents.CollapseFlag) ?? 0) == 1 ? WcEvents.WorMap : WcEvents.WobMap;

        internal static int Encode(UnityEngine.Vector3 cell)
        {
            int x = (int)Math.Round(cell.x), y = (int)Math.Round(cell.y), z = (int)Math.Round(cell.z);
            if (x < 0 || x > 999 || y < 0 || y > 999 || z < 0 || z > 999) return 0;
            return Code + x * 1_000_000 + y * 1_000 + z;
        }

        internal static UnityEngine.Vector3 Decode(int point)
        {
            int v = point - Code;
            return new UnityEngine.Vector3(v / 1_000_000, v / 1_000 % 1_000, v % 1_000);
        }

        static bool WcGame() => Plugin.WcMode && WcSeeds.Active != null && (DataStorage.Instance?.Get(DataStorage.Category.kScenarioFlag4, 0) ?? 0) == 1;

        // EventGotoMap (WcEntrances' hook): the party leaves a world map for another map
        internal static void Leaving(int from, int to)
        {
            try
            {
                if (!IsWorld(from) || IsWorld(to) || !WcGame()) return;
                var cell = WcEvents.PlayerCell();
                int code = cell.HasValue ? Encode(cell.Value) : 0;
                if (code == 0) return;
                leftMap = from;
                leftPoint = code;
                Last = $"left world map {from} at {cell.Value.x:0},{cell.Value.y:0},{cell.Value.z:0} for map {to}";
            }
            catch (Exception e) { WcRunner.WarnOnce("warp-leave", e); }
        }

        // a new stack starts with the world map cell under it
        static void Seed(ITelepoCacheAccessor cache)
        {
            try
            {
                if (cache == null || leftMap == 0 || !WcGame() || cache.GetCacheSize() != 0) return;
                if (leftMap != WorldNow()) return;                       // left in the other world: the PR's own points
                cache.Add(leftMap, leftPoint);
                var c = Decode(leftPoint);
                Last = $"warp stack starts at world map {leftMap} {c.x:0},{c.y:0},{c.z:0}";
                Plugin.L.LogInfo("[wc] " + Last);
            }
            catch (Exception e) { WcRunner.WarnOnce("warp-seed", e); }
        }

        public static void Stack_Prefix(TelepoCache __0) { if (__0 != null) Seed(__0.Cast<ITelepoCacheAccessor>()); }
        public static void Stack2_Prefix(ITelepoCacheAccessor __0) => Seed(__0);

        // the map change an encoded item asks for (Warp's CastTelepo, or any other reader of the stack): that cell,
        // on foot. Not tied to WcMode: only a WC game's stack holds such numbers.
        public static bool NextMapData_Prefix(LoadData __instance, int __0, int __1, ViewType __2)
        {
            if (__1 < Code || !IsWorld(__0)) return true;
            try
            {
                var cell = Decode(__1);
                __instance.NextMapData(__0, cell, OnFoot, Down(), __2);
                Last = $"warp to world map {__0} {cell.x:0},{cell.y:0},{cell.z:0}";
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
