using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using PrKit;
using HarmonyLib;
using UnityEngine;
using PrKit.Seeds;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    // Worlds Collide for the Pixel Remaster: make and play WC seeds inside the game, with the
    // website's options, no restart (WcScreen, WcGenerator, WcSeeds). A mod of its own: Brave
    // New World is a separate mod, never installed beside it (tools/deploy.sh --wc / --bnw).
    [BepInPlugin(Guid, "Worlds Collide (Pixel Remaster)", Version)]
    public class Plugin : BasePlugin
    {
        public const string Guid = "ff6mod.worldscollide";
        public const string Version = "0.6.88";
        internal static ManualLogSource L;
        internal static string Folder;
        internal static bool WcMode;
        internal static FeatureHost Features;   // the kit's features (SingleGamepad)
        internal static FlagSet FlagDefs;

        public override void Load()
        {
            L = Log;
            var loadClock = System.Diagnostics.Stopwatch.StartNew();
            var lapClock = System.Diagnostics.Stopwatch.StartNew();
            var laps = new System.Text.StringBuilder();
            void Lap(string name)   // startup time, one line at the end ([wc] load: ...)
            {
                laps.Append(laps.Length > 0 ? ", " : "").Append(name).Append(' ').Append(lapClock.ElapsedMilliseconds);
                lapClock.Restart();
            }
            Folder = Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? ".";
            Kit.Init(Log, "Worlds Collide");   // the modding kit (plugin/PrKit): LiveData, MagiciteDir, SingleGamepad, Seeds
            WcDataDir.Init();   // generator, baseline, seeds: in BepInEx/WorldsCollide, not under plugins (WcDataDir.cs)
            WcGenerator.PythonSetting = Config.Bind("Generator", "Python", "",
                "python.exe for the seed generator (run as a process). Empty: the bundled Python (generator/python), run " +
                "inside the game, else ProjectDir's pr/.venv.").Value.Trim();
            WcGenerator.ScriptSetting = Config.Bind("Generator", "Script", "",
                "wc_seed.py. Empty: the bundled one (generator/tools), else ProjectDir's pr/tools.").Value.Trim();
            WcGenerator.ProjectDir = Config.Bind("Generator", "ProjectDir", "",
                "The ff6-mod project folder, for a development PC without the bundle.").Value.Trim();
            WcSeeds.Keep = Config.Bind("Seeds", "Keep", 30, "How many generated seeds to keep (seeds that saves use are always kept).").Value;
            WcEvents.SkipStory = Config.Bind("Story", "SkipDialogue", true,
                "In a Worlds Collide game, skip the story's lines in event scenes, as WC does (townsfolk, menus' questions, " +
                "rewards and WC's own messages stay).").Value;
            var genji = Config.Bind("Battle", "GenjiGlove", "SNES",
                "The Genji Glove's damage penalty. SNES: vanilla's own (a bug): -25% when NOT holding two weapons, none with two. " +
                "PR: the Pixel Remaster's (-25% on Attack while dual wielding). None: no penalty.").Value.Trim();
            WcSnesRules.Genji = genji.Equals("PR", System.StringComparison.OrdinalIgnoreCase) ? PrKit.Ff6.GenjiRule.Pr
                : genji.Equals("None", System.StringComparison.OrdinalIgnoreCase) ? PrKit.Ff6.GenjiRule.None : PrKit.Ff6.GenjiRule.SnesBug;
            WcJoinLevels.Snes = !Config.Bind("Rules", "JoinLevels", "SNES",
                "Levels of characters who join. SNES: as WC's SNES game, a recruit keeps the seed's start level (or with -sal the average " +
                "of those recruited before) and a rejoin keeps its level. PR: the Pixel Remaster's own levelling on top (each join raised " +
                "to the others' average, plus an offset on a first join).").Value.Trim().Equals("PR", System.StringComparison.OrdinalIgnoreCase);
            // a new WC game's Config values (the game's Config menu opens only once a game runs)
            WcNewGameSettings.Init(Config);   // [NewGame], also rows on the WC screen
            WcTimer.Init(Config);   // the run timer and LiveSplit ([Timer], [LiveSplit])
            WcTracker.Init(Config); // the autotracker's file and web server ([Tracker])
            WcCheckMarks.Init(Config);   // the open checks on the world map ([Track])
            WcSoftReset.Init(Config);
            WcRaceSeeds.Init(Config);
            WcArchipelago.Init(Config);   // multiworld games ([Archipelago])
            InputDiag.Enabled = Config.Bind("Input", "LogPresses", false,
                "Log controller/keyboard presses frame by frame ([press] lines, at most 600 a session) to track down double presses.").Value;

            // Worlds Collide's data: its Magicite folder in Magicite's import directory (a separate
            // mod from Brave New World, installed on its own: tools/deploy.sh --wc)
            Lap("config");
            WcGameData.EnsureSetUp();    // a player's first start: the game's files it works from, made from this game
            Lap("game data");
            WcMode = MagiciteDir.Has("WorldsCollide") && WcGameData.Error == null;
            if (WcMode) L.LogInfo($"Worlds Collide's data: {MagiciteDir.FolderPath("WorldsCollide")}");
            else L.LogWarning($"Worlds Collide's data isn't installed (no WorldsCollide folder in {MagiciteDir.ImportDir}): seeds are off");
            WcBnwRules.MakeImages();     // -bnw: BNW's monster pictures, here in Load, before Magicite scans the folder
            Lap("bnw pictures");
            FlagSet defs;
            try
            {
                var flagFile = File.ReadAllText(Path.Combine(Folder, "wc_flags.json"));
                defs = FlagSet.Load(flagFile);
                WcScreen.ReadTurnedOff(flagFile);
            }
            catch (Exception e)
            {
                L.LogError($"can't read wc_flags.json: {e.Message}; the Worlds Collide screen is off");
                return;
            }
            Lap("flags");
            FlagDefs = defs;
            var harmony = new Harmony(Guid);
            // WC's own saves, apart from vanilla's (the user, 2026-11-19; PrKit/ModSaves.cs): a list per seed
            // (WcSeeds SavesPerSeed, issue 13) in folders Steam Cloud doesn't sync
            if (WcMode)
            {
                ModSaves.IsTestRun = () => WcTestState.Running || TestRun.Running;
                ModSaves.Apply(harmony, "WorldsCollide");
            }
            // one controller, one input on the Steam Deck ([Input] SingleGamepad; was WC's PadFix)
            // test runs: WC's own plan-driven checks (WcTest, -WcTest) and the kit's command harness
            // (a prkit_test request: test_batch.py kind "kit", the steps every kit mod's batches use)
            Features = new FeatureHost(Config, harmony);
            Features.Add(new SingleGamepad());
            Features.ApplyAll();
            PrKit.Ff6.HarnessBattle.Register();   // the kit's battle commands (units, unithp, cond, act, endfight), as BC and TED have
            PrKit.Ff6.HarnessStory.Register(harmony);   // and its story commands (story flags, answer, fieldnpc, fieldcell); its hook goes in on a harness run only
            PrKit.Ff6.HarnessShop.Register();   // and its shop commands (shopopen, shoplist, shopbuy): what a seed's shops sell, and for how much
            WcInput.Patch(harmony);
            InputDiag.Patch(harmony);
            Lap("input");
            WcSeeds.Init();
            Lap("seeds");
            WcSeeds.Patch(harmony);
            Lap("seed hooks");
            // The rest waits for the game's first frames (WcRunner, one part a frame), so the console
            // before the game window is shorter (the user, 2026-11-12: "the command prompt before the
            // game is the thing taking forever"): gameplay hooks wait here, while the WC screen
            // now waits until it is actually opened. Nothing they hook runs before the title,
            // seconds later; WcRunner's Update and OnGUI wait until the hooks are all in.
            Defer("title menu", () => WcTitleMenu.Patch(harmony));
            Defer("events", () => WcEvents.Patch(harmony));
            Defer("rewards", () => WcRewards.Patch(harmony));
            Defer("battle lifecycle", () => WcScaling.Patch(harmony));
            Defer("steal", () => WcSteal.Patch(harmony));
            Defer("track", () => WcTrack.Patch(harmony));
            // MP damage violet, MP healing light blue in the battle numbers (the kit's SnesMpNumbers; all mods, 2026-11-28)
            Defer("mp numbers", () => SnesMpNumbers.Apply(harmony, new SnesMpNumbersMod { Name = "Worlds Collide", Enabled = () => WcMode }));
            // the option hooks: one that fails (a game update, an ambiguous method) only turns its own
            // options off, not the whole plugin
            WcParity.Setup();   // the kit's SNES battle rules (PrKit/Ff6): on in a WC game
            foreach (var (name, patch) in new (string, Action<Harmony>)[]
            {
                ("coliseum", WcColiseum.Patch), ("battles", WcBattles.Patch), ("espers", WcEspers.Patch),
                ("equipment max", h => PrKit.Ff6.SnesEquipmentMax.Apply(h)),
                ("recruits", WcRecruits.Patch), ("rages", WcRages.Patch), ("items", WcItems.Patch), ("challenges", WcChallenges.Patch),
                ("achievements", WcAchievements.Patch), ("magitek", WcMagitek.Patch), ("veldt", WcVeldt.Patch),
                ("autobattle", SnesAutobattle.Patch), ("auto targets", h => AutoTargets.Apply(h, "[wc]")), ("throw recovery", h => PrKit.Ff6.ThrowRecovery.Apply(h, "[wc]")),
                // worn statuses stay at battle entry as on the SNES: gear whose Sap block now also blocks Regen
                // (the porter's linked statuses) leaves another piece's Auto-Regen on
                ("worn statuses", h => PrKit.Ff6.EquipmentConditionPriority.Apply(h, () => WcMode, allWorn: true)),
                ("ability sort", h => { if (WcMode) AbilitySorting(h); }),
                ("ability scaling", WcAbilityScaling.Patch), ("atb", SnesAtb.Patch), ("status ticks", SnesStatusTicks.Patch), ("encounters", WcEncounters.Patch), ("entrances", WcEntrances.Patch), ("warp", WcWarp.Patch), ("minimap", WcMinimap.Patch), ("map places", WcMapPlaces.Patch), ("options", WcOptions.Patch), ("enemy ai", WcEnemyAi.Patch),
                ("snes rules", WcSnesRules.Patch), ("join levels", WcJoinLevels.Patch), ("swdtech", WcSwdTech.Patch),
                ("bnw rules", WcBnwRules.Patch),   // last: BNW's rules keep WC's kit settings for when they're off (-bnw)
            })
                Defer(name, () => patch(harmony), $"{name} hooks failed, those options are off");
            // WcTest is intentionally not touched in a normal launch: its large IL2CPP type
            // costs about six seconds to initialize on the Deck. The cheap file check lives here.
            if (File.Exists(Path.Combine(BepInEx.Paths.BepInExRootPath, "wc_test.request")))
                WcTest.Init(harmony);
            LiveData.InitSelfTest();     // only when BepInEx/live_apply.request exists
            Lap("tests");
            var (py, script, err) = WcGenerator.Resolve();
            L.LogInfo($"Worlds Collide {defs.WcVersion}: {defs.Flags.Count} flags, {defs.Presets.Count} presets; generator: " +
                      (err ?? $"{py} {script}"));
            AddComponent<WcRunner>();
            WcBnwRules.AddRunner(this);   // BNW's per-frame checks, only while its rules are on (-bnw)
            Lap("runner");
            L.LogInfo($"[wc] load: {loadClock.Elapsed.TotalSeconds:0.00} s (ms: {laps}); {Deferred.Count} parts wait for the first frames");
        }

        // the start's later parts, one a frame from the first (WcRunner.Update)
        static readonly System.Collections.Generic.Queue<(string Name, Action Run, string OnError)> Deferred =
            new System.Collections.Generic.Queue<(string, Action, string)>();
        static readonly System.Text.StringBuilder deferredLaps = new System.Text.StringBuilder();
        static double deferredMs;
        static int deferredFrames;
        internal static bool Started => Deferred.Count == 0;

        // Sort / rearrange on the Abilities menu's Lore, Dance and Rage lists like Magic (kit AbilitySort), each with these
        // choices (Name shows as Alphabetical); Lore adds MP up / down
        static void AbilitySorting(HarmonyLib.Harmony h)
        {
            PrKit.Ff6.AbilitySort.Apply(h, PrKit.Ff6.AbilitySort.Lore, PrKit.Ff6.AbilitySort.Dance, PrKit.Ff6.AbilitySort.Rage);
            var o = new[] { PrKit.Ff6.AbilitySort.Option.Id, PrKit.Ff6.AbilitySort.Option.Name, PrKit.Ff6.AbilitySort.Option.Learned,
                            PrKit.Ff6.AbilitySort.Option.Custom };
            PrKit.Ff6.AbilitySort.Options(PrKit.Ff6.AbilitySort.Rage, o);
            PrKit.Ff6.AbilitySort.Options(PrKit.Ff6.AbilitySort.Dance, o);
            PrKit.Ff6.AbilitySort.Options(PrKit.Ff6.AbilitySort.Lore, o[0], o[1], o[2], o[3],
                PrKit.Ff6.AbilitySort.Option.MpAscending, PrKit.Ff6.AbilitySort.Option.MpDescending);
        }

        static void Defer(string name, Action run, string onError = null) => Deferred.Enqueue((name, run, onError ?? $"{name} failed"));

        internal static void RunDeferred()
        {
            if (Deferred.Count == 0) return;
            var (name, run, onError) = Deferred.Dequeue();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { run(); }
            catch (Exception e) { L.LogError($"[wc] {onError}: {e.GetType().Name}: {e.Message}"); }
            deferredMs += sw.Elapsed.TotalMilliseconds;
            deferredFrames++;
            deferredLaps.Append(deferredLaps.Length > 0 ? ", " : "").Append(name).Append(' ').Append((long)sw.Elapsed.TotalMilliseconds);
            if (Deferred.Count == 0)
                L.LogInfo($"[wc] first frames: {deferredMs / 1000:0.00} s over {deferredFrames} frames (ms: {deferredLaps})");
        }
    }

    public class WcRunner : MonoBehaviour
    {
        public WcRunner(IntPtr ptr) : base(ptr) { }
        static int sceneCheck;
        static bool onTitle;

        void Update()
        {
            if (!Plugin.Started)
            {
                Plugin.RunDeferred();     // the start's later parts first (Plugin.Load), one a frame
                return;
            }
            try
            {
                long t = WcPerf.Now();
                Plugin.Features?.Update(); t = WcPerf.Lap(0, "kit", t);
                InputDiag.Update(); t = WcPerf.Lap(1, "inputlog", t);
                WcSeeds.Update(); t = WcPerf.Lap(2, "seeds", t);
                WcOptions.Update();    // what the seed's flags allow of Extra Options
                WcPrCombat.Update();   // -prc: the PR's combat rules follow the active seed (before BNW's: its HostHitRates reads it)
                WcBnwRules.Update();   // -bnw: BNW's rules follow the active seed
                if (++sceneCheck % 10 == 1) onTitle = GameScene.OnTitle();
                WcSeeds.UpdateNewGame(onTitle);
                WcTimer.Update(onTitle);
                WcSoftReset.Update(onTitle);
                WcTracker.Update(onTitle);
                WcArchipelago.Update(onTitle);
                WcPractice.Update();
                WcRecruits.Update();
                MinimapMarks.Tick();
                if (WcScreenState.Active) WcScreen.Poll(); t = WcPerf.Lap(3, "screen-poll", t);
                WcObjectives.Poll(); t = WcPerf.Lap(4, "poll", t);
                if (WcScreenState.Active) WcScreen.Update(); t = WcPerf.Lap(5, "screen", t);
                BattleLifecycle.Update(formationWaitFrames: 30); t = WcPerf.Lap(6, "scaling", t);
                if (!WcBnwRules.On) WcEnemyAi.Update(); t = WcPerf.Lap(11, "enemy-ai", t);   // -bnw: BnwRunner runs the AI clock
                SnesStatusTicks.Track();
                SnesAutobattle.Watch();
                SnesColiseum.Update();   // no running from a Coliseum match
                SnesMpNumbers.Update();
                if (WcTestState.Running) WcTest.Update(); WcPerf.Lap(7, "test", t);
                LiveData.UpdateSelfTest();
                WcPerf.Frame();
            }
            catch (Exception e) { WarnOnce("update", e); }
        }

        void OnGUI()
        {
            if (!Plugin.Started) return;   // the screen isn't set up yet
            long t = WcPerf.Now();
            if (!WcScreenState.Active) return;
            try { WcScreen.Draw(); }
            catch (Exception e) { WarnOnce("draw", e); }
            finally { WcPerf.Lap(8, "gui", t); }
        }

        static readonly System.Collections.Generic.HashSet<string> warned = new System.Collections.Generic.HashSet<string>();

        internal static void WarnOnce(string key, Exception e)
        {
            if (warned.Add(key + e.GetType().Name)) Plugin.L.LogWarning($"[wc] {key}: {e}");
        }
    }
}
