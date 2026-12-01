using System;
using System.Linq;
using HarmonyLib;
using PrKit.Ff6;
using SharedSkills = PrKit.Ff6.StartSkills;

namespace WorldsCollide.PR
{
    static class WcRages
    {
        internal static string LastRage => SnesRages.Last;

        public static void Patch(Harmony h)
        {
            SnesRages.NoLeap = () => On("-rnl");
            SnesRages.LearnRagesOnWin = () => On("-rnl");
            SnesRages.LearnLoresOnWin = () => On("-lel");
            SnesRages.Warn = WcRunner.WarnOnce;
            SnesRages.Tag = "[wc]";
            SnesRages.Apply(h, ownTriggers: false);
        }

        static bool On(string flag) => Plugin.WcMode && WcSeeds.Active != null && WcSeeds.Active.Flags.Split(' ').Contains(flag);

        internal static void StartSkills()
        {
            var seed = WcSeeds.Active;
            if (!Plugin.WcMode || seed == null) return;
            try
            {
                if (seed.StartSkills.TryGetValue("rages", out var rages)) SharedSkills.Teach(SharedSkills.Rage, rages, queue: false);
                if (seed.StartSkills.TryGetValue("lores", out var lores)) SharedSkills.Teach(SharedSkills.Lore, lores, queue: false);
                if (seed.StartSkills.TryGetValue("dances", out var dances)) SharedSkills.Teach(SharedSkills.Dance, dances, queue: false);
                SharedSkills.TeachPending();
            }
            catch (Exception e) { WcRunner.WarnOnce("start-skills", e); }
        }
    }
}
