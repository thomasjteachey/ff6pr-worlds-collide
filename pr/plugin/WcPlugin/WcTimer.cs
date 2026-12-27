using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using PrKit.Seeds;

namespace WorldsCollide.PR
{
    // The run timer for racers (the user, 2026-11-29): the kit's (PrKit/Seeds/RunTimer.cs) with what Worlds Collide
    // counts: objectives, checks, characters, espers and bosses. It starts at a New Game (WcSeeds.UpdateNewGame) and
    // stops the moment final Kefka falls (the ending's first call, below).
    static class WcTimer
    {
        // sc_e_1006, the ending's script after the final battle (EncountBoss 472 in sc_e_1004), starts with it
        internal const string EndingCall = "エンディング用所持キャラクタークローンを作成";

        internal static readonly RunTimer Run = new RunTimer
        {
            Tag = "[wc]", ModId = "Worlds Collide", FileId = "worlds-collide", Version = Plugin.Version,
            Title = $"Worlds Collide (Pixel Remaster) {Plugin.Version}",
            On = () => Plugin.WcMode,
            Seed = () => WcSeeds.Active,
            Lib = () => WcSeeds.Library,
            Testing = () => WcTestState.Running || PrKit.TestRun.Running,
            RacesDir = () => Path.Combine(WcDataDir.Root, "races"),
            // in the summary's order; the kinds' ids are run_timer.json's
            Kinds = new[]
            {
                new RunKind { Id = "objective", Split = "Objectives", Heading = "Objectives" },
                new RunKind { Id = "check", Split = "Checks", Heading = "Checks" },
                new RunKind { Id = "character", Split = "Characters", Heading = "Characters", AtStart = true },
                new RunKind { Id = "esper", Split = "Espers", Heading = "Espers", AtStart = true },
                new RunKind { Id = "boss", Split = "Bosses", Heading = "Bosses" },
            },
            Done = Done,
            SplitChoices = new[] { "Objectives", "Objectives,Bosses", "Bosses", "Checks", "Kefka" },
            DefaultSplits = "Objectives", EndChoice = "Kefka", EndChoiceLabel = "Final Kefka only", EndName = "Kefka",
            SplitsSetting = "When a split is taken (LiveSplit and the Timer page): Objectives, Objectives,Bosses, Bosses, Checks or Kefka. " +
                            "Final Kefka's defeat is always the last split.",
            Toast = WcScreen.Toast,
            ScreenOpen = () => WcScreen.Open,
            KeepDrawing = WcScreen.KeepDrawing,
        };

        // objectives, bosses, checks, characters and espers done right now (null: not in a WC game yet)
        static List<RunDone> Done()
        {
            var s = WcSeeds.Active;
            if (WcEvents.Flag(Last.Interpreter.DataStorage.Category.kScenarioFlag4, WcEvents.WcGameFlag) != 1) return null;
            var done = new List<RunDone>();
            for (int i = 0; i < s.Objectives.Count && i < 16; i++)
                if (WcObjectives.IsComplete(i)) done.Add(new RunDone("objective", $"{s.Objectives[i].Letter}", $"Objective {s.Objectives[i].Letter}: {s.Objectives[i].Result}"));
            for (int i = 0; i < s.Bosses.Count && i < 128; i++)
                if (WcTrack.BossDefeated(i)) done.Add(new RunDone("boss", $"{i}", s.Bosses[i].Name));
            foreach (var c in WcTrack.Checks)
                if (WcTrack.Done(c)) done.Add(new RunDone("check", c.Name, c.Name));
            for (int id = 1; id <= 14; id++)
                if (WcEvents.IsRecruited(id)) done.Add(new RunDone("character", $"{id}", WcTrack.CharacterNames[id]));
            foreach (var e in WcTrack.EsperIds())
                done.Add(new RunDone("esper", $"{e}", WcEvents.ContentName(e)));
            return done;
        }

        public static void Init(ConfigFile cfg) => Run.Init(cfg);
        internal static void LeftTitle(bool newGame) => Run.LeftTitle(newGame);
        internal static void Finish() => Run.Finish();   // the ending began: final Kefka is down (WcEvents.EndingCall)
        public static void Update(bool onTitle) => Run.Update(onTitle);
        internal static string MainState() => RunTimer.MainState();

        // the seed's spoiler log (wc_log.txt, made with -sl): only once this run is over
        internal static string SpoilerPath
        {
            get
            {
                var s = WcSeeds.Active;
                var p = s?.Dir == null ? null : Path.Combine(s.Dir, "wc_log.txt");
                return p != null && File.Exists(p) ? p : null;
            }
        }

        // what the tests and the other parts read
        internal static RunClock Clock => Run.Clock;
        internal static string CornerText() => Run.CornerText();
        internal static string SummaryText(int maxChars = 0) => Run.SummaryText(maxChars);
        internal static string SummaryPath => Run.SummaryPath;
        internal static void SetPractice() => Run.SetPractice();
        internal static string LiveSplitStatus => Run.LiveSplitStatus;
        internal static int TestPort { get => Run.TestPort; set => Run.TestPort = value; }
        internal static Dictionary<string, double> StateSeconds => Run.StateSeconds;
        internal static string Report() => Run.Report();
        internal static void TestFinish() => Finish();
        internal static void TestBattle() => Run.TestBattle();
        internal static void TestSplit() => Run.TestSplit();
    }
}
