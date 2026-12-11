using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Last.Management;

namespace WorldsCollide.PR
{
    // The run timer for racers (the user, 2026-11-29): a load-free clock per seed (RunClock) that
    // starts at a New Game and stops the moment final Kefka falls (the ending's first call, below),
    // splits on objectives / bosses / checks as the player picks, an optional timer in the corner,
    // and LiveSplit (LiveSplitClient: autostart, autosplit, game time = ours). Shown on the Track
    // menu's Timer page, which also has its options. A run is kept in its seed's folder
    // (run_timer.json), so a restart or an older save carries on from where the clock was.
    static class WcTimer
    {
        // sc_e_1006, the ending's script after the final battle (EncountBoss 472 in sc_e_1004), starts with it
        internal const string EndingCall = "エンディング用所持キャラクタークローンを作成";
        const string FileName = "run_timer.json";

        static ConfigEntry<bool> showEntry, liveSplitEntry;
        static ConfigEntry<string> splitsEntry;
        static ConfigEntry<int> portEntry;
        internal static readonly string[] SplitChoices = { "Objectives", "Objectives,Bosses", "Bosses", "Checks", "Kefka" };

        static RunClock clock = new RunClock();
        static string clockSeed;          // the seed id the clock belongs to
        static bool inGame;               // left the title into a game this session (the clock counts)
        static bool titleCounts;          // on the title from a running game (a game over): it still counts
        static bool counting;             // the last frame counted (for LiveSplit's pause)
        static float nextSave, nextPoll;
        static bool dirty;
        static readonly HashSet<string> seen = new HashSet<string>();   // what was done when this session's polling began
        static bool seenReady;
        static bool freshRun;             // a New Game's first poll: the starting party and espers go into the record at 0:00
        static string lastState = "";
        static float nextDeathCheck;
        static readonly Dictionary<int, bool> unitDead = new Dictionary<int, bool>();   // this battle's party, by unit index
        const string SummaryFile = "run_summary.txt";
        static LiveSplitClient ls;
        internal static int TestPort;     // a test's stand-in LiveSplit server (test runs connect to nothing else)
        internal static readonly Dictionary<string, double> StateSeconds = new Dictionary<string, double>();   // seconds per game state (tests)

        internal static bool Show => showEntry?.Value ?? false;
        internal static RunClock Clock => clock;
        internal static string LiveSplitStatus => ls == null ? "Off" : ls.Status;
        internal static string[] LiveSplitSent() => ls?.Sent() ?? Array.Empty<string>();

        public static void Init(ConfigFile cfg)
        {
            showEntry = cfg.Bind("Timer", "Show", false, "Show the run's time in the screen's corner (also on the Track menu's Timer page).");
            splitsEntry = cfg.Bind("Timer", "Splits", "Objectives",
                "When a split is taken (LiveSplit and the Timer page): Objectives, Objectives,Bosses, Bosses, Checks or Kefka. " +
                "Final Kefka's defeat is always the last split.");
            liveSplitEntry = cfg.Bind("LiveSplit", "Enabled", true,
                "Send the run to LiveSplit's TCP server (in LiveSplit: right-click > Control > Start TCP Server): it starts at a " +
                "New Game, splits, and its Game Time is this load-free time.");
            portEntry = cfg.Bind("LiveSplit", "Port", 16834, "LiveSplit's TCP server port (LiveSplit's Settings > Server Port).");
        }

        static bool Want(string kind) =>
            (splitsEntry?.Value ?? "Objectives").Split(',').Any(s => s.Trim().Equals(kind, StringComparison.OrdinalIgnoreCase));

        static LiveSplitClient Ls()
        {
            if (ls != null) return ls;
            ls = new LiveSplitClient { Log = m => Plugin.L.LogInfo(m) };
            ls.Start();
            return ls;
        }

        static void SyncLiveSplit()
        {
            bool test = WcTestState.Running;
            bool on = (test ? TestPort > 0 : liveSplitEntry?.Value ?? false) && !clock.Practice;   // practice runs send LiveSplit nothing
            if (!on && ls == null) return;
            var c = Ls();
            c.Port = test ? TestPort : portEntry?.Value ?? 16834;
            c.Enabled = on;
        }

        // --- the run's seed ------------------------------------------------------------

        static string PathFor(WcSeeds.Seed s) => s?.Dir == null ? null : Path.Combine(s.Dir, FileName);

        static void Follow(WcSeeds.Seed s)
        {
            if (s?.Id == clockSeed) return;
            Save(force: true);
            clockSeed = s?.Id;
            clock = new RunClock();
            var path = PathFor(s);
            try { if (path != null && File.Exists(path)) clock = RunClock.FromJson(File.ReadAllText(path)); }
            catch (Exception e) { WcRunner.WarnOnce("timer-read", e); }
            seen.Clear(); seenReady = false;
        }

        static void Save(bool force = false)
        {
            if (!dirty || clockSeed == null || WcTestState.Running) return;   // test runs never write the player's files
            if (!force && UnityEngine.Time.unscaledTime < nextSave) return;
            nextSave = UnityEngine.Time.unscaledTime + 10;
            try
            {
                var s = WcSeeds.Active;
                if (s?.Id != clockSeed) return;
                var path = PathFor(s);
                if (path == null) return;
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, clock.ToJson());
                File.Copy(tmp, path, true);
                File.Delete(tmp);
                dirty = false;
            }
            catch (Exception e) { WcRunner.WarnOnce("timer-save", e); }
        }

        // --- events ----------------------------------------------------------------------

        // WcSeeds.UpdateNewGame: the title was left, by a New Game or a loaded save
        internal static void LeftTitle(bool newGame)
        {
            var s = WcSeeds.Active;
            if (!Plugin.WcMode || s == null) { inGame = false; return; }
            Follow(s);
            inGame = true;
            titleCounts = false;
            seen.Clear(); seenReady = false;
            SyncLiveSplit();
            if (newGame)
            {
                clock.Start();
                freshRun = true;
                dirty = true;
                Save(force: true);
                Plugin.L.LogInfo($"[wc] timer: a new run on seed {WcSeeds.Describe(s)} (run {clock.Runs})");
                ls?.NewRun(0, false);
            }
            else if (clock.Running)
            {
                Plugin.L.LogInfo($"[wc] timer: the run carries on at {RunClock.Format(clock.Seconds)}");
                ls?.Resume(clock.Seconds, false);
            }
            counting = false;
        }

        // the ending began: final Kefka is down (WcEvents.SystemCall_Prefix)
        internal static void Finish()
        {
            if (!Plugin.WcMode || WcSeeds.Active == null) return;
            Follow(WcSeeds.Active);
            try { PollSplits(); } catch (Exception) { }   // the last second's checks and objectives into the record first
            if (!clock.Finish()) return;
            WcSeeds.Runs.Finish(WcSeeds.Active, clock.Practice ? 0 : clock.Final);
            dirty = true;
            Save(force: true);
            if (!clock.Practice) ls?.Final(clock.Final);
            WriteSummary();
            bool best = !clock.Practice && Math.Abs(clock.Best - clock.Final) < 1e-6 && clock.Runs > 1;
            Plugin.L.LogInfo($"[wc] timer: final time {RunClock.Format(clock.Final)} (best {RunClock.Format(clock.Best)})");
            WcScreen.Toast($"Final time: {RunClock.Format(clock.Final)}" + (clock.Practice ? "  (practice)" : best ? "  (best on this seed)" : "") +
                           "   Track > Summary");
        }

        static void Split(string key, string name)
        {
            if (!clock.AddSplit(key, name)) return;
            dirty = true;
            Save(force: true);
            Plugin.L.LogInfo($"[wc] timer: split {name} at {RunClock.Format(clock.Seconds)}");
            if (!clock.Practice) ls?.Split(clock.Seconds);
        }

        // --- every frame (WcRunner.Update) -----------------------------------------------

        public static void Update(bool onTitle)
        {
            if (!Plugin.WcMode) return;
            double dt = UnityEngine.Time.unscaledDeltaTime;
            if (onTitle)
            {
                if (inGame) { inGame = false; titleCounts = clock.Running; Save(force: true); }
            }
            bool loading = false;
            string state = onTitle ? "Title" : clock.Running || WcTestState.Running ? StateName(out loading) : "";
            bool count = clock.Running && WcSeeds.Active?.Id == clockSeed &&
                         (onTitle ? titleCounts && !WcScreen.Open : inGame && !loading);
            if (WcTestState.Running) { StateSeconds.TryGetValue(state, out var sec); StateSeconds[state] = sec + dt; }
            if (state != lastState)
            {
                if (state == "Battle" && clock.Running && inGame) { clock.AddBattle(); dirty = true; unitDead.Clear(); }
                lastState = state;
            }
            if (state == "Battle" && clock.Running && UnityEngine.Time.unscaledTime >= nextDeathCheck)
            {
                nextDeathCheck = UnityEngine.Time.unscaledTime + 0.25f;
                CountDeaths();
            }
            clock.Tick(dt, count);
            if (count) dirty = true;
            if (count != counting)
            {
                counting = count;
                if (clock.Running) ls?.Counting(count, clock.Seconds);
            }
            if (Show && (inGame || onTitle && clock.Started)) WcScreen.KeepDrawing();
            if (UnityEngine.Time.unscaledTime >= nextPoll)
            {
                nextPoll = UnityEngine.Time.unscaledTime + 1;
                SyncLiveSplit();
                if (inGame && !loading) PollSplits();
                Save();
            }
        }

        internal static string MainState() => StateName(out _);

        // the main game's scene state; Init, ChangeMap and FieldReady are loads (a map, a save: FieldReady is the new
        // map's setup before the player moves, 0.8 s on the PC, longer on slower machines), GotoTitle the way out
        static string StateName(out bool loading)
        {
            loading = false;
            try
            {
                var m = SceneManager.Instance?.GetCurrentSubSceneManager()?.TryCast<SubSceneManagerMainGame>();
                if (m == null) { loading = true; return "None"; }
                var st = m.GetCurrentState();
                loading = st == SubSceneManagerMainGame.State.Init || st == SubSceneManagerMainGame.State.ChangeMap ||
                          st == SubSceneManagerMainGame.State.FieldReady || st == SubSceneManagerMainGame.State.GotoTitle;
                return st.ToString();
            }
            catch (Exception) { loading = true; return "Error"; }
        }

        // objectives, bosses and checks done since the last poll (what was done when the session's
        // polling began never splits: a save loaded from before this version, say)
        static void PollSplits()
        {
            var s = WcSeeds.Active;
            if (s == null || !clock.Running || s.Id != clockSeed) return;
            if (WcEvents.Flag(Last.Interpreter.DataStorage.Category.kScenarioFlag4, WcEvents.WcGameFlag) != 1) return;
            var done = new List<(string Key, string Name, string Kind)>();
            try
            {
                for (int i = 0; i < s.Objectives.Count && i < 16; i++)
                    if (WcObjectives.IsComplete(i)) done.Add(($"objective:{s.Objectives[i].Letter}", $"Objective {s.Objectives[i].Letter}: {s.Objectives[i].Result}", "Objectives"));
                for (int i = 0; i < s.Bosses.Count && i < 128; i++)
                    if (WcTrack.BossDefeated(i)) done.Add(($"boss:{i}", s.Bosses[i].Name, "Bosses"));
                foreach (var c in WcTrack.Checks)
                    if (WcTrack.Done(c)) done.Add(($"check:{c.Name}", c.Name, "Checks"));
                for (int id = 1; id <= 14; id++)
                    if (WcEvents.IsRecruited(id)) done.Add(($"character:{id}", WcTrack.CharacterNames[id], "Characters"));
                foreach (var e in WcTrack.EsperIds())
                    done.Add(($"esper:{e}", WcEvents.ContentName(e), "Espers"));
            }
            catch (Exception e) { WcRunner.WarnOnce("timer-poll", e); return; }
            if (!seenReady)
            {
                // a New Game's first poll: what the seed starts with goes into the record (no splits); a loaded
                // save's already-done ones neither split nor go into the record
                foreach (var d in done)
                {
                    seen.Add(d.Key);
                    if (freshRun && (d.Kind == "Characters" || d.Kind == "Espers")) Record(d.Kind, d.Key, d.Name);
                }
                freshRun = false;
                seenReady = true;
                return;
            }
            foreach (var d in done)
            {
                if (!seen.Add(d.Key)) continue;
                Record(d.Kind, d.Key, d.Name);
                if (Want(d.Kind)) Split(d.Key, d.Name);
            }
        }

        static void Record(string kind, string key, string name)
        {
            // kinds by the record's names: Characters -> character, Espers -> esper, ...
            var k = kind == "Characters" ? "character" : kind == "Espers" ? "esper" : kind == "Bosses" ? "boss" :
                    kind == "Checks" ? "check" : "objective";
            if (clock.AddEvent(k, key.Substring(key.IndexOf(':') + 1), name)) dirty = true;
        }

        // party KOs: a party member going from standing to down in a battle (one already down when the battle
        // starts doesn't count)
        static void CountDeaths()
        {
            try
            {
                var units = Last.Battle.BattlePlugManager.Instance()?.GetPlayerUnits();
                if (units == null) return;
                for (int i = 0; i < units.Count; i++)
                {
                    var u = units[i];
                    if (u == null) continue;
                    bool dead = (u.BattleUnitDataInfo?.Parameter?.CurrentHP ?? 1) <= 0;
                    if (unitDead.TryGetValue(i, out var was) && !was && dead) { clock.AddDeath(); dirty = true; }
                    unitDead[i] = dead;
                }
            }
            catch (Exception e) { WcRunner.WarnOnce("timer-deaths", e); }
        }

        // the corner's line (WcScreen.Draw), null when nothing shows
        internal static string CornerText()
        {
            if (!Show || !clock.Started || WcSeeds.Active?.Id != clockSeed) return null;
            var p = clock.Practice ? "  practice" : "";
            return clock.Finished ? RunClock.Format(clock.Final) + "  final" + p : RunClock.Format(clock.Seconds) + p;
        }

        // --- the end-of-run summary (Track > Summary) and practice mode ----------------------

        internal static string SummaryText(int maxChars = 0)
        {
            var s = WcSeeds.Active;
            var seedLine = s == null ? "No seed" : $"Seed {s.SeedText}  hash {s.Hash}" + (string.IsNullOrEmpty(s.Preset) ? "" : $"  preset {s.Preset}");
            var text = clock.Summary($"Worlds Collide (Pixel Remaster) {Plugin.Version}", seedLine, maxChars);
            if (maxChars <= 0 && s != null) text += "\nFlags: " + s.Flags + "\n";
            return text;
        }

        internal static string SummaryPath => PathFor(WcSeeds.Active) is string p ? Path.Combine(Path.GetDirectoryName(p), SummaryFile) : null;

        static void WriteSummary()
        {
            if (WcTestState.Running) return;   // test runs never write the player's files
            try
            {
                var path = SummaryPath;
                if (path != null) File.WriteAllText(path, SummaryText());
            }
            catch (Exception e) { WcRunner.WarnOnce("timer-summary", e); }
        }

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

        internal static bool SpoilersOpen => clock.Finished && WcSeeds.Active?.Id == clockSeed;

        // practice mode turned on: this run is a practice one from here on (LiveSplit gets nothing more)
        internal static void SetPractice()
        {
            if (clock.Practice) return;
            clock.Practice = true;
            dirty = true;
            ls?.Idle();
            SyncLiveSplit();
            Save(force: true);
            Plugin.L.LogInfo("[wc] timer: practice mode on: this run is a practice run");
        }

        // --- the Track menu's Timer page's options ----------------------------------------

        internal static void ToggleShow() { if (showEntry != null) showEntry.Value = !showEntry.Value; }
        internal static void ToggleLiveSplit() { if (liveSplitEntry != null) { liveSplitEntry.Value = !liveSplitEntry.Value; SyncLiveSplit(); } }
        internal static bool LiveSplitOn => liveSplitEntry?.Value ?? false;
        internal static int Port => portEntry?.Value ?? 16834;

        internal static string SplitsLabel
        {
            get
            {
                var v = splitsEntry?.Value ?? "Objectives";
                return v.Replace(",", " + ").Replace("Kefka", "Final Kefka only");
            }
        }

        internal static void StepSplits(int dir)
        {
            if (splitsEntry == null) return;
            int i = Array.FindIndex(SplitChoices, c => c.Equals(splitsEntry.Value, StringComparison.OrdinalIgnoreCase));
            i = ((i < 0 ? 0 : i) + dir + SplitChoices.Length) % SplitChoices.Length;
            splitsEntry.Value = SplitChoices[i];
        }

        // tests: a run started as if by a New Game (the test's own New Game goes through LeftTitle too)
        internal static string Report() =>
            $"seed {clockSeed ?? "none"}, started {clock.Started}, finished {clock.Finished}, {RunClock.Format(clock.Seconds)}, " +
            $"splits {clock.Splits.Count} ({string.Join("; ", clock.Splits.Select(x => $"{x.Name} {RunClock.Format(x.Time)}"))}), " +
            $"livesplit {LiveSplitStatus}; states {string.Join(", ", StateSeconds.Select(kv => $"{kv.Key} {kv.Value:0.0}"))}";

        internal static void TestFinish() => Finish();
        internal static void TestBattle() { clock.AddBattle(); clock.AddDeath(); }
        internal static void TestSplit() => Split("test:1", "Test split");
    }
}
