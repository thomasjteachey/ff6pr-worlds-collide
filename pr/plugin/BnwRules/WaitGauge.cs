using System;
using System.Collections.Generic;
using BraveNewWorld.Rules;
using HarmonyLib;
using Last.Battle;
using Last.Defaine;
using UnityEngine;
using InfoController = Last.UI.KeyInput.BattlePlayerInfomationController;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW's Wait Gauge and ATB colours (c1.asm WaitRemaining/DrawGauge, ee.asm StatusATB):
    //  * command wait times: the PR already waits ("chants") between a command and its
    //    action, per ability. BNW changed SNES's per-command waits (c2.asm CommandWaitTimes):
    //    Bushido/Tools/Blitz/Control/Slot/GP Rain x2, Summon x4, Morph from none to Magic's
    //    double, Jump/Health/Shock halved, Steal/Mug/Runic/Leap/Mimic/Row/Defend/Possess/
    //    Magitek none. With Speed Balance on (AtbFormula), each wait is BNW's in SNES seconds (AbsoluteWait,
    //    Rules/BnwAtb.cs); off, each chant time is scaled by BNW / vanilla for its command;
    //  * while a character waits, their ATB bar shows the wait left, draining (the cast bar);
    //  * the bar is red under Stop, yellow under Slow, green under Haste.
    static class WaitGauge
    {
        internal static bool WaitTimes = true, Gauge = true;
        static BnwData D => EsperHooks.D;

        internal static readonly Color Stop = new Color(213 / 255f, 41 / 255f, 41 / 255f);
        internal static readonly Color Slow = new Color(1f, 222 / 255f, 0f);
        internal static readonly Color Haste = new Color(41 / 255f, 213 / 255f, 41 / 255f);

        static readonly Dictionary<IntPtr, float> totals = new Dictionary<IntPtr, float>();  // action -> chant time
        static readonly Dictionary<IntPtr, (float Last, int Dir)> clocks = new Dictionary<IntPtr, (float, int)>();
        static readonly Dictionary<IntPtr, Color> baseColors = new Dictionary<IntPtr, Color>();
        static float fightUnit = -1f;  // the PR's chant time per SNES wait unit, seen on Fight
        static float fullValue = 1f;   // the gauge value of a full ATB bar

        public static void Apply(Harmony h)
        {
            Hooks.Patch(h, typeof(BattleProgressATBFF6), "GetChantingTime", typeof(WaitGauge), postfix: nameof(Chant_Postfix));
            PalidorRules.Apply(h);
            // Bushido: BNW's SwdTech gauge (every 4 frames +known + 2, C1/FFEA) + its wait on BNW's wait timer, the kit's
            // SnesSwdTech (SnesSwdTechRules: measured in the windowless harness), in place of the chant above
            PrKit.Ff6.SnesSwdTech.On = () => BnwGate.Active && WaitTimes && D != null;
            PrKit.Ff6.SnesSwdTech.Tag = "[wait]";
            PrKit.Ff6.SnesSwdTech.StillHeld = () => AtbRules.Natb;   // its 24 still frames are PickHold's stopped time
            PrKit.Ff6.SnesSwdTech.Gauge = () => PrKit.Ff6.SnesSwdTechRules.Gauge.Bnw;
            PrKit.Ff6.SnesSwdTech.Wait = () => D != null && D.Waits.Commands.TryGetValue(PrKit.Ff6.SnesSwdTech.Command, out var c) ? c.Bnw : 0x20;
            Hooks.Patch(h, typeof(InfoController), "UpdateATB", typeof(WaitGauge), prefix: nameof(Atb_Prefix), postfix: nameof(Atb_Postfix));
        }

        // --- wait times ---------------------------------------------------------------------

        public static void Chant_Postfix(BattleProgressATBFF6 __instance, BattleActData battleActData, ref float __result)
        {
            if (!BnwGate.Active) return;
            if (D == null || battleActData == null || !Hooks.IsA<BattleProgressATBFF6>(__instance)) return;
            try
            {
                if (WaitTimes && PalidorRules.AbilityId(battleActData) == BnwAtb.PalidorLandingAbility)
                {
                    __result = BattleClockSeconds(BnwAtb.PalidorSeconds);
                    Timed[battleActData.Pointer] = (battleActData.Command?.Id ?? 0, BnwAtb.PalidorWait, (float)BnwAtb.PalidorSeconds);
                    Hooks.NoteOnce("palidor-wait", () => $"[wait] Palidor landing: {BnwAtb.PalidorSeconds:0.000} s for every rider");
                }
                else if (WaitTimes && AtbRules.SpeedBalance && battleActData.AttackUnitData?.TryCast<BattlePlayerData>() != null)
                    AbsoluteWait(battleActData, ref __result);
                else if (WaitTimes && battleActData.AttackUnitData?.TryCast<BattlePlayerData>() != null)
                {
                    var (vanilla, bnw, what) = WaitsFor(battleActData);
                    float before = __result;
                    if (what == "Fight" && before > 0) fightUnit = before / Math.Max(1, vanilla);
                    if (vanilla > 0 && vanilla != bnw) __result = before * bnw / vanilla;
                    else if (vanilla == 0 && bnw > 0 && fightUnit > 0) __result = Math.Max(before, fightUnit * bnw);
                    float after = __result;
                    if (what != null)
                        Hooks.NoteOnce("chant-" + what, () => $"[wait] {what}: chant time {before:0.##} -> {after:0.##} (SNES wait {vanilla:X2} -> {bnw:X2})");
                }
                PickHold(battleActData);   // nATB: time stands still 24 frames after a command is picked
                PrKit.Ff6.SnesSwdTech.Retime(battleActData, ref __result);   // a character's Bushido: the SNES's gauge + wait
                totals[battleActData.Pointer] = __result;
            }
            catch (Exception e) { Hooks.WarnOnce("WaitGauge.Chant", e); }
        }

        // With Speed Balance on (AtbRules): the wait as BNW's SNES times it, in seconds of battle clock (Rules/BnwAtb.cs:
        // BNW's table on BNW's ATB rate; Fight at Speed 33 0.70 s where the PR's own chant is 1.64 s), not a ratio
        // on the PR's chant, whose shape (20 x ability_wait / (Agility / 2 + 20)) isn't the SNES's. The chant counts
        // down at the frame's time x the battle speed (UpdateChantTime), so the seconds are x that speed (x1 under
        // nATB's lock), as the kit's SnesAtb does for vanilla.
        internal static readonly Dictionary<IntPtr, (int Command, int Wait, float Seconds)> Timed = new Dictionary<IntPtr, (int, int, float)>();   // test: act -> BNW's wait
        static int timedLogged;
        static readonly HashSet<int> unknownCommands = new HashSet<int>();

        static void AbsoluteWait(BattleActData act, ref float chant)
        {
            var abilities = act.abilityList;
            var ab = abilities != null && abilities.Count > 0 ? abilities[0] : null;
            var u = act.AttackUnitData;
            var p = u?.BattleUnitDataInfo?.Parameter;
            if (ab == null || p == null) return;
            var (haste, slow, wild, dancing) = Conditions(act);
            int cmd = act.Command?.Id ?? 0;
            // BNW's Dance (CommandRules.Dance): the dancer stays under control, so no Dance act is an automatic one
            bool autoDance = dancing && cmd == PrKit.Ff6.SnesAtbRules.DanceCommand && !CommandRules.Dance;
            float was = chant;
            var kind = BnwAtb.WaitFor(D.Waits, ab.TypeId, cmd, false, act.isManipulateAttack, wild, act.isRampageAct, autoDance,
                                      act.isCopiedAct, out int wait);
            if (kind == BnwAtb.Wait.Game) return;
            if (kind == BnwAtb.Wait.Unknown)
            {
                if (unknownCommands.Add(cmd))
                    Plugin.L.LogInfo($"[wait] no BNW wait for command {cmd} (ability {ab.Id}, type {ab.TypeId}): the game's chant {was:0.00} stays");
                return;
            }
            double secs = kind == BnwAtb.Wait.Timed ? BnwAtb.Seconds(wait, p.ConfirmedAgility(), haste, slow) : 0;
            chant = BattleClockSeconds(secs);
            if (Timed.Count > 500) Timed.Clear();
            Timed[act.Pointer] = (cmd, wait, (float)secs);
            if (timedLogged < 6)
            {
                timedLogged++;
                Plugin.L.LogInfo($"[wait] command {cmd} (ability {ab.Id}, type {ab.TypeId}): BNW's wait {wait:X2} = {secs:0.00} s at Speed " +
                                 $"{p.ConfirmedAgility()}{(haste ? " Haste" : "")}{(slow ? " Slow" : "")} (the game's chant {was:0.00})");
            }
        }

        static float BattleClockSeconds(double seconds)
        {
            int speed = Last.Management.UserDataManager.Instance()?.Config?.BattleSpeed ?? 2;
            return (float)(seconds * BattleUtility.GetBattleSpeedByConfigValue(speed));
        }

        // nATB's hold after a pick (Rules/BnwAtb.cs PickHoldFrames; tools/snes_command_wait.py): BNW's SNES stops its whole
        // battle clock for 24 frames once a character's command is chosen (the step back's animation holds $3A8F), the
        // chooser's wait included; then the wait runs. The kit's action freeze holds time for that long (nATB on), once
        // an act (the chant is asked for more than once); Bushido's chant leaves those frames out (SnesSwdTech.StillHeld).
        static readonly Dictionary<IntPtr, float> picks = new Dictionary<IntPtr, float>();
        internal static int PickHolds;

        static void PickHold(BattleActData act)
        {
            if (!AtbRules.Natb || PalidorRules.AbilityId(act) == BnwAtb.PalidorLandingAbility) return;
            var u = act.AttackUnitData;
            var p = u?.BattleUnitDataInfo?.Parameter;
            if (p == null || u.TryCast<BattlePlayerData>() == null) return;
            float now = Time.time;
            if (picks.TryGetValue(act.Pointer, out var at) && now - at < 30f) return;
            if (picks.Count > 200) picks.Clear();
            picks[act.Pointer] = now;
            var abilities = act.abilityList;
            int type = abilities != null && abilities.Count > 0 ? abilities[0]?.TypeId ?? 0 : 0;
            var (_, _, wild, dancing) = Conditions(act);
            int cmd = act.Command?.Id ?? 0;
            bool autoDance = dancing && cmd == PrKit.Ff6.SnesAtbRules.DanceCommand && !CommandRules.Dance;
            if (!BnwAtb.Picked(type, false, act.isManipulateAttack, wild, act.isRampageAct, autoDance)) return;
            PrKit.Ff6.SnesActionFreeze.HoldFor((float)BnwAtb.PickHoldSeconds);
            if (++PickHolds <= 3)
                Plugin.L.LogInfo($"[wait] command {cmd} picked: time held {BnwAtb.PickHoldFrames} frames ({BnwAtb.PickHoldSeconds:0.00} s, nATB)");
        }

        // Haste, Slow, Berserk/Muddle, Dance among a unit's conditions
        static (bool Haste, bool Slow, bool Wild, bool Dancing) Conditions(BattleActData act)
        {
            bool haste = false, slow = false, wild = false, dancing = false;
            var list = act.AttackUnitData?.BattleUnitDataInfo?.Parameter?.CurrentConditionList;
            if (list != null)
                foreach (var c in list)
                {
                    if (c == null) continue;
                    int t = c.ConditionType;
                    if (t == PrKit.Ff6.SnesAtbRules.HasteType) haste = true;
                    else if (t == PrKit.Ff6.SnesAtbRules.SlowType) slow = true;
                    else if (t == PrKit.Ff6.SnesAtbRules.BerserkType || t == PrKit.Ff6.SnesAtbRules.ConfusionType) wild = true;
                    else if (t == PrKit.Ff6.SnesAtbRules.DanceType) dancing = true;
                }
            return (haste, slow, wild, dancing);
        }

        static (int Vanilla, int Bnw, string What) WaitsFor(BattleActData act)
        {
            var w = D.Waits;
            var abilities = act.abilityList;
            var first = abilities != null && abilities.Count > 0 ? abilities[0] : null;
            if (first != null && first.TypeId == w.SummonAbilityType) return (w.SummonVanilla, w.SummonBnw, "Summon");
            int command = act.Command?.Id ?? -1;
            if (w.Commands.TryGetValue(command, out var c))
                return (c.Vanilla, c.Bnw, command == w.FightCommandId ? "Fight" : "command " + command);
            return (0, 0, null);
        }

        // --- the bar ------------------------------------------------------------------------

        static BattleProgressATB Progress() => BattlePlugManager.Instance()?.BattleProgress?.TryCast<BattleProgressATB>();

        // The wait left for a character's chosen action as a fraction (1 = just chosen), or -1.
        static float WaitLeft(BattlePlayerData player)
        {
            var list = Progress()?.chantingInfo;
            if (list == null) return -1f;
            for (int i = 0; i < list.Count; i++)
            {
                var info = list[i];
                var act = info.actData;
                if (act?.AttackUnitData == null || act.AttackUnitData.Pointer != player.Pointer) continue;
                if (!totals.TryGetValue(act.Pointer, out var total) || total <= 0f) return -1f;
                float time = info.time;
                // the chant clock counts one way or the other: learn it from two readings
                int dir = 0;
                if (clocks.TryGetValue(act.Pointer, out var c))
                    dir = time < c.Last ? -1 : time > c.Last ? 1 : c.Dir;
                clocks[act.Pointer] = (time, dir);
                if (dir == 0) return 1f;
                Hooks.NoteOnce("chant-clock", () => $"[wait] chant clock counts {(dir < 0 ? "down" : "up")}: {time:0.##} of {total:0.##}");
                float left = dir < 0 ? time / total : 1f - time / total;
                return Mathf.Clamp01(left);
            }
            return -1f;
        }

        public static void Atb_Prefix(InfoController __instance, BattlePlayerData player, ref float value)
        {
            if (!BnwGate.Active) return;
            if (!Gauge || player == null || !Hooks.IsA<InfoController>(__instance)) return;
            try
            {
                if (value > fullValue) fullValue = value;  // 1 or 100, whichever this gauge uses
                float left = WaitLeft(player);
                if (left < 0f) return;
                value = left * fullValue;
                Hooks.NoteOnce("wait-shown", () => $"[wait] Wait Gauge drawn for {player.GetOwnedCharacterData()?.Name}: {left:P0} left (full bar = {fullValue})");
            }
            catch (Exception e) { Hooks.WarnOnce("WaitGauge.Bar", e); }
        }

        public static void Atb_Postfix(InfoController __instance, BattlePlayerData player)
        {
            if (!BnwGate.Active) return;
            if (!Gauge || player == null || !Hooks.IsA<InfoController>(__instance)) return;
            try
            {
                var contents = __instance.contentList;
                if (contents == null) return;
                foreach (var content in contents)
                {
                    if (content?.TargetData == null || content.TargetData.Pointer != player.Pointer) continue;
                    var view = content.view;
                    var color = StatusColor(player);
                    Tint(view?.atbGauge?.gaugeImage, color);
                    Tint(view?.maxGaugeImage, color);
                    break;
                }
            }
            catch (Exception e) { Hooks.WarnOnce("WaitGauge.Color", e); }
        }

        static Color? StatusColor(BattlePlayerData player)
        {
            var conditions = player.BattleUnitDataInfo?.GetConfirmedConditionType();
            if (conditions == null) return null;
            if (conditions.Contains(ConditionType.Stop)) return Stop;
            if (conditions.Contains(ConditionType.Slow)) return Slow;
            if (conditions.Contains(ConditionType.Heist)) return Haste;
            return null;
        }

        // The tint goes on the image's CanvasRenderer colour (multiplied with Graphic.color) when the
        // gauge's own colour is white, so image.color stays the game's: the separate Battle Options
        // mod copies the first character gauge's image.color once for its enemy bars (EnemyAtb
        // TakeArt), which a status tint there would have turned red/yellow/green for the session.
        // A gauge with a coloured image.color is tinted by replacing it, as before.
        static void Tint(UnityEngine.UI.Image image, Color? color)
        {
            if (image == null) return;
            var key = image.Pointer;
            if (!baseColors.TryGetValue(key, out var original))
            {
                baseColors[key] = original = image.color;
                var o = original;
                Hooks.NoteOnce("atb-tint", () => $"[wait] ATB gauge colour {o}: tinted through its {(White(o) ? "CanvasRenderer" : "image colour")}");
            }
            if (White(original))
            {
                var cr = image.canvasRenderer;
                if (cr == null) return;
                var want = color ?? Color.white;
                want.a = cr.GetAlpha();   // the game's own fades stay
                if (cr.GetColor() != want) cr.SetColor(want);
                return;
            }
            var replace = color ?? original;
            if (image.color != replace) image.color = replace;
        }

        static bool White(Color c) => c.r >= 0.99f && c.g >= 0.99f && c.b >= 0.99f;

        // harness (bnwui bars): each party member's bar as drawn now: the wait left (a cast bar) or the gauge
        internal static string Bars()
        {
            var battle = BattlePlugManager.Instance();
            if (battle == null || !battle.IsBattle()) return "error: not in a battle";
            var parts = new List<string>();
            foreach (var u in battle.GetPlayerUnits())
            {
                var p = u.TryCast<BattlePlayerData>();
                if (p == null) continue;
                float left = WaitLeft(p);
                var c = StatusColor(p);
                parts.Add($"{p.ownedCharacterData?.Name}: {(left >= 0 ? $"waiting, {left:P0} left (cast bar)" : "no wait")}" +
                          (c != null ? $", tint {(c == Stop ? "Stop" : c == Slow ? "Slow" : "Haste")}" : ""));
            }
            return string.Join(" | ", parts);
        }

        // A new battle: forget the last one's actions.
        static bool inBattle;

        internal static void Track()
        {
            try
            {
                var battle = BattlePlugManager.Instance();
                bool now = battle != null && battle.IsBattle();
                if (now && !inBattle)
                {
                    totals.Clear();
                    clocks.Clear();
                }
                inBattle = now;
            }
            catch (Exception e) { Hooks.WarnOnce("WaitGauge.Track", e); }
        }
    }
}
