using System;
using HarmonyLib;
using Last.Battle;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    static class SosRelics
    {
        internal static void Apply(Harmony h) => Hooks.Patch(h, typeof(UnableFightConditionFunction), "Start",
            typeof(SosRelics), postfix: nameof(ResetAfterKo));

        public static void ResetAfterKo(UnableFightConditionFunction __instance)
        {
            if (!BnwGate.Active) return;
            try
            {
                var unit = __instance.BattleUnitData;
                if (unit?.TryCast<BattlePlayerData>() == null) return;
                var functions = unit.BattleUnitDataInfo?.BattleConditionFunction;
                if (functions == null) return;
                // C2/FAA4 rearms the equipment when its wearer is KO'd. The native condition
                // functions still perform the critical-HP check and queue Safe or Shell.
                foreach (var function in functions)
                {
                    var safe = function?.TryCast<ProteusDyingConditionFunction>();
                    if (safe != null) safe.useAbility = false;
                    var shell = function?.TryCast<ShellDyingConditionFunction>();
                    if (shell != null) shell.useAbility = false;
                }
            }
            catch (Exception e) { Hooks.WarnOnce("SOS.reset", e); }
        }
    }
}
