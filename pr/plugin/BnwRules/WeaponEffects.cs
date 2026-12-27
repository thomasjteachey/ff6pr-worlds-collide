using System;
using System.Collections.Generic;
using BraveNewWorld.Rules;
using HarmonyLib;
using Last.Battle;
using Last.Data;
using Last.Data.User;
using Last.Systems;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW's weapon effects the readme audit found missing (2026-11-21; plan docs/bnw_audit_2026-11-20/plan_weapons.md):
    //  * Anti-Air (Kunai, Ninjato, Orochi, Full Moon, Boomerang, Rising Sun, Wing Edge: weapon process HAWK_EYE;
    //    c2.asm HawkEye 2440-2452): on Fight only, x2 vs a grounded target (the PR's x1.5) and x3 vs a floating one
    //    (the PR's own); nothing on other commands. The PR answers CalcExecuteCorrection.GetHawkEyeCorrectionValue.
    //  * Zantetsuken / Ichimonji (process SWORD_THAT_CUTS_IRON; c2.asm Zantetsuken 5305 + Undead_Killer 5317): 25% per
    //    swing; against a death-immune target, or on Mug or a Jump landing, it's a x2 critical instead of the cut (the PR
    //    skips immune targets and cuts only on Fight). A target effect (C23DE7): its x2 multiplies with a critical swing.
    //  * Undead-Slayer (Demonsbane, Tarot: BNW effect F, the PR's weapons with effective_species 1 = undead; c2.asm
    //    Cleave 3084 -> KillZombie 111 -> Undead_Killer 5317): against an undead target, 50% per hit: a death-immune
    //    target, or Mug, takes a critical; else the hit also kills (KO added to its conditions). An attacker effect (C23FAE,
    //    before the critical roll): the kill lands on critical swings too, and the critical is 2 more increments, only
    //    while the attacker has none (not Morphed, Berserk, on Jump or Throw), summed with the swing's own critical.
    //    Its x2 against undead is the data's (effective_species).
    //  * Atma Weapon (PR weapon 30; c2.asm AtmaWpn 740, AtmaStat 6281): BNW's Fight with Stamina for Vigor, ignoring
    //    Defense, x (HP/256 + 1) / (MaxHP/256 + 1), no Level term. The PR keeps vanilla's: the Fight value x Level x
    //    the HP ratio / 64 + 1 (CalcExecuteFF6.PhysicalExecution, tools/decomp/physical; WcChallenges -saw) and
    //    BattleFormulas has already scaled that Fight to BNW's with Vigor, so this applies
    //    BnwFight(Stamina) / BnwFight(Vigor) x 64 / Level (logged: QA checks the Level term against a few HP ratios).
    //  * Dice (DICE / CHEAT_DICE): the PR already rolls BNW's dice (2, Fixed Dice 3, fair, the all-equal bonus x the
    //    value: c2.asm DiceDamage 3166 = CalcExecuteCorrection.IsDiceWeapon); BNW dropped the Berserk +50% the PR
    //    applies right after it (PhysicalExecution: CheckHaveCondition(user, 0x19a Bersak) -> x1.5), so a Berserk
    //    roller's dice value is divided by 1.5 first.
    //  * Chainsaw: no change needed. BNW cuts and, 25%, also kills a target that isn't death-immune; the PR picks the
    //    KO (ability 205: KO inflict, accuracy 255) 25% or the cut 75%, and EngineRules makes it the cut on immune
    //    targets: the same outcome (only the animation differs).
    // Fight-type strikes only (ability types 4 Attack, 15/16 Jump and its landing, 608 Mug): GetFightStatus also runs
    // for Blitzes and other physical skills, where the weapon's effect doesn't apply.
    // Still to do: the MP-crit procs (Punisher's crit spell, Quartrstaff all enemies, Doomstick X-Zone; plan 2.7-2.8).
    // Config: [Battle] DamageRules.
    static class WeaponEffects
    {
        internal static bool Enabled = true;
        const string Cleave = "SWORD_THAT_CUTS_IRON";
        const int AttackType = 4, JumpType = 15, JumpLandingType = 16, MugType = 608;
        const int UndeadSpecies = 1, AtmaWeapon = 30;
        static readonly HashSet<int> StrikeTypes = new HashSet<int> { AttackType, JumpType, JumpLandingType, MugType };
        static readonly Random Rng = new Random();
        internal static int Crits, Kills, Atmas, DiceBerserk;
        internal static string Last = "";

        public static void Apply(Harmony h)
        {
            if (!Enabled) return;
            Hooks.Patch(h, typeof(CalcExecuteCorrection), "GetHawkEyeCorrectionValue", typeof(WeaponEffects), postfix: nameof(HawkEye_Postfix));
            // the kit's phases on Fight results: Atma's factor joins BattleFormulas' product, and the critical or
            // KO effects are an override (before AuditRules' X-Fight critical, registered later)
            PrKit.Ff6.BattleCalcs.RegisterMultiplier(h, "bnw atma weapon", AtmaFactor);
            PrKit.Ff6.BattleCalcs.RegisterOverride(h, "bnw weapon effects", Effects);
            Hooks.Patch(h, typeof(CalcExecuteCorrection), "IsDiceWeapon", typeof(WeaponEffects), postfix: nameof(Dice_Postfix));
        }

        public static void HawkEye_Postfix(BattleActData battleActData, ref float __result)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || battleActData == null) return;
            try
            {
                if (battleActData.GetHawkEyeAttackType() == BattleActData.HawkEyeAttackType.None) return;
                bool fight = battleActData.Command?.Id == 1;
                float was = __result;
                if (!fight) __result = 1f;
                else if (Math.Abs(__result - 1.5f) < 0.01f) __result = 2f;   // grounded: BNW's x2 (floating x3 is the PR's)
                float now = __result;
                if (now != was)
                    Hooks.NoteOnce("bnw-antiair-" + (fight ? "fight" : "other"), () => $"[weapons] anti-air: the PR's x{was} -> BNW's x{now} ({(fight ? "Fight" : "not Fight")})");
            }
            catch (Exception e) { Hooks.WarnOnce("WeaponEffects.HawkEye", e); }
        }

        static bool DeathImmune(CharacterParameterBase p)
        {
            var m = p?.ConfirmedResistanceCondtionList();
            return m != null && m.ContainsKey(EngineRules.KoCondition) && m[EngineRules.KoCondition] == 1;
        }

        static PrKit.Ff6.CalcOverride Critical(int v) => new PrKit.Ff6.CalcOverride(Math.Min(9999, v * 2), HitType.Critical);

        // a strike (Fight, Jump, Mug) with the weapon in hand, or null
        static global::Last.Data.Master.Weapon StrikeWeapon(PrKit.Ff6.BattleCalc calc, out int type)
        {
            type = 0;
            var c = calc.Provider;
            if (!Enabled || calc.Site != PrKit.Ff6.CalcSite.Fight || c == null) return null;
            var weapon = c.GetCalcInfo()?.userWeapon;
            type = c.ability?.TypeId ?? 0;
            return weapon;
        }

        static double? AtmaFactor(PrKit.Ff6.BattleCalc calc)
        {
            if (!BnwGate.Active) return null;
            try
            {
                var weapon = StrikeWeapon(calc, out int type);
                var hit = calc.NativeHitType;
                if (weapon == null || weapon.Id != AtmaWeapon || calc.Provider.userCharaData == null || !StrikeTypes.Contains(type) ||
                    (hit != HitType.Hit && hit != HitType.Critical)) return null;
                return Atma(calc.Provider, calc.Value);
            }
            catch (Exception e) { Hooks.WarnOnce("WeaponEffects.Atma", e); return null; }
        }

        static PrKit.Ff6.CalcOverride? Effects(PrKit.Ff6.BattleCalc calc)
        {
            if (!BnwGate.Active) return null;
            try
            {
                var weapon = StrikeWeapon(calc, out int type);
                if (weapon == null) return null;
                var c = calc.Provider;
                var hit = calc.NativeHitType;
                // once per special weapon: what the effects saw (QA bnw-weapons 2026-11-21: Demonsbane and Zantetsuken
                // left no line, Atma did)
                if (weapon.ProcessProg == Cleave || weapon.EffectiveSpecies == UndeadSpecies)
                {
                    var t0 = c.target;
                    int wid = weapon.Id;
                    string prog = weapon.ProcessProg;
                    int sp = weapon.EffectiveSpecies;
                    bool undead0 = t0 != null && t0.IsUndead(), immune0 = DeathImmune(t0);
                    Hooks.NoteOnce($"bnw-weapon-seen-{wid}", () => $"[weapons] seen: weapon {wid} ({prog}, species {sp}): ability type {type}, " +
                                   $"hit {hit}, target undead {undead0}, death-immune {immune0}");
                }
                if (!StrikeTypes.Contains(type)) return null;
                if (hit != HitType.Hit && hit != HitType.Critical) return null;
                bool mugOrJump = type == MugType || type == JumpType || type == JumpLandingType;
                if (weapon.ProcessProg == Cleave) return CleaveCrit(c, calc.Value, weapon.Id, mugOrJump);
                if (weapon.EffectiveSpecies == UndeadSpecies) return UndeadSlayer(c, calc.Value, hit, weapon.Id, mugOrJump);
                return null;
            }
            catch (Exception e) { Hooks.WarnOnce("WeaponEffects.Fight", e); return null; }
        }

        static PrKit.Ff6.CalcOverride? CleaveCrit(CalcControllerProvider c, int v, int weaponId, bool mugOrJump)
        {
            bool immune = DeathImmune(c.target);
            if (!immune && !mugOrJump) return null;                 // the PR's own 25% cut handles the rest
            if (Rng.Next(256) >= 64) return null;                   // 1 in 4
            // a target effect (C23DE7, effect $0D): its x2 is the target's own increment group, so it multiplies with a
            // critical of the swing (x4), as on the SNES
            var crit = Critical(v);
            Crits++;
            Last = $"cleave crit: weapon {weaponId}, {(immune ? "death-immune target" : "Mug/Jump")}: {v} -> {crit.Value}";
            if (Crits <= 5) Plugin.L.LogInfo("[weapons] " + Last);
            return crit;
        }

        // BNW's Cleave (C23FAE) is the weapon's attacker effect: it runs before the critical roll (C2/33A3), its kill lands on
        // a swing that then crits too, and its critical adds 2 to the attacker's increments only while they are 0
        // (Undead_Killer: LDA $BC / BNE: none with Morph, Berserk, Jump or Throw), summed with a critical of the swing
        // (2 + 2: x3, not x4)
        static PrKit.Ff6.CalcOverride? UndeadSlayer(CalcControllerProvider c, int v, HitType hit, int weaponId, bool mugOrJump)
        {
            var t = c.target;
            if (t == null || !t.IsUndead()) return null;
            if (Rng.Next(256) >= 128) return null;                  // 50% (KillZombie: random < $80)
            if (DeathImmune(t) || mugOrJump)
            {
                if (BattleFormulas.AttackerSteps(c) > 0) return null;
                var crit = hit == HitType.Critical
                    ? new PrKit.Ff6.CalcOverride(Math.Min(9999, (int)Math.Round(v * DamageIncrements.Factor(2, 2))), HitType.Critical)
                    : Critical(v);
                Crits++;
                Last = $"undead-slayer crit: weapon {weaponId}, {(mugOrJump ? "Mug/Jump" : "death-immune undead")}: {v} -> {crit.Value}";
                if (Crits + Kills <= 6) Plugin.L.LogInfo("[weapons] " + Last);
                return crit;
            }
            Kills++;
            Last = $"undead-slayer kill: weapon {weaponId}, {v} damage + KO";
            if (Crits + Kills <= 6) Plugin.L.LogInfo("[weapons] " + Last);
            return new PrKit.Ff6.CalcOverride(v, HitType.Hit, new[] { EngineRules.KoCondition });
        }

        static double? Atma(CalcControllerProvider c, int v)
        {
            var a = c.attack;
            if (a == null) return null;
            int lv = Math.Max(1, a.ConfirmedLevel());
            int vig = a.ConfirmedPower(), sta = Math.Clamp(a.ConfirmedVitality(), 0, 255);
            int bp = BattleFormulas.StrikeBattlePower(c, a.TryCast<PlayerCharacterParameter>(), a);
            double withVig = BattleFormulas.BnwFight(lv, bp, vig), withSta = BattleFormulas.BnwFight(lv, bp, sta);
            if (withVig <= 0) return null;
            double f = withSta / withVig * 64.0 / lv;
            Atmas++;
            Last = $"atma: Lv {lv} BP {bp} Vigor {vig} Stamina {sta} HP {a.CurrentHP}/{a.ConfirmedMaxHp()}: the PR's {v} x{f:0.###} -> ~{Math.Min(9999, Math.Round(v * f))}";
            if (Atmas <= 5) Plugin.L.LogInfo("[weapons] " + Last);
            return f;
        }

        static BattleUnitData UnitOf(OwnedCharacterData o)
        {
            var units = BattlePlugManager.Instance()?.GetPlayerUnits();
            if (units == null || o == null) return null;
            foreach (var u in units)
            {
                var p = u?.TryCast<BattlePlayerData>();
                if (p?.ownedCharacterData != null && p.ownedCharacterData.Pointer == o.Pointer) return u;
            }
            return null;
        }

        // the PR multiplies a Berserk roller's dice by 1.5 right after this; BNW doesn't: the value it will scale is
        // 2/3 of the roll, so the damage comes out as rolled (within 1)
        public static void Dice_Postfix(OwnedCharacterData ownedCharacterData, ref int damageValue, bool __result)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || !__result || damageValue <= 0) return;
            try
            {
                var u = UnitOf(ownedCharacterData);
                if (u == null || !BattleUtility.CheckHaveConditions(u, global::Last.Defaine.ConditionType.Bersak)) return;
                int was = damageValue;
                damageValue = (2 * was + 1) / 3;
                DiceBerserk++;
                Last = $"dice: {ownedCharacterData.Name} is Berserk: {was} -> {damageValue} before the PR's x1.5 (BNW: no Berserk bonus)";
                Hooks.NoteOnce("bnw-dice-berserk", () => "[weapons] " + Last);
            }
            catch (Exception e) { Hooks.WarnOnce("WeaponEffects.Dice", e); }
        }
    }
}
