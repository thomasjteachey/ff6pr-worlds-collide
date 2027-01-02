using System;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using Last.Defaine;
using PrKit;

namespace WorldsCollide.PR
{
    // The seed's say over how it may be played (issue 133; tools/wc_options.py has the flags): Extra Options, which comes with
    // Worlds Collide, takes its gameplay settings from the seed's flags, and Quick Save leaves the main menu unless a flag
    // keeps it (WcTrack). The two mods meet in the kit's OptionRules, so neither needs the other's code; its name and
    // files are data (data/wc_companion.json). The remaster's own boosters (EXP, Magic AP and gil multipliers, random battles
    // off) are locked in every such seed, with no flag for them: the kit's BoosterLock. So is BNW's XP Gain in a -bnw
    // seed (WcBnwRules): it stays on. A seed made before there were such
    // flags has no "options" and changes nothing, nor does a multiworld one.
    //
    // An Extra Options from before first_version there doesn't know the rules: with one installed over ours, such a seed doesn't start.
    static class WcOptions
    {
        internal static readonly string Name = Companion("name");
        static readonly string LoadedKey = Companion("loaded_key");

        static string Companion(string fact)
        {
            using var s = typeof(WcOptions).Assembly.GetManifestResourceStream("wc_companion.json");
            using var doc = JsonDocument.Parse(s);
            return doc.RootElement.GetProperty(fact).GetString();
        }

        static WcSeeds.Seed told;
        static bool toldAny;

        // it is installed, but too old to follow a seed's rules
        internal static bool TooOld => !Missing && OptionRules.Followed == 0;
        internal static bool Missing => AppDomain.CurrentDomain.GetData(LoadedKey) == null;

        // the seed's rules name a setting: it needs Extra Options to be the game its flags describe
        static bool NeedsIt(WcSeeds.Seed s) => s?.Options?.Count > 0;

        // why this seed can't be played here, or null
        internal static string Problem(WcSeeds.Seed s) =>
            OffRules(s) is { } off ? $"This seed can't be played: {off}."
            : s?.Options == null ? null
            : TooOld ? $"This seed needs a newer {Name} than the one installed."
            : Missing && NeedsIt(s) ? $"This seed's flags need {Name}, which isn't installed."
            : null;

        internal static string[] Remedy => OffRules(WcSeeds.Active) != null ? new[] { "Make a new seed below, or play another one." } : new[]
        {
            "It comes with Worlds Collide: extract WorldsCollide-PR.zip into the game folder",
            $"again, or get the latest {Name}. Then restart the game.",
        };

        // The seed was made with a flag that is turned off now (wc_flags.json "turned_off"), and this build doesn't have
        // that flag's rules (WcNoRules.cs): the seed's tables and monster pictures need them. Why it is off, or null.
        static string OffRules(WcSeeds.Seed s)
        {
#if !SHARED_RULES
            foreach (var flag in (s?.Flags ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                if (WcScreen.TurnedOff.TryGetValue(flag, out var why)) return why;
#endif
            return null;
        }

        // the main menu's Quick Save is taken out in this game
        internal static bool NoQuickSave => Plugin.WcMode && WcSeeds.Active is { Options: not null, QuickSave: false } && InGame;

        // the remaster's own boosters are locked in this game
        internal static bool NoBoosters => Plugin.WcMode && WcSeeds.Active is { NoBoosters: true } && InGame;

        // BNW's XP Gain stays on and leaves the Config menu (-bnw; WcBnwRules asks)
        internal static bool HoldXpGain => Plugin.WcMode && WcSeeds.Active is { HoldXpGain: true };

        static bool InGame => WcEvents.Flag(Last.Interpreter.DataStorage.Category.kScenarioFlag4, WcEvents.WcGameFlag) == 1;

        // each frame (WcRunner): Extra Options hears about a seed as it becomes the running game's
        internal static void Update()
        {
            BoosterLock.Update();
            var seed = Plugin.WcMode ? WcSeeds.Active : null;
            if (toldAny && ReferenceEquals(seed, told)) return;
            toldAny = true;
            told = seed;
            OptionRules.Give(seed?.Options, seed?.OptionsHelp);
            if (seed != null)
                Plugin.L.LogInfo(seed.Options == null ? "[wc] options: this seed leaves them to the player"
                    : $"[wc] options: Quick Save {(seed.QuickSave ? "on" : "off")}; boosters {(seed.NoBoosters ? "locked" : "the player's")}; {Name} {(TooOld ? "TOO OLD" : Missing ? "not installed" : "follows")} [{string.Join(", ", seed.Options.Select(o => $"{o.Key}={o.Value}"))}]");
        }

        public static void Patch(Harmony h)
        {
            BoosterLock.Patch(h, () => NoBoosters);
            // after the kit's hook on the same method, which notes a New Game as chosen
            var set = AccessTools.Method(typeof(Last.UI.KeyInput.TitleWindowController), "SetCommand");
            if (set == null || !Hooks.Patch(h, set, typeof(WcOptions), prefix: nameof(SetCommand_Prefix), priority: Priority.Last))
                Plugin.L.LogWarning($"[wc] options: the title menu can't hold back a seed that needs another {Name}");
        }

        public static bool SetCommand_Prefix(TitleCommandId id)
        {
            try
            {
                if (id is not (TitleCommandId.NewGame or TitleCommandId.StrongNewGame or TitleCommandId.LoadGame)) return true;
                if (!Plugin.WcMode || Problem(WcSeeds.Active) is not { } why) return true;
                WcEvents.NewGameChosenAt = -1000;
                Plugin.L.LogWarning($"[wc] options: {id} held back: {why}");
                WcScreen.ShowMain();   // its first rows say why
                return false;
            }
            catch (Exception e) { WcRunner.WarnOnce("options-title", e); return true; }
        }
    }
}
