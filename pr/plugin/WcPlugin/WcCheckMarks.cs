using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BepInEx.Configuration;
using Last.Interpreter;
using PrKit;

namespace WorldsCollide.PR
{
    // The checks the player can do now, marked on the world map (the user, 2026-12-26): a dot on the minimap and on the map
    // menu for each place with an open check, by the Track menu's own rules (WcTrack: not done, and with character gating
    // only a found character's). A character not found yet has no marks, as their checks are hidden there too. A place's
    // dot goes when its last open check is done. Off until the player turns it on (Track menu, Checks page).
    // Where a check is comes with the check list (baseline/wc_track.json "places", tools/wc_places.py: the game's own map
    // points); the dots are the kit's (PrKit/MinimapMarks.cs). A check done from an airship (Search The Skies, the
    // Floating Continent) is marked on that airship while it's parked.
    static class WcCheckMarks
    {
        // one of a check's places: in a world, at a spot of the map picture or on an airship, while its story flags hold
        internal sealed class Place
        {
            public int World;
            public MinimapMarks.Mark Mark;
            public (DataStorage.Category Flags, int Index, int Value)[] When;
            public bool Now => When.All(w => WcEvents.Flag(w.Flags, w.Index) == w.Value);
        }

        static ConfigEntry<bool> showEntry;
        internal static bool Show => showEntry?.Value ?? false;

        public static void Init(ConfigFile cfg)
        {
            showEntry = cfg.Bind("Track", "ChecksOnMap", false,
                "Mark the places with a check you can do now on the world map's minimap and map menu (also on the Track menu's Checks page).");
            MinimapMarks.On = () => Show && WcTrack.Wanted;
            MinimapMarks.Source = map => Marks(WorldOf(map));
            Harness.Register("wcmarks", WcCheckMarksTest.Command, WcCheckMarksTest.Help);
        }

        internal static void Toggle()
        {
            if (showEntry == null) return;
            showEntry.Value = !showEntry.Value;
            MinimapMarks.Refresh();
        }

        // a check of wc_track.json: its places (none in an older list, which then marks nothing)
        internal static Place[] Read(JsonElement check)
        {
            if (!check.TryGetProperty("places", out var places)) return Array.Empty<Place>();
            return places.EnumerateArray().Select(p => new Place
            {
                World = p.GetProperty("world").GetInt32(),
                Mark = p.TryGetProperty("ship", out var ship) ? MinimapMarks.Mark.At(ship.GetInt32())
                     : new MinimapMarks.Mark(p.GetProperty("x").GetSingle(), p.GetProperty("y").GetSingle()),
                When = !p.TryGetProperty("when", out var when) ? Array.Empty<(DataStorage.Category, int, int)>()
                     : when.EnumerateArray().Select(w => (Flags(w[0].GetInt32()), w[1].GetInt32(), w[2].GetInt32())).ToArray(),
            }).ToArray();
        }

        static DataStorage.Category Flags(int set) => set switch
        {
            1 => DataStorage.Category.kScenarioFlag1,
            2 => DataStorage.Category.kScenarioFlag2,
            3 => DataStorage.Category.kScenarioFlag3,
            4 => DataStorage.Category.kScenarioFlag4,
            _ => throw new ArgumentException($"ScenarioFlag{set}"),
        };

        // the world a map's picture shows: the two world maps, and the copies of them its scenes play on (the game's gps table)
        internal static int WorldOf(int map) => map switch
        {
            WcEvents.WobMap or 800 or 801 or 802 or 803 => WcEvents.WobMap,
            WcEvents.WorMap or 804 or 805 => WcEvents.WorMap,
            _ => 0,
        };

        // the Track menu shows the check, and it isn't done
        static bool Open(WcTrack.TrackCheck c) =>
            c.Flag >= 0 && !WcTrack.Done(c) && (!WcTrack.Gating || c.Gate == 0 || WcEvents.IsRecruited(c.Gate));

        internal static IEnumerable<(WcTrack.TrackCheck Check, Place Place)> OpenPlaces(int world) =>
            from c in WcTrack.Checks
            where Open(c)
            from p in c.Places
            where p.World == world && p.Now
            select (c, p);

        static IEnumerable<MinimapMarks.Mark> Marks(int world) => OpenPlaces(world).Select(p => p.Place.Mark).Distinct();
    }
    static partial class WcScreen
    {
        // the Track menu's Checks page has the switch
        static UiRow CheckMarksRow() => new UiRow
        {
            Label = "Show checks on the map", Value = WcCheckMarks.Show ? "On" : "Off", Indent = 1,
            Help = "A yellow dot on the world map (the minimap and the map menu) at each place with a check you can do now. " +
                   "It goes away when that place's checks are done. Off by default.",
            Activate = WcCheckMarks.Toggle, Step = (d, n) => WcCheckMarks.Toggle(),
        };

        // the row the cursor is on, for tests (harness "wcmarks")
        internal static string CursorRow()
        {
            if (!Open) return "closed";
            var rows = Rows();
            return onPages ? "the page list" : cursor < rows.Count ? $"{rows[cursor].Label} = {rows[cursor].Value}" : "no row";
        }
    }
}
