using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Battle;
using Last.Data.Master;
using Last.Defaine;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW's Runic (c2.asm C2/357E "Set Runicked attacks to Ignore Clear", readme 1346-1352 Vanish/Clear fixes,
    // Seibaby): a spell Celes (or Gogo) absorbs with Runic doesn't take Vanish off her. The PR removes Vanish on every
    // magic hit (VanishConditionFunction.CountUpMagicCheckAbility returns true for anything but a few ability types and
    // Sky, decompiled tools/decomp/bnw_itemx), Runic'd spells included (bnw-runic, 2026-11-29: Celes {Vanish
    // MagicSealSword} absorbed Fira for 16 MP and lost Vanish). Here: when the unit holds Runic and the spell is one
    // Runic takes (content flag 3, port_flags), Vanish stays. A spell that lands on her after Runic is used up still
    // removes it, as on the SNES.
    // Checked to match BNW already (bnw-runic): the MP gained is the spell's MP cost split between the Runic users
    // (Fira 16; two users 8 each), a muddled Celes picks Runic only with a Runic weapon. Config: [Battle] DamageRules.
    // BNW's Runic Stance (Bropedio; c1.asm RunicPrep/RunicAbsorb + c4.asm StanceCheck, readme 1495-1496): a character
    // holding Runic keeps the ready pose, as one holding Defend does, until the absorb or the condition's end. The PR
    // plays Runic's raise-sword pose, then stood her idle. Its Defend holds the pose by DefendConditionFunction.Start /
    // Remove calling BattleUnitData.SetIdleAnimState(Ready / Idle) (decompiled tools/decomp/runic_stance); Runic's
    // MagicSealSwordConditionFunction.Start / Remove now do the same for party members (Celes, Gogo). Unlike Defend,
    // the PR's Runic outlasts her own next act (it ends only on an absorb), and the act's end asks for Idle again: an
    // Idle request for a party member still holding Runic becomes Ready (AnimStateController.SetIdleAnimState prefix).
    static class RunicRules
    {
        internal static bool Enabled = true;
        const int RunicFlag = 3;   // content flag "Runic absorbs it" (port_flags FLAG_BITS)
        internal static string LastNote = "";

        public static void Apply(Harmony h)
        {
            if (!Enabled) return;
            Hooks.Patch(h, typeof(VanishConditionFunction), "CountUpMagicCheckAbility", typeof(RunicRules), postfix: nameof(Vanish_Postfix));
            Hooks.Patch(h, typeof(MagicSealSwordConditionFunction), "Start", typeof(RunicRules), postfix: nameof(Stance_Start));
            Hooks.Patch(h, typeof(MagicSealSwordConditionFunction), "Remove", typeof(RunicRules), postfix: nameof(Stance_Remove));
            Hooks.Patch(h, typeof(AnimStateController), "SetIdleAnimState", typeof(RunicRules), prefix: nameof(Idle_Prefix));
            PrKit.Harness.Register("runic", _ => (LastNote == "" ? "runic: no Runic absorb on a Vanished unit yet" : "runic: " + LastNote)
                + " | stance: " + (StanceNote == "" ? "none yet" : StanceNote) + " | pose: " + Pose(),
                "runic: the last Vanish kept through a Runic absorb (BNW's Ignore Clear) and the last Runic stance change");
        }

        internal static bool Absorbable(Ability ability)
        {
            if (ability == null) return false;
            var flags = global::Last.Systems.GroupMasterUtility.GetContentFlagList(ability.ContentFlagGroupId);
            return flags != null && flags.Contains(RunicFlag);
        }

        static bool HoldsRunic(BattleUnitData u) => Holds(u, ConditionType.MagicSealSword);

        static bool Holds(BattleUnitData u, ConditionType type)
        {
            var list = u?.BattleUnitDataInfo?.GetConfirmedConditionType();
            if (list == null) return false;
            foreach (var c in list) if (c == type) return true;
            return false;
        }

        internal static string StanceNote = "";
        static BattleUnitData stanceUnit;   // the last Runic user, for the harness's pose readout
        static readonly Dictionary<IntPtr, BattleUnitData> holders = new();   // Runic users by their AnimStateController
        static bool releasing;   // inside Stance_Remove: its Idle request goes through

        static string Pose()
        {
            try
            {
                var anim = stanceUnit?.GetAnimStateController()?.GetAnimator();
                return anim == null ? "no Runic user" : $"{PrKit.Harness.Who(stanceUnit)} {anim.GetState()} runic={HoldsRunic(stanceUnit)}";
            }
            catch (Exception e) { return "pose unreadable: " + e.GetType().Name; }
        }

        // Runic on: the ready pose, as Defend's Start. Party members only (the PR's Runic sprite work is theirs only).
        public static void Stance_Start(MagicSealSwordConditionFunction __instance)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || __instance == null) return;
            try
            {
                var unit = __instance.BattleUnitData;
                if (unit?.TryCast<BattlePlayerData>() == null) return;
                stanceUnit = unit;
                var ctl = unit.GetAnimStateController();
                if (ctl != null) holders[ctl.Pointer] = unit;
                unit.SetIdleAnimState(AnimStateController.IdleAnimState.Ready);
                StanceNote = $"{PrKit.Harness.Who(unit)} holds the ready pose (Runic on)";
                Hooks.NoteOnce("bnw-runic-stance", () => "[runic] " + StanceNote);
            }
            catch (Exception e) { Hooks.WarnOnce("RunicRules.Stance_Start", e); }
        }

        // Runic off (absorbed, or her next turn): back to idle unless she still defends or is down.
        public static void Stance_Remove(MagicSealSwordConditionFunction __instance)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || __instance == null) return;
            try
            {
                var unit = __instance.BattleUnitData;
                if (unit?.TryCast<BattlePlayerData>() == null) return;
                var ctl = unit.GetAnimStateController();
                if (ctl != null) holders.Remove(ctl.Pointer);
                if (Holds(unit, ConditionType.Defend) || Holds(unit, ConditionType.UnableFight)) return;
                releasing = true;
                try { unit.SetIdleAnimState(AnimStateController.IdleAnimState.Idle); }
                finally { releasing = false; }
                StanceNote = $"{PrKit.Harness.Who(unit)} back to idle (Runic off)";
            }
            catch (Exception e) { Hooks.WarnOnce("RunicRules.Stance_Remove", e); }
        }

        // A Runic user from an earlier battle (its controller's address reused) doesn't count.
        static bool InBattle(BattleUnitData unit)
        {
            var units = BattlePlugManager.Instance()?.GetUnits();
            if (units == null) return false;
            foreach (var u in units) if (u != null && u.Pointer == unit.Pointer) return true;
            return false;
        }

        // Any later Idle request (her own act's end, a hit's recovery) while she still holds Runic: stay Ready.
        public static void Idle_Prefix(AnimStateController __instance, ref AnimStateController.IdleAnimState idleAnimState)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || releasing || holders.Count == 0 || idleAnimState != AnimStateController.IdleAnimState.Idle
                || __instance == null) return;
            try
            {
                if (!holders.TryGetValue(__instance.Pointer, out var unit)) return;
                if (!InBattle(unit) || !HoldsRunic(unit) || Holds(unit, ConditionType.UnableFight))
                { holders.Remove(__instance.Pointer); return; }
                idleAnimState = AnimStateController.IdleAnimState.Ready;
                Hooks.NoteOnce("bnw-runic-stance-kept", () => $"[runic] {PrKit.Harness.Who(unit)} stays ready (Runic still on)");
            }
            catch (Exception e) { holders.Clear(); Hooks.WarnOnce("RunicRules.Idle_Prefix", e); }
        }

        public static void Vanish_Postfix(VanishConditionFunction __instance, Ability ability, Item item, ref bool __result)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || !__result || __instance == null || item != null) return;
            try
            {
                var unit = __instance.BattleUnitData;
                if (!HoldsRunic(unit) || !Absorbable(ability)) return;
                __result = false;
                LastNote = $"{PrKit.Harness.Who(unit)} keeps Vanish through Runic (ability {ability.Id})";
                Hooks.NoteOnce("bnw-runic-clear", () => "[runic] " + LastNote);
            }
            catch (Exception e) { Hooks.WarnOnce("RunicRules.Vanish", e); }
        }
    }
}
