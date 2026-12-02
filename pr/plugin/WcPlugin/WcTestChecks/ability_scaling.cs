// The ability_scaling check's plan: moved verbatim out of WcTest.cs's CheckPlans (roadmap item 5).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using PrKit;
using Last.Battle;
using Last.Data.Master;
using Last.Data.User;
using Last.Interpreter;
using Last.Management;
using Last.Map;
using UnityEngine;
using Object = UnityEngine.Object;
using PrKit.Ff6;   // SnesAi: the kit's FF6 AI interpreter
using PrKit.Seeds;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> Plan_ability_scaling(string name)
        {
                // WC's ability scaling (-ase) as monsters act (WcAbilityScaling; the user's seed
                // gaadl68ix7j4, 2026-11-11: its Sandhorse always cast Wind Slash). (1) the tier
                // formula against WC's assembly (expected digits from a model of
                // enemy_script_custom_commands.py: rolls 0, 0x19, 0x59, 0xb2, 0xf2); (2) in a battle
                // with a Sandhorse (its script casts WIND1 = ability 7613): the act the game builds
                // for it, many times, holds WC's spell mix for its level, aimed at the party;
                // (3) its own AI turns swap the spell too.
                int swapsBefore = 0, natural = 0, party = 0;
                BattleUnitData horse = null;
                return new List<(float, Func<bool>)>
                {
                    (0, () =>
                    {
                        const string want = "00012 00123 01234 00012 00123 01234 00123 01234 12345 00123 01234 12345 01234 12345 23456 12345 23456 34567 34567 45678 56789 56789 6789a 789ab 6789a 789ab 89abb 6789a 789ab 89abb 6789a 789ab 89abb 6789a 789ab 89abb 00012 00123 01234 00012 00123 01234 00012 00123 01234 00123 01234 12345 00123 01234 12345 01234 12345 23456 23456 34567 45678 56789 6789a 789ab 56789 6789a 789ab 56789 6789a 789ab 6789a 789ab 89abb 6789a 789ab 89abb";
                        var got = new List<string>();
                        foreach (var f in new[] { 2.0, 2.5 })
                            foreach (var lv in new[] { 1, 4, 5, 9, 10, 16, 27, 39, 40, 43, 44, 99 })
                                for (int off = 0; off < 3; off++)
                                    got.Add(string.Concat(new[] { 0, 0x19, 0x59, 0xb2, 0xf2 }.Select(r => WcAbilityScaling.Tier(lv, off, f, r).ToString("x"))));
                        Check(string.Join(" ", got) == want, $"ability scaling: WC's tier formula ({string.Join(" ", got)})");
                        var s = WcSeeds.Active?.Scaling;
                        Check(s != null && s.Base == 7600 && s.Count == 36 && s.Tiers.Length == 12,
                              $"ability scaling: the seed's tiers ({(s == null ? "none" : $"base {s.Base}, {s.Tiers.Length} categories, factor {s.Factor}")})");
                        foreach (var kv in MasterManager.Instance.GetList<MonsterParty>())
                        {
                            var p = kv.Value;
                            if (p == null) continue;
                            if (new[] { p.Monster1, p.Monster2, p.Monster3, p.Monster4, p.Monster5, p.Monster6 }.Contains(96)) { party = p.Id; break; }
                        }
                        Check(party > 0, $"ability scaling: a party with a Sandhorse ({party})");
                        if (party <= 0 || s == null) return false;
                        WcBattles.Queue(party);
                        Plugin.L.LogInfo($"[wc test] ability_scaling: party {party} queued");
                        return true;
                    }),
                    (8, () =>
                    {
                        var battle = BattlePlugManager.Instance();
                        Check(battle != null && battle.IsBattle(), "ability scaling: in battle");
                        horse = battle?.GetEnemyUnits()?.ToArray().FirstOrDefault(u => u?.GetMonster()?.Id == 96);
                        var act = horse?.BattleUnitDataInfo?.ActSelectController?.GetAct()?.TryCast<ActSelectEnemy>();
                        var create = AccessTools.DeclaredMethod(typeof(ActSelectEnemy), "CreateActData",
                            new[] { typeof(int), typeof(Il2CppReferenceArray<BattleUnitData>), typeof(BattleActData.ActType) });
                        if (act == null || create == null) { Check(false, $"ability scaling: the Sandhorse's act ({horse != null}, {act != null}, {create != null})"); return false; }
                        var s = WcSeeds.Active.Scaling;
                        CheckEnemyActInputs(battle, act, create, s);
                        int level = horse.BattleUnitDataInfo.Parameter.ConfirmedLevel();
                        // WC's odds for each spell: tier = base + 1 (WIND1) + (x - 2), weights 25/64/89/64/14 of 256
                        double per = s.Factor + 3;
                        int baseTier = level >= (int)(per * 8) ? 8 : level * 2 / (int)(per * 2);
                        var odds = new Dictionary<int, double>();
                        int[] weights = { 25, 64, 89, 64, 14 };
                        for (int x = 0; x < 5; x++)
                        {
                            var pool = s.Tiers[4][Math.Clamp(baseTier + 1 + x - 2, 0, 11)];
                            foreach (var a in pool) odds[a] = odds.GetValueOrDefault(a) + weights[x] / 256.0 / pool.Length;
                        }
                        swapsBefore = WcAbilityScaling.Swaps;
                        var seen = new Dictionary<int, int>();
                        int n = 400, aimed = 0;
                        for (int i = 0; i < n; i++)
                        {
                            var made = create.Invoke(act, new object[] { s.Base + 13, null, BattleActData.ActType.Normal }) as BattleActData;
                            int id = made?.abilityList != null && made.abilityList.Count > 0 ? made.abilityList[0]?.Id ?? 0 : 0;
                            seen[id] = seen.GetValueOrDefault(id) + 1;
                            var t = made?.TargetUnitDatas;
                            if (t != null && t.Length > 0 && t.All(u => u?.TryCast<BattlePlayerData>() != null)) aimed++;
                        }
                        string mix = string.Join(", ", seen.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}: {kv.Value / (double)n:0.00} (WC {odds.GetValueOrDefault(kv.Key):0.00})"));
                        Plugin.L.LogInfo($"[wc test] ability_scaling: Sandhorse Lv {level}, base tier {baseTier}: {mix}");
                        Check(WcAbilityScaling.Swaps - swapsBefore == n, $"ability scaling: every act swapped ({WcAbilityScaling.Swaps - swapsBefore} of {n})");
                        Check(seen.Keys.All(odds.ContainsKey), $"ability scaling: only spells of WC's tiers for Lv {level} ({mix})");
                        Check(odds.All(kv => Math.Abs(seen.GetValueOrDefault(kv.Key) / (double)n - kv.Value) < 0.08), $"ability scaling: WC's odds ({mix})");
                        Check(aimed == n, $"ability scaling: every act aimed at the party ({aimed} of {n})");
                        swapsBefore = WcAbilityScaling.Swaps;
                        return true;
                    }),
                    (25, () =>
                    {
                        natural = WcAbilityScaling.Swaps - swapsBefore;
                        Check(natural > 0, $"ability scaling: the Sandhorse's own turns swapped its spell ({natural}; last: {WcAbilityScaling.LastSwap})");
                        return false;
                    }),
                };
            }
        static void CheckEnemyActInputs(BattlePlugManager battle, ActSelectEnemy selector,
            System.Reflection.MethodInfo create, WcSeeds.AbilityScaling scaling)
        {
            var plan = AccessTools.DeclaredMethod(typeof(SnesAiHost), "Plan",
                new[] { typeof(BattleUnitData), typeof(List<(int, Il2CppReferenceArray<BattleUnitData>)>) });
            var isDead = AccessTools.DeclaredMethod(typeof(SnesAiHost), "IsDead", new[] { typeof(BattleUnitData) });
            var player = battle.GetPlayerUnits().First(p => p != null && !(bool)isDead.Invoke(null, new object[] { p }));
            var target = new Il2CppReferenceArray<BattleUnitData>(new BattleUnitData[] { player });
            var actor = selector.BattleUnitData;
            var master = MasterManager.Instance;
            int placeholder = scaling.Base + 13;
            int offensive = scaling.Tiers[4].SelectMany(tier => tier).First();
            int self = 0;
            foreach (var entry in master.GetList<Ability>())
            {
                var ability = entry.Value;
                if (ability == null ||
                    !global::Last.Systems.BattleTargetSelectUtility.IsSelf((global::Last.Defaine.Master.AbilityRangeType)ability.RengeId))
                    continue;
                self = ability.Id;
                break;
            }
            if (self == 0)
            {
                Check(false, "enemy act inputs: found a self-targeted ability for the counter probe");
                return;
            }
            var oldTiers = scaling.Tiers;
            int oldBase = scaling.Base, oldCount = scaling.Count;
            var oldAttacker = selector.attackUnitData;
            var watch = new EnemyActInputProbe();
            var harmony = new Harmony("worldscollide.test.enemy-act-inputs");

            static int[][] OneSpell(int spell) => Enumerable.Range(0, 12).Select(_ => new[] { spell }).ToArray();
            static bool IsOnly(BattleActData made, BattleUnitData unit) =>
                made?.TargetUnitDatas is { Length: 1 } units && units[0]?.Pointer == unit.Pointer;
            BattleActData Make(int id, Il2CppReferenceArray<BattleUnitData> targets, BattleActData.ActType kind)
            {
                watch.Reset();
                return create.Invoke(selector, new object[] { id, targets, kind }) as BattleActData;
            }
            void PlanFor(int id) => plan.Invoke(null, new object[] { actor,
                new List<(int, Il2CppReferenceArray<BattleUnitData>)> { (id, target) } });

            try
            {
                watch.Attach(harmony, create);
                var unscaled = Make(offensive, target, BattleActData.ActType.Normal);
                Check(watch.Early == offensive && watch.Late == offensive && watch.Built == offensive &&
                    watch.LateTarget == player.Pointer && IsOnly(unscaled, player),
                    "enemy act inputs: native ability and explicit target when WC abstains");

                scaling.Tiers = oldTiers.ToArray();
                scaling.Tiers[4] = OneSpell(offensive);
                PlanFor(placeholder);
                var planned = Make(placeholder, null, BattleActData.ActType.Normal);
                Check(watch.Early == placeholder && watch.EarlyTarget == player.Pointer &&
                    watch.Late == offensive && watch.LateTarget == player.Pointer &&
                    watch.Built == offensive && IsOnly(planned, player),
                    $"enemy act inputs: original {placeholder} got its script target before substitution {offensive}");

                scaling.Tiers[4] = OneSpell(self);
                selector.attackUnitData = player;
                var selfCounter = Make(placeholder, target, BattleActData.ActType.Interrupt);
                Check(watch.EarlyTarget == player.Pointer && watch.LateTarget == IntPtr.Zero &&
                    watch.LateType == BattleActData.ActType.Interrupt && watch.Late == self &&
                    watch.Built == self && watch.BuiltTarget == actor.Pointer && IsOnly(selfCounter, actor),
                    $"enemy act inputs: self counter {self} cleared inherited attacker and native selected the actor");

                PlanFor(placeholder);
                int keptBefore = SnesAiHost.TargetsKept;
                var scriptedSelf = Make(placeholder, null, BattleActData.ActType.Interrupt);
                Check(watch.EarlyTarget == player.Pointer && watch.LateTarget == IntPtr.Zero &&
                    watch.BuiltTarget == actor.Pointer && IsOnly(scriptedSelf, player),
                    $"enemy act inputs: script still owns the explicit target after the native self pick " +
                    $"(plan={watch.EarlyTarget == player.Pointer}, cleared={watch.LateTarget == IntPtr.Zero}, " +
                    $"native={watch.BuiltTarget == actor.Pointer}, returned={IsOnly(scriptedSelf, player)}, " +
                    $"kept={SnesAiHost.TargetsKept - keptBefore})");

                scaling.Base = self;
                scaling.Count = 1;
                scaling.Tiers = new[] { OneSpell(offensive) };
                var attackerCounter = Make(self, null, BattleActData.ActType.Interrupt);
                Check(watch.EarlyTarget == IntPtr.Zero && watch.LateTarget == player.Pointer &&
                    watch.LateType == BattleActData.ActType.Interrupt && watch.Late == offensive &&
                    watch.Built == offensive && IsOnly(attackerCounter, player),
                    "enemy act inputs: offensive counter received the attacker before native selection");

                bool armed = true, rejectedCalled = false, competingCalled = false;
                try
                {
                    bool registered = EnemyActInputs.Register(harmony, (_, _, _, _) =>
                    {
                        if (!armed) return null;
                        rejectedCalled = true;
                        throw new InvalidOperationException("expected enemy act policy probe failure");
                    }, priority: 20);
                    registered &= EnemyActInputs.Register(harmony,
                        (_, _, _, _) => armed ? (self, true, null) : null, priority: 10);
                    registered &= EnemyActInputs.Register(harmony, (_, _, _, _) =>
                    {
                        competingCalled |= armed;
                        return null;
                    }, priority: 10);

                    var selected = Make(offensive, target, BattleActData.ActType.Normal);
                    Check(registered && rejectedCalled && !competingCalled && watch.Late == self &&
                        watch.LateTarget == IntPtr.Zero && IsOnly(selected, actor),
                        "enemy act inputs: failed policy left both inputs for the first valid policy at equal priority");
                }
                finally { armed = false; }
            }
            finally
            {
                harmony.Unpatch(create, HarmonyPatchType.All, harmony.Id);
                EnemyActInputProbe.Active = null;
                selector.attackUnitData = oldAttacker;
                scaling.Base = oldBase;
                scaling.Count = oldCount;
                scaling.Tiers = oldTiers;
            }
        }

        sealed class EnemyActInputProbe
        {
            [ThreadStatic] internal static EnemyActInputProbe Active;
            internal int Early, Late, Built;
            internal IntPtr EarlyTarget, LateTarget, BuiltTarget;
            internal BattleActData.ActType LateType;

            internal void Attach(Harmony harmony, System.Reflection.MethodInfo method)
            {
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(EnemyActInputProbe), nameof(BeforePolicy)) { priority = Priority.High });
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(EnemyActInputProbe), nameof(AfterPolicy)) { priority = Priority.Low },
                    postfix: new HarmonyMethod(typeof(EnemyActInputProbe), nameof(AfterNative)) { priority = Priority.First });
            }

            internal void Reset()
            {
                Active = this;
                Early = Late = Built = -1;
                EarlyTarget = LateTarget = BuiltTarget = IntPtr.Zero;
                LateType = default;
            }

            static IntPtr First(Il2CppReferenceArray<BattleUnitData> units) =>
                units is { Length: > 0 } ? units[0]?.Pointer ?? IntPtr.Zero : IntPtr.Zero;

            public static void BeforePolicy(int __0, Il2CppReferenceArray<BattleUnitData> __1)
            {
                if (Active == null) return;
                Active.Early = __0;
                Active.EarlyTarget = First(__1);
            }

            public static void AfterPolicy(int __0, Il2CppReferenceArray<BattleUnitData> __1, BattleActData.ActType __2)
            {
                if (Active == null) return;
                Active.Late = __0;
                Active.LateTarget = First(__1);
                Active.LateType = __2;
            }

            public static void AfterNative(BattleActData __result)
            {
                var probe = Active;
                if (probe == null) return;
                probe.Built = __result?.abilityList is { Count: > 0 } list ? list[0].Id : 0;
                probe.BuiltTarget = First(__result?.TargetUnitDatas);
            }
        }
    }
}
