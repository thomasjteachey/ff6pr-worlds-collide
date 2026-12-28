using System;
using System.Linq;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    // -prc, "Use PR Combat Rules" (the user, 2026-12-11: "a flag to revert the snes combat rules and defer to PR"): a
    // seed made with it fights by the Pixel Remaster's own battle engine instead of the SNES rules WC puts back:
    //  * WcParity's kit rules: SnesAtb (the SNES's ATB fill and every command's wait), SnesStatusTicks (status timers
    //    on the SNES clock), SnesAutobattle;
    //  * WcSwdTech: Bushido charges as the PR's chant, not SNES WC's gauge;
    //  * WcSnesRules: Umaro's attack odds and the thrown Mog's critical, the x1.25 hit-rate statuses (the PR's list
    //    with Charm), the Offering / Genji Glove penalties, Suplex's misses,
    //    no criticals on one's own side.
    // The seed itself is the same as without it (the generator only takes the flag out before WC runs): WC's monsters,
    // their SNES scripts (WcEnemyAi), ability scaling, steals, rewards and the rest stay WC's, and so do the kit's fixes
    // that aren't SNES rules (AutoTargets, ThrowRecovery, SnesEquipmentMax). -bnw wins over it: BNW's rules are built
    // on the SNES engine.
    // The rules switch with the active seed (each frame, before WcBnwRules.Update).
    static class WcPrCombat
    {
        internal const string Flag = "-prc";
        static string flagsFor;
        static bool seedHasFlag;
        static bool? hitRatesPr;   // the hit-rate lists last set: the PR's (true) or the SNES's (false)

        // the PR's combat rules now: the active seed was made with -prc (and not -bnw)
        internal static bool On => seedHasFlag;

        // each frame (WcRunner)
        internal static void Update()
        {
            var flags = Plugin.WcMode ? WcSeeds.Active?.Flags : null;
            if (!ReferenceEquals(flags, flagsFor))
            {
                flagsFor = flags;
                bool was = seedHasFlag;
                seedHasFlag = HasFlag(flags, Flag) && !HasFlag(flags, WcBnwRules.Flag);
                if (seedHasFlag != was)
                    Plugin.L.LogInfo(seedHasFlag ? "[wc] -prc: the Pixel Remaster's combat rules" : "[wc] WC's SNES combat rules");
            }
            if (WcBnwRules.On) hitRatesPr = null;   // BNW's lists; put back by WcBnwRules' HostHitRates when they go off
            else ApplyHitRates(false);
        }

        // the game's hit-rate status lists for the rules now: the PR's own, or the SNES's (no Charm in the x1.25 list)
        internal static void ApplyHitRates(bool force)
        {
            if (!force && hitRatesPr == On) return;
            hitRatesPr = On;
            var line = SnesHitRates.Set("WC", On ? null : SnesHitRates.NotOnSnes, null);
            WcSnesRules.HitRates = line;
            if (line != null) Plugin.L.LogInfo(line);
        }

        internal static bool HasFlag(string flags, string flag) =>
            !string.IsNullOrEmpty(flags) && flags.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Contains(flag);
    }
}
