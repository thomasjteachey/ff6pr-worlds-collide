using System;

namespace BraveNewWorld.Rules
{
    // BNW's damage increments ($BC, c2.asm IncDmgFunc C2/370B): every step adds half of the base hit,
    // and the steps of one group are summed before that one multiplication. The SNES applies two
    // groups, each with its own multiplication (C2/3414 for the attacker's, C2/0D34 per target):
    //   attacker: Jump +1 (a spear 2), Throw 2 (C2/17F6, C2/188D), Morph +1 (C2/336B, BNW), Berserk +1
    //             on physical hits (C2/336F), a critical +2 (C2/340C)
    //   target:   Man Eater +2, Hawk Eye +2/+4 (BNW), BNW's Undead Killer crit +2
    // The remaster multiplies a factor per bonus (Berserk x1.5 * critical x2 = x3, where BNW's
    // 1 + 2 steps give x2.5). Each of its factors matches the SNES for that bonus alone, so the
    // correction is BNW's sum over the remaster's product, for the attacker's group. The target
    // group multiplies with the attacker's in both games and needs nothing.
    public static class DamageIncrements
    {
        // one bonus alone: (2 + steps) / 2
        public static double Solo(int steps) => (2.0 + steps) / 2;

        // applied: the steps of the bonuses the remaster has already multiplied in, each as its own
        // factor; added: steps it doesn't apply at all (BNW's Morph, whose native x2 the plugin removes)
        public static double Factor(int added, params int[] applied)
        {
            int sum = added;
            double native = 1.0;
            foreach (int k in applied)
            {
                if (k <= 0) continue;
                sum += k;
                native *= Solo(k);
            }
            return Solo(sum) / native;
        }
    }
}
