// The marks on the world map (WcCheckMarks), driven by the kit harness: "wcmarks" says which places are open, which
// marks are drawn and what the minimap is made of, and puts the seed's state where a case needs it (memory only).
using System;
using System.Linq;
using Last.Interpreter;
using Last.Map;
using PrKit;

namespace WorldsCollide.PR
{
    static class WcCheckMarksTest
    {
        internal const string Help = "wcmarks [on|off] [found <character> | lost <character>] [done <check> | open <check>] [flag <ScenarioFlag set> <index> <value>] " +
            "[size | menu | contrast on|off | ruin | page]: the open checks on the world map. Switch the marks, find or lose a character, finish or reopen a check (its Track " +
            "name, _ for a space), set a story flag, switch the minimap's size, open the map menu, draw the high contrast minimap or not, the World of Ruin as the wheel leaves it (then warp 2 1), the Track menu's page; no argument: the places and the marks drawn";

        internal static string Command(string[] a)
        {
            if (!WcTrack.Wanted) return "error: no WC game";
            string Arg(int i) => i < a.Length ? a[i].Replace('_', ' ') : "";
            void Set(int index, int value) => DataStorage.Instance.Set(DataStorage.Category.kScenarioFlag4, index, value);
            switch (Arg(0))
            {
                case "": break;
                case "on": case "off": if (WcCheckMarks.Show != (a[0] == "on")) WcCheckMarks.Toggle(); break;
                case "found": case "lost":
                    int who = Array.FindIndex(WcTrack.CharacterNames, n => string.Equals(n, Arg(1), StringComparison.OrdinalIgnoreCase));
                    if (who <= 0) return $"error: no character '{Arg(1)}'";
                    Set(WcEvents.Recruited + who, a[0] == "found" ? 1 : 0);
                    break;
                case "done": case "open":
                    var c = WcTrack.Checks.FirstOrDefault(t => string.Equals(t.Name, Arg(1), StringComparison.OrdinalIgnoreCase));
                    if (c == null || c.Flag < 0) return $"error: no check '{Arg(1)}'";
                    Set(c.Flag, a[0] == "done" ? 1 : 0);
                    break;
                case "flag":
                    var set = new[] { DataStorage.Category.kScenarioFlag1, DataStorage.Category.kScenarioFlag2, DataStorage.Category.kScenarioFlag3, DataStorage.Category.kScenarioFlag4 };
                    DataStorage.Instance.Set(set[int.Parse(Arg(1)) - 1], int.Parse(Arg(2)), int.Parse(Arg(3)));
                    break;
                case "size": MapUIManager.Instance?.SwitchWorldGpsSize(); break;
                case "contrast":
                    HighContrastMinimap.Current = () => a[1] == "on";
                    HighContrastMinimap.Refresh();
                    break;
                case "ruin": WcPractice.SetRuin(true); break;
                case "page": WcScreen.Show(true, true); break;
                case "menu":
                    var map = UnityEngine.Object.FindObjectOfType<FieldMap>();
                    if (map == null) return "error: not on the field";
                    map.RequestShowGpsMenu(false);
                    break;
                default: return "error: " + Help;
            }
            int id = MapUIManager.Instance?.gpsCommonData?.MapId ?? 0, world = WcCheckMarks.WorldOf(id);
            var places = WcCheckMarks.OpenPlaces(world).GroupBy(p => p.Place.Mark)
                .Select(g => $"{g.Key} [{string.Join(", ", g.Select(p => p.Check.Name))}]").ToList();
            var gps = MapUIManager.Instance?.gpsOverlay;
            return $"wcmarks: {(WcCheckMarks.Show ? "on" : "off")}, gating {WcTrack.Gating}, map {id} (world {world}); {places.Count} open place(s): " +
                   $"{string.Join("; ", places)} | drawn: {MinimapMarks.Describe()} | {(gps == null ? "no minimap" : HighContrastMinimap.Describe(gps))} | Track page: {WcScreen.CursorRow()}";
        }
    }
}
