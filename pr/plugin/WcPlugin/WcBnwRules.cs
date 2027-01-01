using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using PrKit.Ff6;
using Shared = BraveNewWorld.PR;

namespace WorldsCollide.PR
{
    // -bnw, "Use BNW rules" (the user, 2026-12-10): a seed made with it plays by Brave New World's combat rules.
    // The seed is generated as any other, then the generator lays BNW's combat data over it (wc_seed.py, tools/
    // wc_bnw_overlay.py: monsters, their AI, spells, items, statuses, growth, BNW's monster pictures), and this
    // turns on BNW's rules (bnw-rules/, the submodule Brave New World itself is built from):
    // Esper Levels and Spell Points, its formulas, statuses, commands, ATB, waits, relics, items and enemy AI.
    // Since 0.6.54 BNW is the seed's base game (the user, 2026-12-10: "a BNW randomizer based on WC"): WC's flags
    // randomize BNW's version of what they randomize (tools/wc_bnw_random.py: espers, natural magic, stats, MP, dances,
    // who equips what with BNW's locks, prices), and a flag that's off leaves BNW's. The espers come as the seed's own
    // section (WcSeeds.Seed.BnwEspers -> BnwHost.SetEspers). WC's own steal, esper bonus and equip, Bushido charge,
    // relic penalty and Suplex rules stand down while it's on (WcBnwRules.On). The seed's characters, commands,
    // checks, rewards, shops, formations, bosses, scaling and challenges stay WC's.
    // The rules switch with the active seed (each frame); see BnwHost.SetActive for what stays until a restart.
    static class WcBnwRules
    {
        internal const string Flag = "-bnw";
        internal static bool Installed;
        internal static string Error;
        static string flagsFor;
        static bool seedHasFlag;

        // BNW's rules are on now (the active seed was made with -bnw)
        internal static bool On => Shared.BnwGate.Active;

        internal static string DataPath => Path.Combine(WcDataDir.Root, "bnw", "bnw_data.json");

        // what BNW answers where the kit keeps one policy for both mods: asked by WC's own while On. The rest of WC
        // reaches BNW's rules through this class alone, so it builds without them too (WcNoRules.cs)
        internal static int GilTotal(int gil) => Shared.BattleRewards.Mod.GilTotal(gil);
        internal static Action<Last.Data.BattleResultData> PrepareRewards(BattleRewardContext reward) =>
            Shared.BattleRewards.Mod.Prepare(reward);
        internal static StealOutcome? ChooseSteal(StealAttempt attempt) => Shared.CommandRules.ChooseSteal(attempt);
        internal static void NoteSteal(StealAttempt attempt, bool stolen) => Shared.CommandRules.NoteSteal(attempt, stolen);
        internal static void AddRunner(BepInEx.Unity.IL2CPP.BasePlugin plugin) => plugin.AddComponent<Shared.BnwRunner>();

        // after WC's own hooks (their kit settings are the host's that BNW's keep for its off state)
        internal static void Patch(Harmony h)
        {
            if (!File.Exists(DataPath))
            {
                Error = $"no {DataPath}";
                Plugin.L.LogWarning($"[bnw] BNW rules unavailable: {Error}");
                return;
            }
            // BNW's own options (the BNW mod's names and defaults) in a file of their own
            var cfg = new ConfigFile(Path.Combine(BepInEx.Paths.ConfigPath, "ff6mod.worldscollide.bnwrules.cfg"), true);
            Shared.BnwHost.HostClock = SnesClockRules.Vanilla;
            Shared.BnwHost.HostHitRates = () => WcPrCombat.ApplyHitRates(true);   // WC's lists (-prc: the PR's)
            Installed = Shared.BnwHost.Install(h, cfg, Options());
            if (!Installed) Error = "BNW's data didn't load (see the log)";
            harmony = h;
            SwitchLooks(false);
        }

        // BNW's battle effect looks (Mana Battery's blue orbs): the kit's EffectLooks has no on/off predicate, so its
        // table is swapped with the rules. A -bnw seed has BNW's changed effect rows as new ones, this far past BNW's
        // ids (tools/wc_bnw_overlay.py EFFECT_OFFSET): BNW's own id is Air Anchor's in the other seeds.
        internal const int EffectOffset = 10000;
        static Harmony harmony;
        static bool? looksOn;

        static void SwitchLooks(bool on)
        {
            if (looksOn == on) return;
            looksOn = on;
            PrKit.EffectLooks.Use(harmony, on ? Shared.BatteryEffect.Looks()
                .ToDictionary(kv => kv.Key + EffectOffset, kv => kv.Value) : null, null);
        }

        static Shared.BnwHost.Options Options()
        {
            Shared.Plugin.L = Plugin.L;   // before either entry point (MakeImages, Install)
            return new()
            {
                Standalone = false, DataPath = DataPath,
                ImageDir = Plugin.WcMode ? PrKit.MagiciteDir.FolderPath("WorldsCollide") : null,
                ImageSwitchDir = Path.Combine(WcDataDir.Root, "bnw", "images"),
                HoldXpGain = () => WcOptions.HoldXpGain,
            };
        }

        // Plugin.Load, after WcGameData's setup and before Magicite scans the folder on its first frame (Patch waits for
        // the game's frames, too late): BNW's monster pictures, made from this game into WC's Magicite folder. -bnw
        // seeds' monster rows name them; the final tower's (the PR's own key) switches with the rules, its two
        // versions kept in bnw/images.
        internal static void MakeImages()
        {
            if (!Plugin.WcMode || !File.Exists(DataPath)) return;
            try { Shared.BnwHost.MakeImages(Options()); }
            catch (Exception e) { Plugin.L.LogWarning($"[bnw] monster pictures: {e.Message}"); }
        }

        internal static void Switch(bool on)
        {
            var line = Shared.BnwHost.SetActive(on);
            if (line != null) Plugin.L.LogInfo(line);
            SwitchLooks(On);
        }

        // each frame (WcRunner): the active seed decides
        internal static void Update()
        {
            if (!Installed) return;
            var flags = Plugin.WcMode ? WcSeeds.Active?.Flags : null;
            if (!ReferenceEquals(flags, flagsFor))
            {
                flagsFor = flags;
                seedHasFlag = HasFlag(flags);
                if (seedHasFlag) Plugin.L.LogInfo($"[wc] options: XP Gain {(WcOptions.HoldXpGain ? "locked on" : "the player's")}");
            }
            Switch(seedHasFlag);
            // a -bnw seed randomizes BNW's espers (tools/wc_bnw_random.py): its own esper section while it's active;
            // a seed made before 0.6.54 has none and plays BNW's
            var line = Shared.BnwHost.SetEspers(seedHasFlag && Plugin.WcMode ? WcSeeds.Active?.BnwEspers : null);
            if (line != null) Plugin.L.LogInfo(line);
        }

        internal static bool HasFlag(string flags) =>
            !string.IsNullOrEmpty(flags) && flags.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Contains(Flag);
    }
}
