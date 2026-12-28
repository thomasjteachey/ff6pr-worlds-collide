using System.Collections.Generic;
using HarmonyLib;
using Last.Interpreter;
using PrKit;

namespace WorldsCollide.PR
{
    // The world map names every place from the start (the user, 2026-12-28): the map menu's list and the bright points on
    // both maps, where the remaster waits for the party's first visit. An open world's player has to know where to go. The
    // naming is the kit's (PrKit/MapPlaces.cs), which sets no story flag. Left out are the points with nothing there in a
    // Worlds Collide game, and Figaro Castle is named only where it stands. Ids: the game's gps_point.csv
    // (tests/test_map_places.py holds them to the places meant here).
    static class WcMapPlaces
    {
        // the Blackjack's stops in the story (Maranda, Albrook, Thamasa: the airship has its own point), the Riverside
        // where Sabin wakes and the Esper World (their scenes are cut), and the Floating Continent (reached from the
        // Blackjack's wheel, no entrance on the map)
        static readonly HashSet<int> Nowhere = new HashSet<int> { 4, 5, 6, 43, 47, 53 };

        // Figaro Castle's points by where it is (the same flags as tools/wc_places.py's): in the World of Balance on
        // Kohlingen's side or its own, in the World of Ruin under the sand until it's found, then on either side, and the
        // way to the Ancient Castle with it
        static readonly HashSet<int> WobEast = new HashSet<int> { 8 }, WobWest = new HashSet<int> { 9 }, UnderSand = new HashSet<int> { 64 },
            WorEast = new HashSet<int> { 65, 95, 97 }, WorWest = new HashSet<int> { 66, 96, 98 };

        static bool Flag(DataStorage.Category c, int index) => WcEvents.Flag(c, index) == 1;
        static bool WobAtKohlingen => Flag(DataStorage.Category.kScenarioFlag1, 142);
        static bool Surfaced => Flag(DataStorage.Category.kScenarioFlag2, 80);
        static bool WorAtKohlingen => Flag(DataStorage.Category.kScenarioFlag2, 81);

        public static void Patch(Harmony h)
        {
            MapPlaces.Named = Named;
            if (!MapPlaces.Apply(h, "[wc]")) throw new System.MissingMethodException("the kit's map places hook");
        }

        static bool? Named(int point)
        {
            if (!WcTrack.Wanted) return null;
            if (Nowhere.Contains(point)) return false;
            if (WobEast.Contains(point)) return !WobAtKohlingen;
            if (WobWest.Contains(point)) return WobAtKohlingen;
            if (UnderSand.Contains(point)) return !Surfaced;
            if (WorEast.Contains(point)) return Surfaced && !WorAtKohlingen;
            if (WorWest.Contains(point)) return Surfaced && WorAtKohlingen;
            return true;
        }
    }
}
