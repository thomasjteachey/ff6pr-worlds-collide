using System;
using HarmonyLib;
using Last.Battle;
using Last.Defaine;
using Last.Systems;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    static class EquipmentStatus
    {
        internal static void Apply(Harmony h)
        {
            Hooks.Patch(h, typeof(EquipUtility), "RecoveryConditionsFromEquipment", typeof(EquipmentStatus),
                prefix: nameof(RecoverOnEquip));
            Hooks.Patch(h, typeof(BattleConditionController), "Init", typeof(EquipmentStatus),
                prefix: nameof(CureAtBattleStart));
        }

        // C3/91CB skips the field menu's equip cure. The wearer keeps the status until battle.
        public static bool RecoverOnEquip()
        {
            if (!BnwGate.Active) return true;
            return BattlePlugManager.Instance()?.IsBattle() == true;
        }

        public static void CureAtBattleStart()
        {
            if (!BnwGate.Active) return;
            try
            {
                var players = BattlePlugManager.Instance()?.GetPlayerUnits();
                if (players == null) return;
                foreach (var unit in players)
                {
                    var parameter = unit?.BattleUnitDataInfo?.Parameter;
                    var conditions = parameter?.CurrentConditionList;
                    if (conditions == null || conditions.Count == 0) continue;
                    var resistance = parameter.ConfirmedResistanceCondtionList();
                    if (resistance == null || resistance.Count == 0) continue;
                    for (int i = conditions.Count - 1; i >= 0; i--)
                    {
                        var condition = conditions[i];
                        // KO is never cured by equipment that prevents instant death.
                        if (condition == null || condition.ConditionType == (int)ConditionType.UnableFight) continue;
                        if (resistance.TryGetValue(condition.Id, out int value) && value == (int)ResistanceConditionType.Resist)
                            conditions.RemoveAt(i);
                    }
                }
            }
            catch (Exception e) { Hooks.WarnOnce("EquipmentStatus.entry", e); }
        }
    }
}
