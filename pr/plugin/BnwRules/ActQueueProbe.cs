using System;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Last.Battle;
using Last.Data.Master;
using PrKit;

namespace BraveNewWorld.PR
{
    static class ActQueueProbe
    {
        static bool watching;
        static IntPtr pendingAct;
        static BattleActExection Executor => BattlePlugManager.Instance()?.BattleActExection;

        internal static void Register(Harmony harmony)
        {
            BattleActQueue.ObserveSubmission(harmony, Submitted);
            BattleActCreation.Observe(harmony, Staged);
            Harness.Register("actqueue", Run,
                "actqueue plain | critical | watch: submit a control or watch the next native weapon follow-up");
        }

        static int AbilityId(BattleActData act) =>
            act?.abilityList != null && act.abilityList.Count > 0 ? act.abilityList[0]?.Id ?? 0 : 0;

        static string Run(string[] args)
        {
            var battle = BattlePlugManager.Instance();
            if (battle == null || !battle.IsBattle() || Executor == null) return "error: no active battle";
            if (args.Length == 1 && args[0] == "watch")
            {
                watching = true;
                return "act queue: watching";
            }
            if (args.Length != 1 || (args[0] != "plain" && args[0] != "critical")) return "error: actqueue plain | critical | watch";

            bool weapon = args[0] == "critical";
            var user = battle.GetPlayerUnits()[0];
            var targets = new Il2CppReferenceArray<BattleUnitData>(1);
            targets[0] = battle.GetEnemyUnits()[0];
            var master = MasterManager.Instance;
            var fight = master.GetData<Command>(1);
            var act = MakeAct(user, targets, fight, master.GetData<Ability>(1));
            var followUp = MakeAct(user, targets, null, master.GetData<Ability>(267));
            // The same critical ability that the item rule would edit for a weapon proc.
            followUp.IsCriticalMagic = true;
            followUp.IsAddAbilityByWeapon = weapon;
            watching = true;
            Executor.SetBattleActData(act, followUp, weapon);
            bool queued = Executor.BattleActDataStackInterrupt.Contains(followUp);
            return $"act queue: control queued={queued}";
        }

        static BattleActData MakeAct(BattleUnitData user, Il2CppReferenceArray<BattleUnitData> targets, Command command, Ability ability)
        {
            var list = new Il2CppSystem.Collections.Generic.List<Ability>();
            list.Add(ability);
            return new BattleActData(user, targets, command, list, BattleActData.ActType.Interrupt,
                BattleActData.TargetType.SingleEnemy, BattleActData.ArmType.Right, BattleActData.ActAbilityType.Non, 1, false);
        }

        static void Submitted(BattleActData act, BattleActData followUp, bool weapon)
        {
            if (!BnwGate.Active) return;
            if (!watching || followUp == null) return;
            watching = false;
            pendingAct = followUp.Pointer;
            var staging = Executor?.InStagingBattleActData?.Pointer;
            Plugin.L.LogInfo($"[act queue] submit: base={AbilityId(act)} follow-up={AbilityId(followUp)} weapon={weapon} " +
                $"weapon-act={followUp.IsAddAbilityByWeapon} critical={followUp.IsCriticalMagic} targets={followUp.TargetUnitDatas?.Length} " +
                $"same-user={act?.AttackUnitData?.Pointer == followUp.AttackUnitData?.Pointer} " +
                $"base-staged={staging == act?.Pointer} follow-up-staged={staging == followUp.Pointer}");
        }

        static void Staged(BattleActData act)
        {
            if (!BnwGate.Active) return;
            if (pendingAct == IntPtr.Zero || act?.Pointer != pendingAct) return;
            pendingAct = IntPtr.Zero;
            Plugin.L.LogInfo($"[act queue] create: follow-up={AbilityId(act)} targets={act.TargetUnitDatas?.Length} " +
                $"staged={Executor?.InStagingBattleActData?.Pointer == act.Pointer}");
        }
    }
}
