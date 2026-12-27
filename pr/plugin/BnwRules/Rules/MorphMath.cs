using System;

namespace BraveNewWorld.Rules
{
    public static class MorphMath
    {
        // C2/336D adds one half of the base hit to the attacker's other increments (DamageIncrements),
        // whose factors the remaster has applied one by one: applied = their steps.
        public static double AttackFactor(params int[] applied) => DamageIncrements.Factor(1, applied);

        // C2/A65A doubles the incoming amount, then applies inverted Stamina.
        public static double IncomingFactor(int stamina) => 2.0 * (255 - Math.Clamp(stamina, 0, 96)) / 256;

        // Ticks are self-targeted. C2/370B adds the same truncated half for every
        // increment before variance. C2/0D3B adds one after the incoming multiplier.
        static int Outgoing(int power, int counter) => power + (counter + 1) * (power / 2);
        static int Incoming(int amount, int stamina) => amount * 2 * (255 - Math.Clamp(stamina, 0, 96)) / 256 + 1;

        public static int RegenTick(int power, int stamina, int variance) =>
            Incoming(Outgoing(power, 0) * variance / 256 + 1, stamina);

        public static int DamageTick(int power, int stamina, int variance, int counter)
        {
            int product = Outgoing(power, counter) * variance;
            // C2/A7AA divides the low word by 225 and adds 291 per overflow.
            int amount = (product & 0xFFFF) / 225 + (product >> 16) * 291 + 1;
            return Incoming(amount, stamina);
        }
    }
}
