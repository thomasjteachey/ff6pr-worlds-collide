using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using Last.Interpreter;
using PrKit.Seeds;

namespace WorldsCollide.PR
{
    // Seed of the day / week (WC 0.6.21): the Seed page's rows make "daily-YYYY-MM-DD" / "weekly-YYYY-Www"
    // (RaceSeeds, from the UTC date) with a fixed preset ([RaceSeeds] Preset), through the normal Generate,
    // so racers anywhere get the same seed and can compare its hash.
    static class WcRaceSeeds
    {
        static ConfigEntry<string> presetEntry;

        public static void Init(ConfigFile cfg)
        {
            presetEntry = cfg.Bind("RaceSeeds", "Preset", "moogle cup",
                "The preset the seed of the day and the seed of the week are made with (one of the Seed page's presets). " +
                "Everyone racing them needs the same one.");
        }

        internal static string Preset
        {
            get
            {
                var want = presetEntry?.Value?.Trim() ?? "moogle cup";
                var defs = Plugin.FlagDefs;
                if (defs == null) return want;
                var hit = defs.Presets.Keys.FirstOrDefault(k => k.Equals(want, StringComparison.OrdinalIgnoreCase));
                return hit ?? defs.Presets.Keys.FirstOrDefault() ?? want;
            }
        }

        // the preset's flags as the screen's Generate sends them (FlagValues' own order)
        internal static string Flags()
        {
            var defs = Plugin.FlagDefs;
            if (defs == null || !defs.Presets.TryGetValue(Preset, out var f)) return "";
            var v = new FlagValues(defs);
            v.Parse(f);
            return v.Serialize();
        }

        internal static string Daily => RaceSeeds.Daily(DateTime.UtcNow);
        internal static string Weekly => RaceSeeds.Weekly(DateTime.UtcNow);
    }

    // Practice mode (WC 0.6.21): warps, story flags, checks done / not done and boss refights, for learning
    // routes. Off until turned on in Track > Practice; turning it on makes the run a practice run for good
    // (RunClock.Practice: the timer shows it, LiveSplit gets nothing more, no best time, the summary says so)
    // until the next New Game. The warps and fights wait until the menus are closed and the field is free: the kit's
    // RunPractice (PrKit/Seeds).
    static class WcPractice
    {
        internal static readonly RunPractice Run = new RunPractice
        {
            Timer = WcTimer.Run, Free = () => WcTimer.MainState() == "Player" && !WcEvents.EventBusy(), CloseScreen = () => WcScreen.Show(false),
        };
        internal static bool On => Run.On;
        internal static int Done => Run.Done;   // tests
        internal static void Do(string name, Action act) => Run.Do(name, act);
        public static void Update() => Run.Update();

        internal static bool Ruined => WcEvents.Flag(DataStorage.Category.kScenarioFlag2, WcEvents.CollapseFlag) == 1;

        // the World of Ruin as WC's wheel leaves it (the collapse, the Falcon), or back to the World of Balance
        internal static void SetRuin(bool ruin)
        {
            DataStorage.Instance?.Set(DataStorage.Category.kScenarioFlag2, WcEvents.CollapseFlag, ruin ? 1 : 0);
            DataStorage.Instance?.Set(DataStorage.Category.kScenarioFlag2, WcEvents.FalconFlag, ruin ? 1 : 0);
        }

        internal static void ToggleCheck(WcTrack.TrackCheck c)
        {
            if (c.Flag < 0) return;
            DataStorage.Instance?.Set(DataStorage.Category.kScenarioFlag4, c.Flag, WcTrack.Done(c) ? 0 : 1);
        }
    }

    static partial class WcScreen
    {
        // the kit's rows (PrKit/Seeds) as this screen's
        static List<UiRow> Ui(List<SeedScreen.Row> rows) => rows.ConvertAll(r => new UiRow
        {
            Label = r.Label, Value = r.Value, Help = r.Help, Key = r.Key, Header = r.Header, Disabled = r.Disabled, Indent = r.Indent,
            Activate = r.Activate, Step = r.Step,
        });

        // --- the Seed page: seed of the day / week ---------------------------------------------

        static readonly RaceSeedRows raceSeeds = new RaceSeedRows
        {
            Lib = () => WcSeeds.Library, Flags = WcRaceSeeds.Flags, With = () => $"the {WcRaceSeeds.Preset} preset",
            Heading = () => $"Race seeds (preset {WcRaceSeeds.Preset}, from today's UTC date)",
            MoreHelp = "The preset is [RaceSeeds] Preset in BepInEx/config/ff6mod.worldscollide.cfg.",
            Say = Say,
            Make = text =>
            {
                var preset = WcRaceSeeds.Preset;
                if (!Defs.Presets.ContainsKey(preset)) { Say($"No preset {preset}."); return; }
                presetName = preset;
                values.Parse(Defs.Presets[preset]);
                seedText = text;
                Generate();
            },
        };

        static List<UiRow> RaceRows(bool title) => Ui(raceSeeds.Rows(title, ChangingSeed));

        // the kit's `seedrun` test command
        internal static void RegisterRunHarness() => new RunHarness
        {
            Timer = WcTimer.Run, Tracker = WcTracker.Run, Reset = WcSoftReset.Run, Pages = runPages, Races = raceSeeds, Dir = () => WcDataDir.Root,
        }.Register();

        // --- the Track pages of the run (the kit's RunPages): Timer, Race, Summary, Spoilers, Practice --------

        static readonly RunPages runPages = new RunPages
        {
            Timer = WcTimer.Run, Tracker = WcTracker.Run, Practice = WcPractice.Run, Say = text => Say(text),
            DataName = "WorldsCollide", ConfigName = "ff6mod.worldscollide.cfg",
            EndWhen = "final Kefka falls", EndShort = "final Kefka", LastSplit = "Final Kefka's defeat is always the last split.",
            TrackerHelp = "Writes the run (seed, time, checks, characters, espers, objectives) to BepInEx/WorldsCollide/tracker.json once a second when it changes.",
            SpoilerPath = () => WcTimer.SpoilerPath, NoSpoilers = () => "This seed has no spoiler log (made without -sl).",
            PracticeIntro = "Warps, story flags and boss refights for learning routes.", PracticeRows = PracticeRows,
        };

        static List<UiRow> TrackTimer() => Ui(runPages.TimerRows());
        static List<UiRow> TrackRace() => Ui(runPages.RaceRows());
        static List<UiRow> TrackSummary() => Ui(runPages.SummaryRows());
        static List<UiRow> TrackSpoilers() => Ui(runPages.SpoilerRows());
        static List<UiRow> TrackPractice() => Ui(runPages.PracticePage());

        // --- Track > Practice, while practice mode is on ---------------------------------------

        static void PracticeRows(List<SeedScreen.Row> rows, SeedInfo info)
        {
            var s = (WcSeeds.Seed)info;
            rows.Add(new SeedScreen.Row { Header = true, Label = "Story" });
            rows.Add(new SeedScreen.Row
            {
                Label = "World of Ruin", Value = WcPractice.Ruined ? "On" : "Off", Indent = 1,
                Help = "The collapse has happened (and the Falcon is out), as WC's wheel leaves it; Off: back to the World of Balance.",
                Activate = () => WcPractice.SetRuin(!WcPractice.Ruined), Step = (d, n) => WcPractice.SetRuin(!WcPractice.Ruined),
            });
            foreach (var (title, places, ruin) in new[] { ("Warp: World of Balance", WcTest.TourWob, false), ("Warp: World of Ruin", WcTest.TourWor, true) })
            {
                rows.Add(new SeedScreen.Row { Header = true, Label = title });
                foreach (var p in places)
                {
                    var place = p;
                    rows.Add(new SeedScreen.Row
                    {
                        Label = place.Name, Indent = 1,
                        Help = $"Map {place.Map}. Happens once the menus are closed." + (ruin ? " Sets the World of Ruin first." : ""),
                        Activate = () => WcPractice.Do($"warp to {place.Name}", () =>
                        {
                            if (ruin && !WcPractice.Ruined) WcPractice.SetRuin(true);
                            WcEvents.GotoMap(place.Map, place.Point);
                        }),
                    });
                }
            }
            if (s.Bosses.Count > 0)
            {
                rows.Add(new SeedScreen.Row { Header = true, Label = "Refight a boss" });
                foreach (var b in s.Bosses)
                {
                    var boss = b;
                    rows.Add(new SeedScreen.Row
                    {
                        Label = boss.Name, Indent = 1, Help = $"The seed's party {boss.Party}. Starts once the menus are closed.",
                        Activate = () => WcPractice.Do($"fight {boss.Name}", () => WcBattles.Queue(boss.Party)),
                    });
                }
            }
            rows.Add(new SeedScreen.Row { Header = true, Label = "Checks (A: done / not done, to play one again)" });
            foreach (var k in WcTrack.Checks.Where(k => k.Flag >= 0).OrderBy(k => k.Name))
            {
                var check = k;
                rows.Add(new SeedScreen.Row
                {
                    Label = check.Name, Value = WcTrack.Done(check) ? "Done" : "", Indent = 1,
                    Activate = () => WcPractice.ToggleCheck(check), Step = (d, n) => WcPractice.ToggleCheck(check),
                });
            }
        }

        // tests: the new Track pages' row counts
        internal static string RunPagesTest()
        {
            bool keep = Track;
            try { Track = true; return $"summary {TrackSummary().Count}, spoilers {TrackSpoilers().Count}, practice {TrackPractice().Count}, race {RaceRows(true).Count}, friend {TrackRace().Count}"; }
            finally { Track = keep; }
        }

        internal static string RaceText() => string.Join(" | ", TrackRace().ConvertAll(r => r.Label + (r.Value == "" ? "" : ": " + r.Value)));

        internal static string SpoilerFirstRow()
        {
            var r = TrackSpoilers();
            return r.Count > 0 ? r[0].Label : "";
        }
    }
}
