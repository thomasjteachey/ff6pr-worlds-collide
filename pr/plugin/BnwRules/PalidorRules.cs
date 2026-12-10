using System;
using System.Collections.Generic;
using BraveNewWorld.Rules;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Last.Battle;
using Last.Defaine;
using FunctionProvider = Serial.FF6.Calc.FunctionProvider;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    static class PalidorRules
    {
        const int Summon = 103;
        static readonly HashSet<IntPtr> landing = new HashSet<IntPtr>();
        static readonly Dictionary<IntPtr, BattleUnitData> airborne = new Dictionary<IntPtr, BattleUnitData>();
        static readonly ConditionType[] CannotRide =
        {
            ConditionType.UnableFight, ConditionType.Mineralization,
            ConditionType.Sleep, ConditionType.Stop, ConditionType.Hide, ConditionType.Freeze, ConditionType.Jump,
        };

        internal static void Apply(Harmony h)
        {
            Hooks.Patch(h, typeof(FunctionProvider), "CreateActFunction", typeof(PalidorRules), prefix: nameof(ActPrefix));
            Hooks.Patch(h, typeof(BattleProgressATB), "SetActData", typeof(PalidorRules), prefix: nameof(QueuePrefix));
            Hooks.Patch(h, typeof(BattleProgressATB), "UpdateGaugeIncrease", typeof(PalidorRules), postfix: nameof(FillAirborne));
            Hooks.Patch(h, typeof(BattleProgressATB), "ActExectionEndDelegate", typeof(PalidorRules),
                prefix: nameof(EndPrefix), postfix: nameof(EndPostfix));
            Hooks.Patch(h, typeof(BattleProgressATB), "Clear", typeof(PalidorRules), postfix: nameof(Clear));
        }

        internal static int AbilityId(BattleActData act)
        {
            var abilities = act?.abilityList;
            return abilities != null && abilities.Count > 0 ? abilities[0]?.Id ?? 0 : 0;
        }

        public static void ActPrefix(BattleActData battleActData)
        {
            if (!BnwGate.Active) return;
            try
            {
                int ability = AbilityId(battleActData);
                var user = battleActData?.AttackUnitData;
                if (user != null && !battleActData.isCounter)
                {
                    if (ability == BnwAtb.PalidorLandingAbility)
                    {
                        airborne.Remove(user.Pointer);
                        landing.Add(user.Pointer);
                    }
                    else landing.Remove(user.Pointer);
                }
                if (ability != Summon || battleActData.TargetUnitDatas == null) return;
                var riders = new List<BattleUnitData>();
                foreach (var unit in battleActData.TargetUnitDatas)
                {
                    var conditions = unit?.BattleUnitDataInfo?.GetConfirmedConditionType();
                    if (conditions == null || Array.Exists(CannotRide, conditions.Contains)) continue;
                    riders.Add(unit);
                }
                // C2/41F6 filters the summon targets. The PR's Jump keeps the riders off the
                // field and untargetable until the native landing removes it.
                if (riders.Count != battleActData.TargetUnitDatas.Length)
                    battleActData.ChangeTargetUnits(new Il2CppReferenceArray<BattleUnitData>(riders.ToArray()));
            }
            catch (Exception e) { Hooks.WarnOnce("Palidor.targets", e); }
        }

        public static void QueuePrefix(BattleProgressATB __instance, BattleActData battleActData)
        {
            if (!BnwGate.Active) return;
            try
            {
                if (AbilityId(battleActData) != BnwAtb.PalidorLandingAbility) return;
                var unit = battleActData.AttackUnitData;
                // ClearWaitQ discards any previous chant so the riders all start the same timer.
                if (unit == null) return;
                __instance.RemoveChantData(unit);
                airborne[unit.Pointer] = unit;
            }
            catch (Exception e) { Hooks.WarnOnce("Palidor.queue", e); }
        }

        public static void FillAirborne(BattleProgressATB __instance)
        {
            if (!BnwGate.Active) return;
            if (airborne.Count == 0) return;
            try
            {
                var progress = __instance.TryCast<BattleProgressATBFF6>();
                if (progress == null) return;
                foreach (var unit in airborne.Values)
                {
                    // When a rider's previous turn blocked native gauge updates, advance only
                    // their underlying gauge. Its action remains the pending Palidor landing.
                    if (!progress.notUpdateATBGaugeUnit.Contains(unit) ||
                        !BattleUtility.CheckHaveConditions(unit, ConditionType.Jump) ||
                        !progress.gaugeStatusDictionary.TryGetValue(unit, out float value) || value >= 100f) continue;
                    progress.gaugeStatusDictionary[unit] = Math.Min(100f, value + progress.ATBCalc(unit));
                }
            }
            catch (Exception e) { Hooks.WarnOnce("Palidor.fill", e); }
        }

        public static void EndPrefix(BattleProgressATB __instance, BattleUnitData battleUnitData, bool isCounter, out float __state)
        {
            if (!BnwGate.Active) { __state = default; return; }
            __state = -1;
            try
            {
                if (isCounter || battleUnitData == null) return;
                // The native executor clears its staged act before it invokes the ATB callback.
                if (landing.Remove(battleUnitData.Pointer))
                    __state = __instance.GetAtbGaugeByUnitData(battleUnitData);
            }
            catch (Exception e) { Hooks.WarnOnce("Palidor.gauge", e); }
        }

        public static void Clear()
        {
            if (!BnwGate.Active) return;
            landing.Clear();
            airborne.Clear();
        }

        public static void EndPostfix(BattleProgressATB __instance, BattleUnitData battleUnitData, float __state)
        {
            if (!BnwGate.Active) return;
            try
            {
                var gauges = __instance.gaugeStatusDictionary;
                if (__state >= 0 && gauges != null && gauges.ContainsKey(battleUnitData))
                    gauges[battleUnitData] = Math.Min(__state, 100f);
            }
            catch (Exception e) { Hooks.WarnOnce("Palidor.restore", e); }
        }
    }
}
