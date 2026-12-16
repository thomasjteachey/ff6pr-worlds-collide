using System;
using System.Collections.Generic;
using BraveNewWorld.Rules;
using HarmonyLib;
using Last.Battle;
using Last.Data;
using Last.Data.User;
using UnityEngine;
using Random = System.Random;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW's rules for relic and weapon effects the game data can't express (BNW asm refs):
    //  * two-handed grip: Battle Power x1.5 (c2.asm 4914 PlayerPhys), not the PR's x2. The PR
    //    multiplies a character's whole attack by EquipmentAbilityData.TwoHandedMagnification (2)
    //    inside PlayerCharacterParameter.ConfirmedAttack / GetArmConfirmedAttack whenever
    //    OwnedCharacterData.HasTwohand: the character has ability 251 and holds one weapon that
    //    isn't on its InvaliteTwoHandeds list with the other hand empty (decompiled
    //    tools/decomp/twohand). In BNW only its 15 grip weapons give 251 (weapon byte 12 bit 3:
    //    the 7 spears, 7 katanas, Excalibur, all two-hand capable, byte 19 bit 6), so the game's
    //    check is BNW's (c2.asm 799-850: no grip beside a shield or a second weapon); only the
    //    factor changes. Bushido gets x1.5 from any grip weapon worn, shield or not
    //    (c2.asm C2/185B BushidoCommand checks only the relic bit: BattleFormulas), and the
    //    Windslash / Aero procs x1.5 when gripped, else x0.75 (c2.asm Wpn_Chk);
    //  * Black Belt counter: chance (Stamina + 32) / 129 (c2.asm 3753-3757), not a flat %;
    //  * Dragon Horn: 25% chance of one extra bounce (c2.asm 1155-1167);
    //  * MP critical hits cost Level / 2 MP, halved by the half-MP relics (c2.asm 3018, 88);
    //  * +25% magic relics don't stack (c2.asm 731);
    //  * an equipped esper's +25% physical / magic bonus (c0.asm 296-330: Alexandr, Ragnarok)
    //    counts like the relic.
    //  * dual wield and Offering are weapon properties in BNW (equip abilities 252/253 from
    //    weapon byte 12 bits 4/0; the PR checks the Genji Glove / Offering accessories, whose
    //    slots BNW turned into consumables): physical damage of Fight-type commands -25% when
    //    holding two weapons and -25% with an Offering weapon (c2.asm 2104-2125, the Genji
    //    effect is on only for weapon/weapon, 799-844), and Offering strikes twice, not 4
    //    times (c2.asm 1099). Through the game's own corrections (types 0/1, applied on
    //    Fight) and its "disorderly shoot" (Offering) attack.
    // Values the PR's code keeps to itself (the boost multipliers, the MP crit cost) are
    // logged the first time, to confirm these hooks read them right.
    static class RelicRules
    {
        internal static bool Enabled = true;
        static BnwData D => EsperHooks.D;
        static readonly Random Rng = new Random();
        const int HalfMpAbility = 291;      // equip ability of the "MP cost / 2" relics (function 62)
        const int OfferingAbility = 253;    // BNW weapon property "Offering" (weapon byte 12 bit 0)
        const int GripAbility = 251;        // the two-handed grip (vanilla's Gauntlet; BNW weapon byte 12 bit 3)
        const float RelicBoost = 0.25f;     // +25% from a physical or magic relic
        static bool constantsSet;

        public static void Apply(Harmony h)
        {
            if (!PrKit.Ff6.BlackBeltCounters.RegisterChance(h, "bnw black belt", BlackBeltChance))
                Plugin.L.LogWarning("[relics] Black Belt keeps the game's 75%: the shared Black Belt hook is missing");
            Hooks.Patch(h, typeof(Serial.FF6.Management.SerialBattleUtility), "CanContiniusJumpAttack", typeof(RelicRules), postfix: nameof(Jump_Postfix));
            Hooks.Patch(h, typeof(JumpEffectActFunction), "SetContiniusJumpData", typeof(RelicRules), prefix: nameof(JumpQueue_Prefix));
            Hooks.Patch(h, typeof(JumpEffectActFunction), "InitPrepareState", typeof(RelicRules), prefix: nameof(JumpPrepare_Prefix));
            Hooks.Patch(h, typeof(JumpEffectActFunction), "SetAddtiionAbility", typeof(RelicRules), prefix: nameof(JumpHand_Prefix));
            Hooks.Patch(h, typeof(FightActFunctionToAddAbility), "SetAddtiionAbility", typeof(RelicRules), prefix: nameof(XFightProc_Prefix), postfix: nameof(XFightProc_Postfix));
            var calc = typeof(CalcExecuteCorrection);
            Hooks.Patch(h, calc, "IsUseMpCriticalOccurrence", typeof(RelicRules), postfix: nameof(MpCrit_Postfix));
            Hooks.Patch(h, calc, "GetAccessoryPhysicalCorrectionValue", typeof(RelicRules), postfix: nameof(Physical_Postfix));
            // GetAccessoryMagicCorrectionValue is inlined (no call sites), so the magic rule sits on the count
            // MagicExecution reads: GetEquipAccessoryNum(user, MagicCorrectionAccessoryIds[0]) (x1 + 0.25 x count)
            Hooks.Patch(h, calc, "GetEquipAccessoryNum", typeof(RelicRules), postfix: nameof(MagicCount_Postfix));
            var util = typeof(Serial.FF6.Management.SerialBattleUtility);
            Hooks.Patch(h, util, "CreateContinuousActData", typeof(RelicRules),
                prefix: nameof(Continuous_Prefix), postfix: nameof(Continuous_Postfix));
            Hooks.Patch(h, util, "IsSecondlyAttack", typeof(RelicRules), postfix: nameof(SecondlyAttack_Postfix),
                args: new[] { typeof(OwnedCharacterData) });
            Hooks.Patch(h, util, "IsDisorderlyShootAttack", typeof(RelicRules), postfix: nameof(OfferingUnit_Postfix),
                args: new[] { typeof(BattleUnitData) });
            Hooks.Patch(h, util, "IsDisorderlyShootAttack", typeof(RelicRules), postfix: nameof(OfferingAct_Postfix),
                args: new[] { typeof(BattleActData) });
            var pcp = typeof(PlayerCharacterParameter);
            Hooks.Patch(h, pcp, "ConfirmedAttack", typeof(RelicRules), prefix: nameof(Attack_Prefix), postfix: nameof(Attack_Postfix));
            Hooks.Patch(h, pcp, "GetArmConfirmedAttack", typeof(RelicRules), prefix: nameof(Attack_Prefix), postfix: nameof(Attack_Postfix));
            Hooks.Patch(h, typeof(OwnedCharacterData), "get_HasTwohand", typeof(RelicRules), postfix: nameof(HasTwohand_Postfix));
        }

        // --- two-handed grip ---------------------------------------------------------------

        [ThreadStatic] static int attackDepth;
        [ThreadStatic] static bool gripSeen;

        // While the game computes a character's attack its HasTwohand answers no (so no x2), and
        // the attack it then returns gets BNW's x1.5. __state keeps an enclosing call's flag.
        public static void Attack_Prefix(out bool __state)
        {
            if (!BnwGate.Active) { __state = default; return; }
            __state = gripSeen;
            gripSeen = false;
            attackDepth++;
        }

        public static void Attack_Postfix(ref int __result, bool __state)
        {
            if (!BnwGate.Active) return;
            if (attackDepth > 0) attackDepth--;
            bool seen = gripSeen;
            gripSeen = __state;
            if (!seen) return;
            try
            {
                int was = __result;
                __result = BattleMath.Grip(was);   // BNW: BP + BP / 2 (16-bit, past the 255 a hand holds)
                int now = __result;
                Hooks.NoteOnce("grip", () => $"[relics] two-handed grip: attack {was} -> {now} (BNW x1.5, not the game's x2)");
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.Grip", e); }
        }

        internal static bool TestGrip;   // tests: the character counts as gripping (the game's own check)

        public static void HasTwohand_Postfix(ref bool __result)
        {
            if (!BnwGate.Active) return;
            if (TestGrip) __result = true;
            if (attackDepth <= 0 || !__result || !Enabled || FormulaProbe.Active) return;
            gripSeen = true;
            __result = false;
        }

        // the game's own answer (outside an attack computation), for the proc spells
        internal static bool Gripping(OwnedCharacterData c)
        {
            if (c == null) return false;
            int depth = attackDepth;
            attackDepth = 0;
            try { return c.HasTwohand; }
            finally { attackDepth = depth; }
        }

        // a grip weapon worn (BNW's relic bit, which Bushido checks)
        internal static bool HasGripWeapon(OwnedCharacterData c) => HasAbility(c, GripAbility);

        internal static bool DualWields(OwnedCharacterData c) => DualWielding(c);
        internal static bool HasOffering(OwnedCharacterData c) => HasAbility(c, OfferingAbility);

        // Once a save is loaded: each character holding a grip weapon, whether the game says it
        // grips it, and its attack with BNW's x1.5 beside the game's own (null until loaded).
        internal static string GripCheck()
        {
            if (!Enabled) return "[grip] check: off";
            var owned = Last.Management.UserDataManager.Instance()?.GetOwnedCharactersClone(false);
            if (owned == null || owned.Count == 0) return null;
            var parts = new List<string>();
            foreach (var c in owned)
            {
                var p = c?.Parameter;
                if (p == null || !HasGripWeapon(c)) continue;
                bool grip = Gripping(c);
                int ours = p.ConfirmedAttack();
                Enabled = false;
                int game;
                try { game = p.ConfirmedAttack(); }
                finally { Enabled = true; }
                parts.Add($"{c.Name} grips {grip}: attack {ours} (the game's own {game})");
            }
            return "[grip] check: " + (parts.Count == 0 ? "nobody holds a grip weapon" : string.Join("; ", parts));
        }

        // the game keeps equipment abilities in OwnedAbilityList (EquipmentAbilitys stays [0 0 0]): the kit's check
        static bool HasAbility(OwnedCharacterData c, int id) => PrKit.Ff6.EquipAbilitySlots.Has(c, id);

        static OwnedCharacterData Owner(BattleUnitData u) => u?.TryCast<BattlePlayerData>()?.ownedCharacterData;

        // two weapons in hand, as the game itself decides it for its Genji Glove correction
        static bool DualWielding(OwnedCharacterData c)
        {
            var util = Last.Management.BattleProviderManager.Instance?.GetSerialBattleUtility();
            return c != null && util != null && util.IsSecondlyAttack(c);
        }

        // BNW: dual wield is a weapon property (equip ability 252 lets a second weapon into the off
        // hand). The PR's own check (IsSecondlyAttack(OwnedCharacterData), decompiled 2026-11-20:
        // tools/decomp/dualwield) also wants the Genji Glove (accessory 112) in an accessory slot,
        // which BNW doesn't have, so two weapons in hand struck once (the user's Locke, two Dirks).
        // Two real weapons in slots 1 and 2 (neither the unarmed weapon, type 2) strike twice; the
        // -25% for two weapons follows (Physical_Postfix reads this through DualWielding).
        public static void SecondlyAttack_Postfix(OwnedCharacterData ownedCharacterData, ref bool __result)
        {
            if (!BnwGate.Active) return;
            if (__result || !Enabled || FormulaProbe.Active || ownedCharacterData == null) return;
            try
            {
                var eq = ownedCharacterData.EquipmentData;
                if (eq == null || !eq.ContainsKey(Last.Defaine.EquipSlotType.Slot1) || !eq.ContainsKey(Last.Defaine.EquipSlotType.Slot2)) return;
                var right = eq[Last.Defaine.EquipSlotType.Slot1]?.Weapon;
                var left = eq[Last.Defaine.EquipSlotType.Slot2]?.Weapon;
                if (right == null || left == null || right.TypeId == 2 || left.TypeId == 2) return;
                __result = true;
                Hooks.NoteOnce("dual-wield", () => $"[relics] {ownedCharacterData.Name} holds two weapons: strikes twice (BNW, no Genji Glove)");
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.DualWield", e); }
        }

        // BNW's Offering weapons make the attack an Offering ("disorderly shoot") attack
        // X-Fight keeps the weapon's procs in BNW (c2.asm LoadWeaponProperties drops vanilla's Offering block, $3A89=0).
        // The PR's FightActFunctionToAddAbility.SetAddtiionAbility returns before adding the weapon ability when
        // IsDisorderlyShootAttack(unit): while it runs, that check answers false.
        [ThreadStatic] static bool inXFightProc;
        internal static int XFightProcs;
        public static void XFightProc_Prefix() {
            if (!BnwGate.Active) return; inXFightProc = true; }
        public static void XFightProc_Postfix() {
            if (!BnwGate.Active) return; inXFightProc = false; }

        public static void OfferingUnit_Postfix(BattleUnitData battleUnitData, ref bool __result)
        {
            if (!BnwGate.Active) return;
            if (inXFightProc && Enabled) { if (__result) XFightProcs++; __result = false; return; }   // X-Fight keeps its weapon procs (BNW)
            if (__result || !Enabled || FormulaProbe.Active) return;
            try { if (HasAbility(Owner(battleUnitData), OfferingAbility)) __result = true; }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.Offering", e); }
        }

        public static void OfferingAct_Postfix(BattleActData battleActData, ref bool __result)
        {
            if (!BnwGate.Active) return;
            if (__result || !Enabled || FormulaProbe.Active || battleActData == null) return;
            try { if (HasAbility(Owner(battleActData.AttackUnitData), OfferingAbility)) __result = true; }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.OfferingAct", e); }
        }

        // probe runs: each party member's hands and what the physical corrections give them
        // (with BNW's rules on), so the dual wield / Offering paths are seen to work
        internal static void LogParty(BattlePlugManager battle)
        {
            try
            {
                foreach (var p in battle.GetPlayerUnits())
                {
                    var c = Owner(p);
                    if (c == null) continue;
                    var abilities = c.EquipmentAbilitys;
                    var vals = new List<string>();
                    foreach (var t in new[] { CalcExecuteCorrection.PhysicalType.PilgrimsPassport, CalcExecuteCorrection.PhysicalType.GenchisBasho,
                                              CalcExecuteCorrection.PhysicalType.BasketsOfGiants, CalcExecuteCorrection.PhysicalType.Gauntlet })
                        vals.Add($"{t} {CalcExecuteCorrection.GetAccessoryPhysicalCorrectionValue(t, c)}");
                    var util = Last.Management.BattleProviderManager.Instance?.GetSerialBattleUtility();
                    Plugin.L.LogInfo($"[relics] {c.Name}: dual wielding {DualWielding(c)}, offering {util?.IsDisorderlyShootAttack(p)}, " +
                                     $"abilities 251/252/253 {HasAbility(c, 251)}/{HasAbility(c, 252)}/{HasAbility(c, OfferingAbility)}; " +
                                     string.Join(", ", vals));
                }
            }
            catch (Exception e) { Plugin.L.LogWarning($"[relics] party check: {e}"); }
        }

        // BNW: Offering strikes twice (c2.asm C21624: 4 -> 2), with or without a second weapon
        public static void Continuous_Prefix(BattleActData battleActData, bool isDisorderlyShootAttack)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || battleActData == null || !isDisorderlyShootAttack) return;
            try
            {
                int n = battleActData.continuousCount;
                if (n <= 2) return;
                battleActData.continuousCount = 2;
                Hooks.NoteOnce("offering-hits", () => $"[relics] Offering: {n} strikes -> 2 (BNW)");
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.OfferingHits", e); }
        }

        // Diagnostics for Offering and dual wield ("secondly attack"): how the game counts the
        // extra hits.
        public static void Continuous_Postfix(BattleActData battleActData, bool isSecondlyAttack, bool isDisorderlyShootAttack)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || battleActData == null || !(isSecondlyAttack || isDisorderlyShootAttack)) return;
            try
            {
                string kind = isDisorderlyShootAttack ? "offering" : "dual-wield";
                int count = battleActData.continuousCount, commands = battleActData.continuousCommandCount;
                var fight = battleActData.ContinuousFight;
                Hooks.NoteOnce("continuous-" + kind, () => $"[relics] {kind} attack built: continuousCount {count}, " +
                                                              $"continuousCommandCount {commands}, ContinuousFight {fight}");
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.Continuous", e); }
        }

        // Static tuning values; called every few seconds until set (classes initialise late).
        internal static void SetConstants()
        {
            if (!Enabled || constantsSet) return;
            try
            {
                // the two-handed multiplier lives on the game's equipment-ability data object
                // (2: the attack doubled; the grip hooks above apply BNW's x1.5 instead)
                var equip = Serial.ProviderManager.Instance?.EquipmentAbilityProvider?.serialData
                    ?.TryCast<Serial.FF6.Management.EquipmentAbilityData>();
                if (equip == null) return;  // not created yet: try again later
                PrKit.Ff6.ItemTables.InitClass(typeof(BattlePassiveConstants));
                int twoHand = equip.TwoHandedMagnification;
                constantsSet = true;
                Plugin.L.LogInfo($"[relics] two-handed grip: the game's x{twoHand} -> BNW's x1.5 (grip hooks)" +
                                 "; Black Belt counter: the game's 75% roll -> BNW's (Stamina + 32) / 129 (the kit's Black Belt policy)");
            }
            catch (Exception e) { constantsSet = true; Hooks.WarnOnce("RelicRules.Constants", e); }
        }

        // --- Black Belt counter ------------------------------------------------------------

        // the kit asks in place of the game's 75% roll (GetBlackBeltCounterAct uses a literal 75,
        // not BattlePassiveConstants.BlackBeltCounterPercentage), only for a Black Belt wearer hit
        // by the other side
        static bool? BlackBeltChance(PrKit.Ff6.BlackBeltCheck c)
        {
            if (!BnwGate.Active) return null;
            if (!Enabled || c.Target == null) return null;
            int stamina = c.Target.BattleUnitDataInfo?.Parameter?.ConfirmedVitality() ?? 0;
            bool counters = Rng.NextDouble() < Math.Min(1.0, (stamina + 32) / 129.0);
            Hooks.NoteOnce("counter", () => $"[relics] first Black Belt counter check: Stamina {stamina} -> {(stamina + 32) * 100 / 129}% ({(counters ? "counters" : "no counter")})");
            return counters;
        }

        // --- Dragon Horn -------------------------------------------------------------------

        static readonly Dictionary<IntPtr, (float At, int Bounces)> jumps = new Dictionary<IntPtr, (float, int)>();
        internal static bool? ForceBounce;   // test only (harness bnwhorn): the 25% roll's answer

        // The game keys Dragon Horn on an item id (a constant) that BNW gave to another item; the
        // kit's ItemTables redoes that check on BNW's Dragon Horn items (Dragon Helm) at this reader
        // first (HardItems), and this postfix applies BNW's bounce to its answer.
        // BNW (c2.asm:1145, C2/1805 CLC): a dual-wielder's Jump always strikes with the right hand. The PR picks a
        // random hand when the act has no arm set (JumpEffectActFunction.SetAddtiionAbility: GetRandPlus(1)).
        internal static int JumpRightHand;
        public static void JumpHand_Prefix(JumpEffectActFunction __instance)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || __instance == null) return;
            try
            {
                var act = __instance.BattleActData;
                if (act == null || act.UseArmType != BattleActData.ArmType.Non) return;
                var owned = act.AttackUnitData?.TryCast<BattlePlayerData>()?.ownedCharacterData;
                if (owned == null || !DualWielding(owned)) return;
                act.UseArmType = BattleActData.ArmType.Right;
                JumpRightHand++;
                Hooks.NoteOnce("jump-right", () => $"[relics] dual-wield Jump: right hand only ({owned.Name})");
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.JumpHand", e); }
        }

        // The game asks CanContiniusJumpAttack more than once for one landing (JumpEffectActFunction.InitPrepareState and
        // StartLoadEffect both run CheckContiniusJump, and each extra jump's act asks again), and InitPrepareState queues the
        // extra jump only from its own answer. So the 25% is rolled once per jump and every later question about the same
        // jump gets the same answer (answering "no" to the repeats lost the bounce whenever another check came first).
        internal static int HornChecks, HornQueued;   // harness bnwhorn: checks answered, extra jumps the game queued
        internal static string HornLast = "none";
        public static void Jump_Postfix(BattleUnitData battleUnitData, ref bool __result)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || battleUnitData == null) return;
            try
            {
                if (!__result) return;
                float now = Time.unscaledTime;
                var key = battleUnitData.Pointer;
                // a new jump if this unit's roll is a while old (one jump's checks come within a second or two)
                if (!jumps.TryGetValue(key, out var j) || now - j.At > 4f)
                {
                    j = (now, (ForceBounce ?? Rng.Next(4) == 0) ? 1 : 0);
                    jumps[key] = j;
                    bool rolled = j.Bounces == 1;
                    Hooks.NoteOnce("dragon-horn", () => $"[relics] first Dragon Horn check: {(rolled ? "one extra bounce" : "no extra bounce")} (BNW: 25%, once)");
                }
                __result = j.Bounces == 1;
                HornChecks++;
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.Jump", e); }
        }

        // BNW's Dragon Helm bounces once; the PR rolls how many extra jumps follow (continiusJumpAbilityCount, set just
        // before this call: 1 = one, the end act). Pin it to one.
        public static void JumpQueue_Prefix(JumpEffectActFunction __instance)
        {
            if (!BnwGate.Active) return;
            if (!Enabled) return;
            try
            {
                int was = JumpEffectActFunction.continiusJumpAbilityCount;
                JumpEffectActFunction.continiusJumpAbilityCount = 1;
                HornQueued++;
                hornQueuedFrame = Time.frameCount;
                var act = __instance?.BattleActData;
                HornLast = $"queued after act type {(int)(act?.UseActAbilityType ?? 0)} (the game's count {was} -> 1)";
                Hooks.NoteOnce("horn-queue", () => $"[relics] Dragon Horn extra jump queued: {HornLast}");
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.JumpQueue", e); }
        }

        // the extra jump's own act starting (UseActAbilityType 15/16): how long after the landing that queued it
        static int hornQueuedFrame = -1;
        internal static int HornLanded;
        public static void JumpPrepare_Prefix(JumpEffectActFunction __instance)
        {
            if (!BnwGate.Active) return;
            if (!Enabled) return;
            try
            {
                var act = __instance?.BattleActData;
                if (act == null || !PrKit.Ff6.SnesAtbRules.IsExtraJump((int)act.UseActAbilityType)) return;
                HornLanded++;
                int frames = hornQueuedFrame < 0 ? -1 : Time.frameCount - hornQueuedFrame;
                Hooks.NoteOnce("horn-land", () => $"[relics] Dragon Horn extra jump lands {frames} frames after it was queued (act type {(int)act.UseActAbilityType})");
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.JumpPrepare", e); }
        }

        // --- MP critical hits --------------------------------------------------------------

        public static void MpCrit_Postfix(OwnedCharacterData ownedCharacterData, ref int useMp, bool __result)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || !__result || ownedCharacterData == null) return;
            try
            {
                int level = ownedCharacterData.Parameter?.ConfirmedLevel() ?? 1;
                int cost = Math.Max(1, level / 2);
                if (HasAbility(ownedCharacterData, HalfMpAbility)) cost = Math.Max(1, cost / 2);
                int was = useMp;
                useMp = cost;
                Hooks.NoteOnce("mp-crit", () => $"[relics] first MP critical: cost {was} -> {cost} (level {level})");
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.MpCrit", e); }
        }

        // --- +25% physical / magic -----------------------------------------------------------

        // The game's value is a multiplier (1 = none) or an added fraction (0 = none); learn
        // which from what it returns, and add one relic's worth.
        static float WithOneBoost(float value) => value >= 0.999f ? Math.Max(value, 1f + RelicBoost) : Math.Max(value, RelicBoost);

        static Esper EquippedEsper(OwnedCharacterData c) => c == null ? null : D?.EsperByContent(c.MagicStoneId);

        public static void Physical_Postfix(CalcExecuteCorrection.PhysicalType physicalType, OwnedCharacterData ownedCharacterData, ref float __result)
        {
            if (!BnwGate.Active) return;
            if (FormulaProbe.Active) { __result = 0f; return; }  // probe: no relic boosts
            if (!Enabled || ownedCharacterData == null) return;
            try
            {
                float was = __result;
                // what the game returns per kind (0 Offering, 1 Genji, 2 Atlas Armlet, 3 Gauntlet)
                // and which of BNW's weapon abilities the wearer has: for porting Offering/dual
                // wield/two-hand damage (their relic slots are dead in BNW)
                string has = $"two-hand {HasAbility(ownedCharacterData, 251)}, dual {HasAbility(ownedCharacterData, 252)}, offering {HasAbility(ownedCharacterData, 253)}";
                Hooks.NoteOnce("phys-boost-" + physicalType, () => $"[relics] physical correction {physicalType}: game value {was} for {ownedCharacterData.Name} ({has})");
                // BNW's -25%s: the game multiplies Fight damage by these when they're above 0. Offering:
                // one -25% from an Offering weapon or Daryl's Soul (both give ability 253; HardItems puts
                // Daryl's Soul on the game's Offering list, which gives the PR's x0.5)
                if (physicalType == CalcExecuteCorrection.PhysicalType.PilgrimsPassport
                    && HasAbility(ownedCharacterData, OfferingAbility))
                    __result = 0.75f;
                else if (physicalType == CalcExecuteCorrection.PhysicalType.GenchisBasho && __result <= 0f
                         && DualWielding(ownedCharacterData))
                    __result = 0.75f;
                float now = __result;
                if (now != was)
                    Hooks.NoteOnce("phys-bnw-" + physicalType, () => $"[relics] BNW {physicalType}: {was} -> {now} for {ownedCharacterData.Name}");
                if (physicalType != CalcExecuteCorrection.PhysicalType.BasketsOfGiants) return;
                var esper = EquippedEsper(ownedCharacterData);
                if (esper != null && esper.Equip.PhysicalPct > 0) __result = WithOneBoost(__result);
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.Physical", e); }
        }

        static System.Reflection.PropertyInfo magicListProp;

        static IntPtr MagicListPtr()
        {
            magicListProp ??= typeof(CalcExecuteCorrection).GetProperty("MagicCorrectionAccessoryIds",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var dict = magicListProp?.GetValue(null) as Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>>;
            return dict != null && dict.ContainsKey(0) ? dict[0].Pointer : IntPtr.Zero;
        }

        // BNW (c2.asm:731): one +25% however many magic relics; the esper's +25% when none (c0.asm 296-330)
        public static void MagicCount_Postfix(OwnedCharacterData ownedCharacterData,
            Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int> equipIds, ref int __result)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || ownedCharacterData == null || equipIds == null) return;
            try
            {
                var list = MagicListPtr();
                if (list == IntPtr.Zero || equipIds.Pointer != list) return;
                if (FormulaProbe.Active) { __result = 0; return; }  // probe: no relic boosts
                int was = __result;
                // BNW (c2.asm:1835-1842): the Item command gets no Earring/esper boost (rods used as items)
                var act = BattlePlugManager.Instance()?.BattleActExection?.InStagingBattleActData;
                if (PrKit.BattleItemUse.IsItemCommand(act))
                {
                    __result = 0;
                    Hooks.NoteOnce("magic-count-item", () => $"[relics] magic boost: none for an item's cast (was {was}, {ownedCharacterData.Name})");
                    return;
                }
                if (__result > 1) __result = 1;
                if (__result == 0)
                {
                    var esper = EquippedEsper(ownedCharacterData);
                    if (esper != null && esper.Equip.MagicPct > 0) __result = 1;
                }
                int now = __result;
                Hooks.NoteOnce("magic-count-" + Math.Min(was, 2) + now, () => $"[relics] magic boost relics {was} -> {now} ({ownedCharacterData.Name})");
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.MagicCount", e); }
        }

        // the old hook (GetAccessoryMagicCorrectionValue): inlined by the game, never runs; kept for reference
        public static void Magic_Postfix(OwnedCharacterData ownedCharacterData, ref int equipNum, ref float __result)
        {
            if (!BnwGate.Active) return;
            if (FormulaProbe.Active) { __result = 0f; return; }  // probe: no relic boosts
            if (!Enabled || ownedCharacterData == null) return;
            try
            {
                float was = __result;
                int n = equipNum;
                Hooks.NoteOnce("magic-boost-" + Math.Min(n, 2), () => $"[relics] magic boost value seen: {was} with {n} relic(s) ({ownedCharacterData.Name})");
                if (equipNum > 1)
                {
                    // BNW: two +25% magic relics still give +25%
                    __result = __result >= 0.999f ? 1f + (__result - 1f) / equipNum : __result / equipNum;
                    equipNum = 1;
                }
                var esper = EquippedEsper(ownedCharacterData);
                if (esper != null && esper.Equip.MagicPct > 0 && equipNum == 0)
                {
                    __result = WithOneBoost(__result);
                    equipNum = 1;
                }
            }
            catch (Exception e) { Hooks.WarnOnce("RelicRules.Magic", e); }
        }
    }
}
