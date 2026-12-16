using System;
using HarmonyLib;
using Last.Battle;
using Last.Systems;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW's fractional healing items (readme "Fractional Items"; its descriptions): Tonic cures 1/2 of max HP,
    // Potion 3/4, X-Potion 3/4 (party), Hi-Ether 3/4 of max MP, X-Ether 3/4 (party); Ether stays 50 MP, Elixir
    // and Megalixir full (their status cures are data: profile_bnw function_overrides). The PR heals a fixed
    // amount (the item's standard_value: 50 / 250 / 9999, 150 / 999) through its recovery calc; the result is
    // set to BNW's fraction of the target's max. PR item ids (the porter keeps vanilla's slots). Config:
    // [Battle] DamageRules. In battle; the menu's own item use is checked separately (QA).
    static class ItemHealRules
    {
        internal static bool Enabled = true;
        internal static int Applied;
        internal static string Last = "";

        public static void Apply(Harmony h)
        {
            if (!Enabled) return;
            // the kit's override phase: after BattleFormulas' factors, before the observers (DamageLog)
            if (!PrKit.Ff6.BattleCalcs.RegisterOverride(h, "bnw item heals", Heal))
                Plugin.L.LogWarning("[items] the kit's battle calc hooks are missing: healing items heal the game's amounts");
        }

        // (numerator, denominator, of MP?) for BNW's fractional items, or null
        internal static (int Num, int Den, bool Mp)? Fraction(int item) => item switch
        {
            1 => (1, 2, false),   // Tonic (the PR's Potion)
            2 => (3, 4, false),   // Potion (Hi-Potion)
            3 => (3, 4, false),   // X-Potion
            5 => (3, 4, true),    // Hi-Ether
            6 => (3, 4, true),    // X-Ether
            _ => null,
        };

        // GetRecoveryStatus / GetFixedBaseValueRecoveryStatus results of the fractional items, or null
        internal static PrKit.Ff6.CalcOverride? Heal(PrKit.Ff6.BattleCalc calc)
        {
            if (!BnwGate.Active) return null;
            if (!Enabled || (calc.Site != PrKit.Ff6.CalcSite.Recovery && calc.Site != PrKit.Ff6.CalcSite.FixedBaseRecovery)) return null;
            try
            {
                var item = calc.Provider?.item?.Item;
                if (item == null) return null;
                var f = Fraction(item.Id);
                if (f == null) return null;
                if (calc.NativeHitType != HitType.Recovery) return null;
                var target = calc.Provider.target;
                if (target == null) return null;
                int max = f.Value.Mp ? target.ConfirmedMaxMp() : target.ConfirmedMaxHp();
                if (max <= 0) return null;
                int want = Math.Max(1, max * f.Value.Num / f.Value.Den);
                Last = $"item {item.Id}: the PR's {calc.Value} -> BNW's {want} ({f.Value.Num}/{f.Value.Den} of max {(f.Value.Mp ? "MP" : "HP")} {max})";
                if (Applied++ < 5) Plugin.L.LogInfo("[items] " + Last);
                return new PrKit.Ff6.CalcOverride(want);
            }
            catch (Exception e) { Hooks.WarnOnce("ItemHealRules", e); return null; }
        }
    }
}
