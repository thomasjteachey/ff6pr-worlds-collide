using System.Collections.Generic;
using PrKit;
using HarmonyLib;
using Last.Management;
using Harness = PrKit.Harness;

namespace BraveNewWorld.PR
{
    // A test harness to play the game headless (the user, 2026-11-07: "make a test harness by
    // which you can communicate with the game efficiently and play the first battle yourself").
    // Since 2026-11-11 the harness itself is the modding kit's (plugin/PrKit/Harness.cs, pr/MODDING.md):
    // the 127.0.0.1:47811 listener, injected key presses, and ping | help | state | press | wait |
    // newgame | slots | load | warp | script | battle | encount | log. Brave New World adds its own:
    //   party            each character's level, magicite and spells (known, still learning)
    //   skipmsg on|off   the probe's message skip (FormulaProbe.SkipMessages) as well as the kit's
    //   quit             ends the probe run ("[probe] done", which tools/probe_headless.ps1 waits for)
    // Headless runs only: the probe request's "harness=1" (tools/probe_headless.ps1 -Extra "harness=1");
    // the run's saves are blocked like every probe run's (FormulaProbe.PatchNoSaves). The client is
    // tools/game_harness.py.
    static class GameHarness
    {
        internal static bool Active => Harness.Active;
        static readonly List<string> battlePhases = new List<string>();

        public static void Start(Harmony h, int port)
        {
            Harness.Register("party", _ => Party(), "party: each character's level, magicite and spells");
            Harness.Register("spells", SpellBank.HarnessSpells,
                "spells [status id] [learn <ability> | repair]: commands and spells in both copies (list, Magic menu); learn = the SP bank's teach, no SP");
            Harness.Register("skipmsg", a =>
            {
                bool on = a.Length > 0 && a[0] == "on";
                FormulaProbe.SkipMessages = Harness.SkipMessages = on;
                return $"messages {(on ? "skipped" : "shown")}";
            }, "skipmsg on|off: scripts' message boxes complete at once");
            Harness.Register("quit", _ =>
            {
                FormulaProbe.Quit("harness: quit");
                return "quitting";
            }, "quit: end the probe run");
            AiFights.Register();   // aikeep, ko, aistat, endfight: the monster-AI fights (tools/ai_fights.py)
            DreamTest.Register();  // dreamparty, dreamstate: Cyan's dream (tools/port_bnw_dream.py)
            SceneTests.Register(); // gil: BNW's added scenes (tools/port_bnw_added_scenes.py)
            ActQueueProbe.Register(h);
            FieldMoveProbe.Register(h);
            Harness.Register("statustext", _ => EsperLevelDisplay.HarnessStatusText(),
                "statustext: the open status screen's EXP / Magicite / Next EL rows as drawn");
            Harness.Register("victoryrows", _ => EsperLevelDisplay.HarnessVictoryRows(),
                "victoryrows: the open victory screen's character list (EXP, Next Level in, Next EL in) as drawn");
            BattleLifecycle.Entered += _ => battlePhases.Add("entered");
            BattleLifecycle.FormationReady += _ => battlePhases.Add("ready");
            BattleLifecycle.ObserveVictory(h, _ => battlePhases.Add("victory"));
            BattleLifecycle.Exited += result => battlePhases.Add($"exit {result}");
            Harness.Register("battlephases", _ => "battle phases: " + string.Join(", ", battlePhases),
                "battlephases: shared lifecycle observations for this probe");
            Harness.Start(h, port);
        }

        public static void Update()
        {
            Harness.Update();
            AiFights.Update();
        }

        static string Party()
        {
            var udm = UserDataManager.Instance();
            var list = udm?.OwnedCharacterList;
            if (list == null) return "no characters";
            var parts = new List<string>();
            foreach (var c in list)
            {
                if (c == null) continue;
                var known = new List<int>();
                var partial = new List<string>();
                if (c.OwnedAbilityList != null)
                    foreach (var a in c.OwnedAbilityList)
                    {
                        if (a?.Ability == null) continue;
                        if (a.SkillLevel >= 100) known.Add(a.Ability.Id);
                        else partial.Add($"{a.Ability.Id}:{a.SkillLevel}");
                    }
                known.Sort();
                parts.Add($"{c.Name} ({c.characterStatusId}, lv {c.Parameter.ConfirmedLevel()}, magicite {c.MagicStoneId}): {known.Count} known [{string.Join(" ", known)}]" +
                          (partial.Count > 0 ? $"; below 100 [{string.Join(" ", partial)}]" : ""));
            }
            var magic = new List<int>();
            if (udm.OwnedMagicList != null) foreach (var id in udm.OwnedMagicList) magic.Add(id);
            magic.Sort();
            return string.Join(" | ", parts) + $" || party magic list {magic.Count} [{string.Join(" ", magic)}]";
        }
    }
}
