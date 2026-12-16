using System;
using System.Collections.Generic;
using BraveNewWorld.Rules;
using HarmonyLib;
using PrKit.Ff6;
using Last.Battle;
using Last.Battle.Function;
using Last.Data;
using Last.Data.Master;
using Last.Defaine;
using Last.Management;
using Last.Systems;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW command and status rules (c2.asm; decompiled game code in tools/decomp):
    //  * Steal (StealFunction C2/399E): success (Speed*2 + 112)/256, sure at Speed >= 72;
    //    the rare slot when random(256) < Speed, else the common one; an empty slot fails.
    //    The PR: (Lv + 50 - target Lv)/99, rare 12% (CalcExecuteFF6.StealExecution). Applied
    //    on CalcControllerProvider.GetStealStatus: HitType Hit (0) + stealContentId = slot
    //    (1 common, 2 rare), Non (-1) = failed.
    //  * turns (c1.asm HalfTurn, C2/67B0 CheckCantrip): after Defend or Row the gauge starts
    //    half full; after a successful Steal/Mug or a character's Scan it is full (a free
    //    turn). BattleProgressATB.ActExectionEndDelegate zeroes the gauge at act end; the
    //    postfix sets it again.
    //  * Reflect (ReflectClear C2/...): permanent (condition data), but each reflection has an
    //    85/256 chance to remove it, unless it comes from equipment; removed when the act ends.
    //  * Spirit evasion of statuses (StamEvdChk C2/23B2): BNW's Stamina-evadable spells and
    //    monster specials miss a target's status with chance (Stamina+1)/128
    //    (AddConditionFunctionSerial.CheckForceMissCondition, a policy of the kit's StatusChanges).
    static class CommandRules
    {
        internal static bool Steal = true, Turns = true, Reflect = true, SpiritEvade = true, Dance = true;
        static readonly Random Rng = new Random();
        static BnwData D => EsperHooks.D;

        const int Defend = 2, Row = 5, DanceCommand = 22, ScanAbility = 64;
        internal const int NoiseBlasterItem = 30;   // PR item id (tools 30-37)
        internal static int NoiseEvades;   // tests
        const int DanceStatus = 51;  // condition 51 (type 619), added by every dance (function 9)
        static readonly Dictionary<IntPtr, int> lastCommand = new Dictionary<IntPtr, int>();
        static readonly HashSet<IntPtr> freeTurn = new HashSet<IntPtr>();
        static readonly List<BattleUnitData> reflectBreaks = new List<BattleUnitData>();

        public static void Apply(Harmony h)
        {
            // the kit's SnesSteal keeps one policy: a host mod installs its own and asks these while BNW's rules are on
            if (BnwHost.Standalone) SnesSteal.Apply(h, ChooseSteal, NoteSteal);
            PrKit.BattleActCreation.Observe(h, ObserveAct);
            PrKit.BattleActionEnd.Observe(h, OnActionEnd);
            if (!BattleReflect.ObserveReflected(h, r => Reflect_Postfix(r.Act, r.Reflector)))
                Plugin.L.LogWarning("[commands] Reflect never breaks: the shared reflect hook is missing");
            if (!StatusChanges.RegisterForcedMiss(h, "bnw spirit evasion", SpiritEvasion))
                Plugin.L.LogWarning("[commands] Spirit evasion of statuses is off: the shared forced-miss hook is missing");
            PrKit.Ff6.BattleCalcs.RegisterOverride(h, "bnw unique formulas", Unique);
        }

        // --- Steal --------------------------------------------------------------------------

        // tests: force the next steals' outcome (null = roll)
        internal static bool? ForceSteal;

        internal static void NoteSteal(StealAttempt attempt, bool stolen)
        {
            // Mug also observes the game's outcome when the custom Steal rule is off.
            if (attempt.Calculator.target != null) EngineRules.NoteSteal(attempt.Calculator.target, stolen);
        }

        internal static StealOutcome? ChooseSteal(StealAttempt attempt)
        {
            if (!Steal) return null;
            var calculator = attempt.Calculator;
            if (ForceSteal is bool forced && calculator.userCharaData != null)
                return new StealOutcome(forced ? HitType.Hit : HitType.Non, forced ? 1 : 0);
            if (!attempt.HasItemTarget) return null;

            // BNW CoinHelp (c2.asm 2773): Steal goes through hit determination like an attack.
            var thief = calculator.GetUnitData(calculator.attack);
            var thiefStatus = thief?.BattleUnitDataInfo?.GetConfirmedConditionType();
            bool blind = thiefStatus != null && thiefStatus.Contains(Last.Defaine.ConditionType.Blind);
            int evade = Math.Clamp(calculator.target?.ConfirmedEvasionRate() ?? 0, 0, 128);
            int hitChance = (blind ? 50 : 255) * Math.Max(0, 256 - evade * 2) / 256;
            if (hitChance <= Rng.Next(100))
            {
                Hooks.NoteOnce("steal-miss", () => $"[commands] Steal missed (BNW hit roll: {hitChance}% with Evade {evade}{(blind ? ", blinded" : "")})");
                return new StealOutcome(HitType.Miss);
            }

            int speed = Math.Clamp(calculator.attack.ConfirmedAgility(), 0, 255);
            int chance = speed * 2 + 112;
            bool success = chance >= 256 || Rng.Next(256) < chance;
            int slot = Rng.Next(256) < speed ? 2 : 1;
            if ((slot == 2 ? attempt.Rare : attempt.Common) == 0) success = false;
            var gameHit = attempt.Original.GetHitType();
            Hooks.NoteOnce("steal", () =>
                $"[commands] Steal (Speed {speed}): game {gameHit}/slot {attempt.OriginalSlot} -> BNW {(success ? (slot == 2 ? "rare" : "common") : "fail")} " +
                $"(success {Math.Min(256, chance)}/256, rare {speed}/256)");
            System.Action onApplied = success && thief != null ? () => freeTurn.Add(thief.Pointer) : null;
            return new StealOutcome(success ? HitType.Hit : HitType.Non, success ? slot : 0, onApplied);
        }

        // --- turns ---------------------------------------------------------------------------

        static void ObserveAct(BattleActData battleActData)
        {
            if (!BnwGate.Active) return;
            if ((!Turns && !Dance) || battleActData == null) return;
            try
            {
                var unit = battleActData.AttackUnitData;
                if (unit == null) return;
                var ptr = unit.Pointer;
                freeTurn.Remove(ptr);
                lastCommand[ptr] = battleActData.Command?.Id ?? 0;
                var abilities = battleActData.abilityList;
                if (abilities != null && abilities.Count > 0 && abilities[0]?.Id == ScanAbility && unit.TryCast<BattlePlayerData>() != null)
                    freeTurn.Add(ptr);
            }
            catch (Exception e) { Hooks.WarnOnce("CommandRules.Act", e); }
        }

        static void OnActionEnd(BattleProgressATB progress, BattleUnitData battleUnitData, bool isCounter)
        {
            if (!BnwGate.Active) return;
            try
            {
                RemoveBrokenReflects();
                if (isCounter || battleUnitData == null) return;
                var ptr = battleUnitData.Pointer;
                // BNW (3.0 choreography.asm): no Dance status, one dance per command; the
                // dancer stays under control (vanilla/PR: auto-dances until the battle ends)
                if (Dance && lastCommand.TryGetValue(ptr, out int danced) && danced == DanceCommand)
                {
                    BattlePlugManager.Instance()?.BattleConditionController?.InterruptRemoveCondition(battleUnitData, DanceStatus);
                    Hooks.NoteOnce("dance-once", () => "[commands] Dance: one dance per command (Dance status removed)");
                }
                float max = BattleProgressATB.MaxATBGauge;
                if (!Turns) { lastCommand.Remove(ptr); return; }
                if (freeTurn.Remove(ptr))
                {
                    progress.ChangeATBGaugeByUnitData(battleUnitData, max);
                    Hooks.NoteOnce("turn-free", () => "[commands] free turn after a successful Steal/Mug or Scan: gauge full");
                }
                else if (lastCommand.TryGetValue(ptr, out int cmd) && (cmd == Defend || cmd == Row))
                {
                    progress.ChangeATBGaugeByUnitData(battleUnitData, max * 126f / 256f);
                    Hooks.NoteOnce("turn-half", () => $"[commands] half turn after {(cmd == Defend ? "Defend" : "Row")}: gauge {max * 126f / 256f:0.#} of {max:0.#}");
                }
                lastCommand.Remove(ptr);
            }
            catch (Exception e) { Hooks.WarnOnce("CommandRules.ActEnd", e); }
        }

        // --- Reflect -------------------------------------------------------------------------

        public static void Reflect_Postfix(BattleActData battleActData, BattleUnitData reflectUser)
        {
            if (!BnwGate.Active) return;
            if (!Reflect || reflectUser == null) return;
            try
            {
                if (Rng.Next(256) >= 85 || FromEquipment(reflectUser)) return;
                reflectBreaks.Add(reflectUser);
            }
            catch (Exception e) { Hooks.WarnOnce("CommandRules.Reflect", e); }
        }

        // equipment Reflect is an immunity in BNW (it never breaks); monsters keep theirs too
        static bool FromEquipment(BattleUnitData u)
        {
            var p = u.BattleUnitDataInfo?.Parameter?.TryCast<PlayerCharacterParameter>();
            if (p == null) return true;
            var list = p.GetEquipmentConfirmedConditionList();
            if (list == null) return false;
            foreach (var c in list)
                if (c != null && c.ConditionType == (int)ConditionType.Reflex) return true;
            return false;
        }

        static void RemoveBrokenReflects()
        {
            if (reflectBreaks.Count == 0) return;
            var conditions = BattlePlugManager.Instance()?.BattleConditionController;
            foreach (var u in reflectBreaks)
            {
                try
                {
                    conditions?.InterruptRemoveCondition(u, ConditionType.Reflex);
                    Hooks.NoteOnce("reflect-break", () => "[commands] Reflect broke after reflecting (85/256)");
                }
                catch (Exception e) { Hooks.WarnOnce("CommandRules.ReflectRemove", e); }
            }
            reflectBreaks.Clear();
        }

        // --- unique formulas (ability process_prog) ------------------------------------------
        //  GIL_THROW (GP Rain, CoinToss C2/...): Stamina*10*Level / (2*(targets+1))
        //  CHAKRA (Mantra, C2 3316): (current HP/64 + Level) * Stamina / 4 to each ally
        internal static bool Uniques = true;

        // the kit's override phase on GetUniqueStatus results
        static PrKit.Ff6.CalcOverride? Unique(PrKit.Ff6.BattleCalc calc)
        {
            if (!BnwGate.Active) return null;
            var __instance = calc.Provider;
            if (!Uniques || __instance == null || calc.Site != PrKit.Ff6.CalcSite.Unique) return null;
            try
            {
                var prog = __instance.ability?.ProcessProg;
                var a = __instance.attack;
                if (string.IsNullOrEmpty(prog) || a == null) return null;
                int lv = a.ConfirmedLevel();
                bool player = a.TryCast<PlayerCharacterParameter>() != null;
                int sta = player ? Math.Clamp(a.ConfirmedVitality(), 0, 255) : BattleFormulas.MonsterStamina(a.ConfirmedMaxHp());
                int value = calc.Value, now;
                var hit = calc.NativeHitType;
                if (prog == "GIL_THROW" && hit == HitType.Hit)
                    now = sta * 10 * lv / (2 * (Math.Max(1, __instance.numTarget) + 1));
                else if (prog == "CHAKRA" && hit == HitType.Recovery)
                    now = (a.CurrentHP / 64 + lv) * sta / 4;
                else return null;
                now = Math.Clamp(now, 1, 9999);
                Hooks.NoteOnce("unique-" + prog, () => $"[commands] {prog}: game {value} -> BNW {now} (Lv {lv}, Stamina {sta})");
                return new PrKit.Ff6.CalcOverride(now);
            }
            catch (Exception e) { Hooks.WarnOnce("CommandRules.Unique", e); return null; }
        }

        // --- Spirit evasion ------------------------------------------------------------------

        // a forced-miss policy (the kit's StatusChanges): true when Spirit evades, null to keep the game's answer
        static bool? SpiritEvasion(StatusCheck check)
        {
            if (!BnwGate.Active) return null;
            var attackerParameter = check.Attacker;
            var targetParameter = check.Target;
            if (!SpiritEvade || check.NativeForced || D == null || targetParameter == null || attackerParameter == null) return null;
            try
            {
                var c = BattleControllerManagement.Instance()?.GetCurrentProvider()?.TryCast<CalcControllerProvider>();
                var ability = c?.ability;
                // BNW's Noise Blaster (c2.asm Noiseblaster: "Stamina Evade" on its Muddle): a tool, so the
                // act carries the item (PR item 30), not a listed ability
                bool noise = c?.item?.Item?.Id == NoiseBlasterItem;
                // only for the act being computed (the provider's own attacker and target)
                if ((ability == null && !noise) || c.attack == null || c.target == null ||
                    c.attack.Pointer != attackerParameter.Pointer || c.target.Pointer != targetParameter.Pointer) return null;
                if (!noise && !D.SpiritEvadeAbilities.Contains(ability.Id)) return null;
                bool player = targetParameter.TryCast<PlayerCharacterParameter>() != null;
                int stamina = player ? Math.Clamp(targetParameter.ConfirmedVitality(), 0, 255)
                    : BattleFormulas.MonsterStamina(targetParameter.ConfirmedMaxHp());
                if (Rng.Next(128) > stamina) return null;
                if (noise) NoiseEvades++;
                int id = noise ? -NoiseBlasterItem : ability.Id;
                Hooks.NoteOnce(noise ? "spirit-evade-noise" : "spirit-evade", () => $"[commands] Spirit evaded a status ({(id < 0 ? "Noise Blaster" : $"ability {id}")}, Stamina {stamina}: {stamina + 1}/128)");
                return true;
            }
            catch (Exception e) { Hooks.WarnOnce("CommandRules.SpiritEvade", e); return null; }
        }
    }
}
