using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    // Worlds Collide built without Brave New World's rules (the default since 0.6.88): WcBnwRules.cs with nothing behind it.
    // The rules are the submodule bnw-rules/, compiled in with SharedRules=true. Released builds don't have them while the
    // flag is turned off. A seed made with them isn't played (WcOptions.Problem): its monsters' pictures are theirs too.
    static class WcBnwRules
    {
        internal const string Flag = "-bnw";
        internal const bool Installed = false;
        internal const string Error = "this build of Worlds Collide was made without Brave New World's rules";
        static string warned;

        internal static bool On => false;
        internal static string DataPath => Path.Combine(WcDataDir.Root, "bnw", "bnw_data.json");
        internal static void Patch(Harmony h) => Plugin.L.LogInfo($"[bnw] {Error}");
        internal static void MakeImages() { }
        internal static void Switch(bool on) { }

        internal static void Update()
        {
            var flags = Plugin.WcMode ? WcSeeds.Active?.Flags : null;
            if (flags == warned) return;
            warned = flags;
            if (HasFlag(flags)) Plugin.L.LogWarning($"[bnw] this seed was made with -bnw, and {Error}: it can't be played");
        }

        internal static int GilTotal(int gil) => gil;
        internal static Action<Last.Data.BattleResultData> PrepareRewards(BattleRewardContext reward) => null;
        internal static StealOutcome? ChooseSteal(StealAttempt attempt) => null;
        internal static void NoteSteal(StealAttempt attempt, bool stolen) { }
        internal static void AddRunner(BepInEx.Unity.IL2CPP.BasePlugin plugin) { }
        internal static bool HasFlag(string flags) =>
            !string.IsNullOrEmpty(flags) && flags.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Contains(Flag);
    }

    static partial class WcTest
    {
        static List<(float, Func<bool>)> RulesPlan(string name) => null;
        static bool SharedRulesOn => false;
    }
}
