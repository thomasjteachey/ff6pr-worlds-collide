using System;
using System.Linq;
using HarmonyLib;
using Last.Battle;
using Last.Management;
using PrKit;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    // Bushido's charge = SNES WC's SwdTech (players, 2026-12-03: "swdtek 7 though is much slower" than SNES WC
    // with -fst). The SNES: SwdTech opens a gauge (C1/7D80) 16 frames after the command is chosen; $7B82 steps
    // every frame whose counter AND the mask ($0E AND #$03 in vanilla: every 4 frames; WC's -fst writes $00 at
    // ROM 0x17D87: every frame) and technique N is up at 32 (N - 1); the pick sets the command's wait ($10,
    // C2/067B) 2 frames later, and the act is ready when the wait timer runs out (SnesAtbRules.WaitSeconds).
    // Measured in the windowless harness (tools/snes_swdtech_charge.py, Speed 33): -fst 67 99 131 161 195 227
    // 259 289 frames, vanilla 961 for the eighth. The PR picks the technique from a list and charges it as the
    // act's chant (BattleProgressATBFF6.GetChantingTime: ability_wait seconds for a Bushido command, no Speed,
    // Haste or Slow term); the kit's SnesAtb gives every command its SNES wait only. Here the chant becomes
    // the SNES's gauge for that technique + the wait. A copied (Mimic) Bushido keeps Mimic's wait (no gauge).
    static class WcSwdTech
    {
        public const int Command = 12, FirstAbility = 124;
        public static int Retimed;
        public static bool Enabled = true;          // the headless check turns it off to measure the game's own

        // frames from SwdTech chosen to the wait set, for technique index n (0-7) at a step every `step` frames
        public static int GaugeFrames(int n, int step) => 16 + (n <= 0 ? 0 : (32 * n - 1) * step) + 2;

        // the gauge's step: 1 with -fst, else vanilla's 4
        public static int Step() => (WcSeeds.Active?.Flags ?? "").Split(' ').Contains("-fst") ? 1 : 4;

        public static double ChargeSeconds(int n, int speed, bool haste, bool slow, int step) =>
            GaugeFrames(n, step) / (SnesAtbRules.TicksPerSecond * 2) + SnesAtbRules.WaitSeconds(16, speed, false, 0, haste, slow);

        public static void Patch(Harmony h)
        {
            var m = AccessTools.Method(typeof(BattleProgressATBFF6), "GetChantingTime");
            if (m == null) throw new MissingMethodException("BattleProgressATBFF6.GetChantingTime");
            // after the kit's SnesAtb postfix (it sets the command wait; this sets the whole charge)
            h.Patch(m, postfix: new HarmonyMethod(typeof(WcSwdTech), nameof(Chanting_Postfix)) { priority = Priority.Last });
        }

        public static void Chanting_Postfix(BattleActData battleActData, ref float __result)
        {
            try
            {
                if (!Enabled || WcBnwRules.On || WcPrCombat.On || !Plugin.WcMode || WcSeeds.Active == null || battleActData == null || !SnesAtb.CommandWaits) return;
                if ((battleActData.Command?.Id ?? 0) != Command || battleActData.isCopiedAct || battleActData.isManipulateAttack) return;
                var abilities = battleActData.abilityList;
                var ab = abilities != null && abilities.Count > 0 ? abilities[0] : null;
                int n = (ab?.Id ?? 0) - FirstAbility;
                if (n < 0 || n > 7) return;
                var u = battleActData.AttackUnitData;
                var p = u?.BattleUnitDataInfo?.Parameter;
                if (p == null || u.TryCast<BattleEnemyData>() != null) return;
                bool haste = false, slow = false;
                var list = p.CurrentConditionList;
                if (list != null)
                    foreach (var c in list)
                    {
                        if (c == null) continue;
                        if (c.ConditionType == SnesAtbRules.HasteType) haste = true;
                        else if (c.ConditionType == SnesAtbRules.SlowType) slow = true;
                    }
                int step = Step();
                double secs = ChargeSeconds(n, p.ConfirmedAgility(), haste, slow, step);
                float speed = BattleUtility.GetBattleSpeedByConfigValue(UserDataManager.Instance()?.Config?.BattleSpeed ?? 2);
                float was = __result;
                __result = (float)(secs * speed);                // the chant counts down at the battle speed
                Retimed++;
                if (Retimed <= 3)
                    Plugin.L.LogInfo($"[wc] Bushido: technique {n + 1} charges {secs:0.00} s (the SNES's gauge, a step every {step} frame(s), + its wait; the chant was {was:0.00})");
            }
            catch (Exception e) { Hooks.WarnOnce("wc.swdtech", e); }
        }
    }
}
