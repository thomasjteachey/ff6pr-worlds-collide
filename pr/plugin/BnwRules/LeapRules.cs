using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Battle;
using Last.Data;
using Last.Defaine;
using Last.Systems;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // C2/3B71 teaches the formation as soon as Leap succeeds. Dive supplies the PR's Leap effect
    // and removes the jumper from targeting, but the party completes the fight normally.
    static class LeapRules
    {
        static readonly Dictionary<IntPtr, BattlePlayerData> jumping = new Dictionary<IntPtr, BattlePlayerData>();
        internal static bool Active => jumping.Count > 0;

        internal static void Apply(Harmony h)
        {
            Hooks.Patch(h, typeof(DiveConditionFunction), "Start", typeof(LeapRules), postfix: nameof(Learn));
            Hooks.Patch(h, typeof(DiveConditionFunction), "ActEndUpdate", typeof(LeapRules), prefix: nameof(KeepFighting));
            Hooks.Patch(h, typeof(BattleController), "ResultStateMove", typeof(LeapRules), prefix: nameof(ReturnToParty));
            Hooks.Patch(h, typeof(BattleProgressATB), "IsActSelectCheck", typeof(LeapRules), postfix: nameof(ActSelect));
            Hooks.Patch(h, typeof(ConditionUtility), "IsGameOverByUnits", typeof(LeapRules), postfix: nameof(GameOverWithoutJumpers));
        }

        // C2/480C: a leapt Gau has left the battle ($2F4C), so he doesn't keep the party alive. When everyone
        // still fighting is down, the battle is lost (the user, Deck 2026-12-14: Edgar and Mog KO'd after Gau's
        // Leap, no game over, nobody left to act). The game's own rule asked again about everyone but the jumpers.
        static bool asking;
        public static void GameOverWithoutJumpers(Il2CppReferenceArray<CharacterParameterBase> parameters, ref bool __result)
        {
            if (!BnwGate.Active) return;
            if (__result || !Active || asking || parameters == null) return;
            try
            {
                var away = new HashSet<IntPtr>();
                foreach (var p in jumping.Values)
                {
                    var a = p.BattleUnitDataInfo?.Parameter;
                    var b = p.ownedCharacterData?.Parameter;
                    if (a != null) away.Add(a.Pointer);
                    if (b != null) away.Add(b.Pointer);
                }
                var rest = new List<CharacterParameterBase>();
                int skipped = 0;
                foreach (var p in parameters)
                {
                    if (p == null) continue;
                    if (away.Contains(p.Pointer)) skipped++;
                    else rest.Add(p);
                }
                if (skipped == 0 || rest.Count == 0) return;
                var others = new Il2CppReferenceArray<CharacterParameterBase>(rest.Count);
                for (int i = 0; i < rest.Count; i++) others[i] = rest[i];
                asking = true;
                bool lost = ConditionUtility.IsGameOverByUnits(others);
                if (!lost) return;
                __result = true;
                Plugin.L.LogInfo($"[leap] everyone still fighting is down ({rest.Count} left, {skipped} leapt): the battle is lost");
            }
            catch (Exception e) { Hooks.WarnOnce("Leap.gameover", e); }
            finally { asking = false; }
        }

        public static void Learn(DiveConditionFunction __instance)
        {
            if (!BnwGate.Active) return;
            try
            {
                var player = __instance.BattleUnitData?.TryCast<BattlePlayerData>();
                if (player == null || !jumping.TryAdd(player.Pointer, player)) return;
                var battle = BattlePlugManager.Instance();
                int learned = SpecialCommands.TeachFightRages(battle, player.ownedCharacterData);
                battle?.BattleProgress?.TryCast<BattleProgressATB>()?.SetNotUpdateATBGaugeUnit(player);
                Plugin.L.LogInfo($"[leap] learned {learned} rage(s); the party keeps fighting");
            }
            catch (Exception e) { Hooks.WarnOnce("Leap.learn", e); }
        }

        public static bool KeepFighting(DiveConditionFunction __instance)
        {
            if (!BnwGate.Active) return true;
            return __instance.BattleUnitData == null || !jumping.ContainsKey(__instance.BattleUnitData.Pointer);
        }

        public static void ActSelect(BattleUnitData battleUnitData, ref bool __result)
        {
            if (!BnwGate.Active) return;
            if (__result && Active && battleUnitData != null && jumping.ContainsKey(battleUnitData.Pointer))
                __result = false;
        }

        public static void ReturnToParty()
        {
            if (!BnwGate.Active) return;
            if (!Active) return;
            var result = BattlePlugManager.Instance()?.BattleEndJugment?.GetEndJugment();
            if (result == null || result == BattleEndJugment.ResultType.None) return;
            try
            {
                var progress = BattlePlugManager.Instance()?.BattleProgress?.TryCast<BattleProgressATB>();
                foreach (var player in jumping.Values)
                {
                    progress?.RemoveNotUpdateATBGaugeUnit(player);
                    RemoveDive(player.BattleUnitDataInfo?.Parameter);
                    RemoveDive(player.ownedCharacterData?.Parameter);
                }
            }
            catch (Exception e) { Hooks.WarnOnce("Leap.return", e); }
            finally { jumping.Clear(); }
        }

        static void RemoveDive(CharacterParameterBase parameter)
        {
            var conditions = parameter?.CurrentConditionList;
            if (conditions == null) return;
            for (int i = conditions.Count - 1; i >= 0; i--)
                if (conditions[i]?.ConditionType == (int)ConditionType.Dive) conditions.RemoveAt(i);
        }

        internal static void Reset() => jumping.Clear();
    }
}
