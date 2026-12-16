using HarmonyLib;
using Last.Systems;
using PrKit.Ff6;
using Random = System.Random;
using PrKit.Seeds;

namespace WorldsCollide.PR
{
    // WC's Steal flags (data/steal.py, assembly in WC), on CalcControllerProvider.GetStealStatus:
    //  -sch "higher": StealValue = Level + 90 - target Level (vanilla's constant is 50); fails at
    //       0 or less, always works at 128+, else works if StealValue > random(0..99); the rare
    //       item 3/8 of the time (vanilla 1/8)
    //  -sca "always": always steals when the enemy has an item; rare 3/8 when it has both
    // Not done: the Thief Glove doubling under -sch.
    static class WcSteal
    {
        static readonly Random Rng = new Random();
        static string flagsFor;
        static int mode;  // 0 off, 1 higher, 2 always

        // -bnw: BNW's Steal (the kit's SnesSteal keeps one policy, so BNW's is asked from here)
        public static void Patch(Harmony h) => SnesSteal.Apply(h,
            a => WcBnwRules.On ? BraveNewWorld.PR.CommandRules.ChooseSteal(a) : Choose(a),
            (a, stolen) => { if (WcBnwRules.On) BraveNewWorld.PR.CommandRules.NoteSteal(a, stolen); });

        static void Refresh()
        {
            var flags = WcSeeds.Active?.Flags ?? "";
            if (flags == flagsFor) return;
            flagsFor = flags;
            var v = new FlagValues(WcScreen.Defs);
            v.Parse(flags);
            mode = v.IsOn("-sca") ? 2 : v.IsOn("-sch") ? 1 : 0;
        }

        static StealOutcome? Choose(StealAttempt attempt)
        {
            if (!Plugin.WcMode || WcSeeds.Active == null || WcBnwRules.On) return null;   // -bnw: BNW's Steal
            Refresh();
            if (mode == 0 || !attempt.HasItemTarget) return null;
            var calculator = attempt.Calculator;
            bool success = mode == 2;
            if (!success)
            {
                int value = calculator.attack.ConfirmedLevel() + 90 - (calculator.target?.ConfirmedLevel() ?? 0);
                success = value > 0 && (value >= 128 || value > Rng.Next(100));
            }
            int slot = attempt.Rare != 0 && (attempt.Common == 0 || Rng.Next(256) < 96) ? 2 : 1;
            return new StealOutcome(success ? HitType.Hit : HitType.Non, success ? slot : 0);
        }
    }
}
