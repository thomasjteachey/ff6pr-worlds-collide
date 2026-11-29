using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Last.Interpreter;
using PrKit.Seeds;
using UnityEngine;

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

        // a seed already made with this text and the race flags
        internal static WcSeeds.Seed Made(string text)
        {
            var flags = Flags();
            return WcSeeds.All().FirstOrDefault(s => s.SeedText == text && s.Flags.Trim() == flags.Trim() && !s.Id.EndsWith("-test"));
        }
    }

    // Practice mode (WC 0.6.21): warps, story flags, checks done / not done and boss refights, for learning
    // routes. Off until turned on in Track > Practice; turning it on makes the run a practice run for good
    // (RunClock.Practice: the timer shows it, LiveSplit gets nothing more, no best time, the summary says so)
    // until the next New Game. The warps and fights wait until the menus are closed and the field is free.
    static class WcPractice
    {
        internal static bool On => WcTimer.Clock.Practice && WcTimer.Clock.Running;
        static Action pending;
        internal static string PendingName;
        static float pendingAt, freeSince = -1;
        internal static int Done;   // tests

        internal static void Do(string name, Action act)
        {
            pending = act;
            PendingName = name;
            pendingAt = Time.realtimeSinceStartup;
            freeSince = -1;
            Plugin.L.LogInfo($"[wc] practice: {name} (once the menus are closed)");
            WcScreen.Show(false);
            WcScreen.Toast($"Practice: {name} once you close the menu");
        }

        public static void Update()
        {
            if (pending == null) return;
            float now = Time.realtimeSinceStartup;
            if (!On || now - pendingAt > 120) { Plugin.L.LogInfo($"[wc] practice: {PendingName} dropped"); pending = null; return; }
            bool free = !WcScreen.Open && WcTimer.MainState() == "Player" && !WcEvents.EventBusy();
            if (!free) { freeSince = -1; return; }
            if (freeSince < 0) { freeSince = now; return; }
            if (now - freeSince < 0.3f) return;
            var act = pending;
            pending = null;
            try { act(); Done++; Plugin.L.LogInfo($"[wc] practice: {PendingName}"); }
            catch (Exception e) { WcRunner.WarnOnce("practice", e); }
        }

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
        // --- the Seed page: seed of the day / week ---------------------------------------------

        static List<UiRow> RaceRows(bool title)
        {
            var rows = new List<UiRow>();
            var preset = WcRaceSeeds.Preset;
            rows.Add(new UiRow { Header = true, Label = $"Race seeds (preset {preset}, from today's UTC date)" });
            foreach (var (label, text) in new[] { ("Seed of the day", WcRaceSeeds.Daily), ("Seed of the week", WcRaceSeeds.Weekly) })
            {
                var made = WcRaceSeeds.Made(text);
                rows.Add(new UiRow
                {
                    Label = $"{label}: {text}", Indent = 1, Disabled = !title || WcGenerator.Running,
                    Value = made == null ? "A: make it" : made.Hash,
                    Help = !title ? "Return to the title screen to make or play it."
                         : $"Everyone who makes {text} with the {preset} preset gets the same game: compare the hash ({(made == null ? "shown once it's made" : made.Hash)}). " +
                           "The preset is [RaceSeeds] Preset in BepInEx/config/ff6mod.worldscollide.cfg.",
                    Activate = () =>
                    {
                        if (made != null)
                        {
                            var err = WcSeeds.Apply(made);
                            Say(err == null ? $"{text} ({made.Hash}) is ready: start a New Game." : "Couldn't apply: " + err, 10);
                            return;
                        }
                        if (!Defs.Presets.ContainsKey(preset)) { Say($"No preset {preset}."); return; }
                        presetName = preset;
                        values.Parse(Defs.Presets[preset]);
                        seedText = text;
                        Generate();
                    },
                });
            }
            return rows;
        }

        // --- Track > Timer's tracker and soft reset rows ----------------------------------------

        static void TrackerRows(List<UiRow> rows)
        {
            rows.Add(new UiRow
            {
                Label = "Autotracker file", Value = WcTracker.FileOn ? "On" : "Off", Indent = 1,
                Help = "Writes the run (seed, time, checks, characters, espers, objectives) to BepInEx/WorldsCollide/tracker.json once a second when it changes.",
                Activate = WcTracker.ToggleFile, Step = (d, n) => WcTracker.ToggleFile(),
            });
            rows.Add(new UiRow
            {
                Label = "Autotracker web server", Value = WcTracker.ServerOn ? WcTracker.ServerStatus : "Off", Indent = 1,
                Help = $"The same JSON at http://127.0.0.1:{WcTracker.Port}/tracker.json and an overlay at http://127.0.0.1:{WcTracker.Port}/ " +
                       "(an OBS browser source). This computer only; the port is [Tracker] Port.",
                Activate = WcTracker.ToggleServer, Step = (d, n) => WcTracker.ToggleServer(),
            });
            rows.Add(new UiRow
            {
                Label = "Soft reset", Value = "L1+R1+Start+Select or F8", Indent = 1, Disabled = true,
                Help = "Hold for half a second: back to the title screen (not in menus, shops or loads). The timer carries on.",
            });
        }

        // --- Track > Summary -------------------------------------------------------------------

        static List<UiRow> TrackSummary()
        {
            var rows = new List<UiRow>();
            var c = WcTimer.Clock;
            var s = WcSeeds.Active;
            if (s == null || !c.Started) { rows.Add(new UiRow { Header = true, Label = s == null ? "No seed." : "The summary starts with a New Game." }); return rows; }
            rows.Add(new UiRow { Header = true, Label = (c.Finished ? "Run over" : "The run so far (complete when final Kefka falls)") + (c.Practice ? "  -  PRACTICE RUN" : "") });
            rows.Add(new UiRow { Label = c.Finished ? "Final time" : "Time", Value = RunClock.Format(c.Finished ? c.Final : c.Seconds), Indent = 1 });
            rows.Add(new UiRow { Label = "Battles", Value = $"{c.Battles}", Indent = 1 });
            rows.Add(new UiRow { Label = "Party KOs", Value = $"{c.Deaths}", Indent = 1, Help = "Party members knocked out in battle." });
            rows.Add(new UiRow
            {
                Label = "Copy for Discord", Indent = 1,
                Help = "The summary as a Discord message (a code block, cut to fit 2000 characters) on the clipboard." +
                       (c.Finished && !WcTestState.Running ? $" The whole summary is also in {WcTimer.SummaryPath}." : ""),
                Activate = () => { GUIUtility.systemCopyBuffer = WcTimer.SummaryText(1900); Say("Summary copied: paste it into Discord."); },
            });
            foreach (var (kind, title) in new[] { ("objective", "Objectives"), ("check", "Checks"), ("character", "Characters"), ("esper", "Espers"), ("boss", "Bosses") })
            {
                var evs = c.Of(kind).ToList();
                if (evs.Count == 0) continue;
                rows.Add(new UiRow { Header = true, Label = $"{title} in the order done ({evs.Count})" });
                foreach (var e in evs) rows.Add(new UiRow { Label = e.Name, Value = RunClock.Format(e.Time, false), Indent = 1 });
            }
            return rows;
        }

        // --- Track > Spoilers: the seed's spoiler log, once the run is over ---------------------

        static string spoilerPath;
        static DateTime spoilerTime;
        static List<string> spoilerLines = new List<string>();

        static List<UiRow> TrackSpoilers()
        {
            var rows = new List<UiRow>();
            var path = WcTimer.SpoilerPath;
            if (path == null) { rows.Add(new UiRow { Header = true, Label = "This seed has no spoiler log (made without -sl)." }); return rows; }
            if (!WcTimer.SpoilersOpen)
            {
                rows.Add(new UiRow { Header = true, Label = "The spoiler log stays hidden until this run is over (final Kefka)." });
                return rows;
            }
            try
            {
                var t = File.GetLastWriteTimeUtc(path);
                if (path != spoilerPath || t != spoilerTime)
                {
                    spoilerPath = path; spoilerTime = t;
                    spoilerLines = new List<string>();
                    foreach (var raw in File.ReadLines(path).Take(6000))
                    {
                        var line = raw.TrimEnd();
                        while (line.Length > 110) { spoilerLines.Add(line.Substring(0, 110)); line = "    " + line.Substring(110); }
                        spoilerLines.Add(line);
                    }
                }
            }
            catch (Exception e) { rows.Add(new UiRow { Header = true, Label = "Couldn't read the spoiler log: " + e.Message }); return rows; }
            rows.Add(new UiRow
            {
                Label = "Open in a text editor", Help = path,
                Activate = () => Application.OpenURL("file:///" + path.Replace('\\', '/')),
            });
            foreach (var l in spoilerLines) rows.Add(new UiRow { Label = l == "" ? " " : l, Disabled = true });
            return rows;
        }

        // --- Track > Practice ------------------------------------------------------------------

        static bool practiceSure;

        static List<UiRow> TrackPractice()
        {
            var rows = new List<UiRow>();
            var s = WcSeeds.Active;
            var c = WcTimer.Clock;
            rows.Add(new UiRow { Header = true, Label = "Warps, story flags and boss refights for learning routes." });
            if (s == null || !c.Running) { rows.Add(new UiRow { Header = true, Label = "Start a New Game on a seed first." }); return rows; }
            if (!WcPractice.On)
            {
                rows.Add(new UiRow
                {
                    Label = "Practice mode", Value = practiceSure ? "This run becomes a practice run: A again" : "Off",
                    Help = "Turning it on marks this run as practice until the next New Game: the timer shows it, LiveSplit gets no more splits, " +
                           "no best time is kept and the summary says so.",
                    Activate = () => { if (!practiceSure) { practiceSure = true; return; } practiceSure = false; WcTimer.SetPractice(); Say("Practice mode on."); },
                    Step = (d, n) => practiceSure = false,
                });
                return rows;
            }
            rows.Add(new UiRow { Label = "Practice mode", Value = "On (until the next New Game)", Disabled = true });
            rows.Add(new UiRow { Header = true, Label = "Story" });
            rows.Add(new UiRow
            {
                Label = "World of Ruin", Value = WcPractice.Ruined ? "On" : "Off", Indent = 1,
                Help = "The collapse has happened (and the Falcon is out), as WC's wheel leaves it; Off: back to the World of Balance.",
                Activate = () => WcPractice.SetRuin(!WcPractice.Ruined), Step = (d, n) => WcPractice.SetRuin(!WcPractice.Ruined),
            });
            foreach (var (title, places, ruin) in new[] { ("Warp: World of Balance", WcTest.TourWob, false), ("Warp: World of Ruin", WcTest.TourWor, true) })
            {
                rows.Add(new UiRow { Header = true, Label = title });
                foreach (var p in places)
                {
                    var place = p;
                    rows.Add(new UiRow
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
                rows.Add(new UiRow { Header = true, Label = "Refight a boss" });
                foreach (var b in s.Bosses)
                {
                    var boss = b;
                    rows.Add(new UiRow
                    {
                        Label = boss.Name, Indent = 1, Help = $"The seed's party {boss.Party}. Starts once the menus are closed.",
                        Activate = () => WcPractice.Do($"fight {boss.Name}", () => WcBattles.Queue(boss.Party)),
                    });
                }
            }
            rows.Add(new UiRow { Header = true, Label = "Checks (A: done / not done, to play one again)" });
            foreach (var k in WcTrack.Checks.Where(k => k.Flag >= 0).OrderBy(k => k.Name))
            {
                var check = k;
                rows.Add(new UiRow
                {
                    Label = check.Name, Value = WcTrack.Done(check) ? "Done" : "", Indent = 1,
                    Activate = () => WcPractice.ToggleCheck(check), Step = (d, n) => WcPractice.ToggleCheck(check),
                });
            }
            return rows;
        }

        // tests: the new Track pages' row counts
        internal static string RunPagesTest()
        {
            bool keep = Track;
            try { Track = true; return $"summary {TrackSummary().Count}, spoilers {TrackSpoilers().Count}, practice {TrackPractice().Count}, race {RaceRows(true).Count}"; }
            finally { Track = keep; }
        }

        internal static string SpoilerFirstRow()
        {
            var r = TrackSpoilers();
            return r.Count > 0 ? r[0].Label : "";
        }
    }
}
