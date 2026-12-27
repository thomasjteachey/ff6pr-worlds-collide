using System;
using System.Collections.Generic;
using BraveNewWorld.Rules;
using HarmonyLib;
using Last.Battle;
using PrKit.Ff6;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW's periodic effects (3.0 tick-calc.asm at C2/0AFF, c0.asm TickLogic, c2.asm:4439):
    //  * amounts, from the unit's own stats, + 2 and capped at 255 like a spell power:
    //      Regen        MaxHP/64 + Stamina*Level/16
    //      Poison, Sap  MaxHP / (Stamina/8 + 16)
    //    (vanilla: MaxHP*Stamina/1024). Monster Stamina is BNW's: max HP high byte + 1, <= 32.
    //  * Poison grows each tick by a counter c (damage x(1 + c/2)): characters c = 0, 2, 4...
    //    up to 31 (x16.5), monsters 0, 2, 5, 11, 23, 31; the counter starts over with the status.
    //  * variance: damage on characters BNW's Stamina-based one, on monsters and heals vanilla's.
    //  * when: the kit's SNES status clock with BNW's rules (SnesClockRules.BraveNewWorld: adds 75/90/60,
    //    Regen/Sap 4 of 8 status steps, Poison 2 of 8, Sleep/Stop 9 steps, Freeze 10, no Reflect timer,
    //    Condemned 41 - random(level)): Regen/Sap every 3.64 s, Poison every 7.27 s at normal speed.
    //    Before 0.26.65 the PR's own timers ran, Poison and Sap halved (8 s, 3 s) and Regen not (6 s);
    //    the user, 2026-12-04: Carbunkle's Regen out-healed Poison on Terra.
    // The kit supplies the game's damage and healing inputs.
    static class StatusTicks
    {
        internal static bool Enabled = true;
        static readonly Random Rng = new Random();
        static readonly Dictionary<IntPtr, int> poisonCounter = new Dictionary<IntPtr, int>();

        public static void Apply(Harmony h)
        {
            StatusTickHooks.RegisterDamage(h, ChooseDamage);
            StatusTickHooks.RegisterRegen(h, ChooseRegen);
            try
            {
                SnesStatusClock.Use(SnesClockRules.BraveNewWorld);
                var hostTicks = SnesStatusTicks.On;   // a host mod's own tick rules run while BNW's are off (BnwHost)
                SnesStatusTicks.On = () => BnwGate.Active ? Enabled : hostTicks();
                SnesStatusTicks.Tag = "[ticks]";
                // the clock's tick record (harness `ticks`) in BNW's harness runs too
                SnesStatusTicks.Testing = () => PrKit.TestRun.Running || GameHarness.Active;
                SnesStatusTicks.Patch(h);
            }
            catch (Exception e) { Hooks.WarnOnce("StatusTicks.clock", e); }
        }

        // a new battle starts every counter over
        public static void Track()
        {
            SnesStatusTicks.Track();
            var battle = BattlePlugManager.Instance();
            if ((battle == null || !battle.IsBattle()) && poisonCounter.Count > 0) poisonCounter.Clear();
        }

        static bool Stats(BattleUnitData u, out int maxHp, out int stamina, out int level, out bool player)
        {
            maxHp = stamina = level = 0;
            player = false;
            var p = u?.BattleUnitDataInfo?.Parameter;
            if (p == null) return false;
            maxHp = p.ConfirmedMaxHp();
            level = p.ConfirmedLevel();
            player = u.TryCast<BattlePlayerData>() != null;
            stamina = player ? Math.Clamp(p.ConfirmedVitality(), 0, 255) : BattleFormulas.MonsterStamina(maxHp);
            return maxHp > 0;
        }

        static int VanillaVariance(int d) => d * Rng.Next(224, 256) / 256 + 1;

        static bool MorphTick(BattleUnitData unit) => BattleFormulas.Damage && BattleFormulas.Morphed(unit);

        static int? ChooseDamage((BattleConditionFunction Condition, bool Poison) tick, int native)
        {
            if (!BnwGate.Active) return null;
            var (condition, poison) = tick;
            if (!Enabled || !Stats(condition.BattleUnitData, out int maxHp, out int stamina, out _, out bool player))
                return null;
            int d = Math.Min(255, maxHp / (stamina / 8 + 16) + 2);
            int counter = 0;
            if (poison)
            {
                var key = condition.Pointer;
                poisonCounter.TryGetValue(key, out counter);
                int next = counter == 0 ? 2 : player ? counter + 2 : counter * 2 + 1;
                poisonCounter[key] = Math.Min(31, next);
            }
            int now;
            if (player && MorphTick(condition.BattleUnitData))
                now = MorphMath.DamageTick(d, stamina, BattleFormulas.DefensiveVariance(stamina, Rng), counter);
            else
            {
                if (poison) d = d * (2 + counter) / 2;
                d = player ? d * BattleFormulas.DefensiveVariance(stamina, Rng) / 225 : VanillaVariance(d);
                now = Math.Max(1, d);
            }
            string what = poison ? "Poison" : "Sap";
            Hooks.NoteOnce("tick-" + what + (player ? "-p" : "-m"), () =>
                $"[ticks] {what} on a {(player ? "character" : "monster")} (MaxHP {maxHp}, Stamina {stamina}, step {counter}): game {native} -> BNW {now}");
            return now;
        }

        static int? ChooseRegen(BattleUnitData unit, int native)
        {
            if (!BnwGate.Active) return null;
            if (!Enabled || !Stats(unit, out int maxHp, out int stamina, out int level, out bool player))
                return null;
            int sp = Math.Min(255, maxHp / 64 + stamina * level / 16 + 2);
            int now = player && MorphTick(unit) ? MorphMath.RegenTick(sp, stamina, Rng.Next(224, 256)) : VanillaVariance(sp);
            Hooks.NoteOnce("tick-regen" + (player ? "-p" : "-m"), () =>
                $"[ticks] Regen (MaxHP {maxHp}, Stamina {stamina}, Lv {level}): game {native} -> BNW {now}");
            return now;
        }
    }
}
