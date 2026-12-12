using System;
using System.Collections.Generic;
using System.Linq;
using Last.Battle;
using Last.Map;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        // Esper Mountain's Ultros fight in a WC game (GitHub issue 7): the statue scene (sc_e_0547)
        // drops Ultros (field entity 1) in and knocks the stand-ins down; WC's after-fight script
        // (sc_e_0547_1, wc_events.esper_mountain) puts them away. Checks, on the field right after the
        // fight: Ultros (1) and the fight's trigger (2) not shown, as vanilla's own tail hides them
        // (0.6.50 left Ultros standing until the next map load); again after leaving and coming back.
        // The party is kept alive and the fight ended by force a few seconds in (a won fight's result
        // screen waits for a button headless); the game goes on with the after-script, as in fc_trip.
        static List<(float, Func<bool>)> Plan_esper_ultros(string name)
        {
            const int Room = 425, Ultros = 1, Trigger = 2;
            int tries = 0, polls = 0, after = 0;
            float fightAt = -1;
            bool sawBattle = false, sawUltros = false;
            string Objects() => $"Ultros {Shown(Ultros)}, trigger {Shown(Trigger)}";
            Func<bool> run = null, watch = null;
            run = () =>
            {
                if (WcEvents.RunScript("sc_e_0547")) { Plugin.L.LogInfo($"[wc test] {name}: statue scene started ({Objects()})"); return true; }
                if (++tries < 15) { plan.Insert(0, (2f, run)); return true; }
                Check(false, $"{name}: sc_e_0547 didn't start");
                return false;
            };
            watch = () =>
            {
                float now = Time.realtimeSinceStartup;
                var b = BattlePlugManager.Instance();
                bool inBattle = b != null && b.IsBattle();
                if (inBattle)
                {
                    if (!sawBattle) { sawBattle = true; fightAt = now; Plugin.L.LogInfo($"[wc test] {name}: fight, party {b.MonsterParty?.Id}"); }
                    foreach (var p in b.GetPlayerUnits())
                    {
                        var pr = p?.BattleUnitDataInfo?.Parameter;
                        if (pr != null && pr.CurrentHP > 0 && pr.CurrentHP < 9999) { if (pr.BaseMaxHp < 9999) pr.BaseMaxHp = 9999; pr.CurrentHP = 9999; }
                    }
                    var j = b.BattleEndJugment;
                    if (now - fightAt > 4 && j != null && !j.isForce)
                    {
                        j.SetEnabled(true);
                        j.CurrentEndJugmentType = BattleEndJugment.EndJugmentType.Normal;
                        j.isForce = true;
                        Plugin.L.LogInfo($"[wc test] {name}: fight ended by force");
                    }
                }
                else if (!sawBattle)
                {
                    if (Shown(Ultros) == "+") sawUltros = true;
                    if (polls % 3 == 0) Plugin.L.LogInfo($"[wc test] {name}: scene {polls} s, {Objects()}");
                }
                else if (Object.FindObjectOfType<FieldMap>() != null)
                {
                    var (black, state) = ScreenBlack();
                    after++;
                    Plugin.L.LogInfo($"[wc test] {name}: after the fight {after} s: {state}; script '{Last.Interpreter.Integrator.Instance?.scriptName}', busy {WcEvents.EventBusy()}, {Objects()}");
                    if (after < 20 && (black || WcEvents.EventBusy())) { plan.Insert(0, (1f, watch)); return true; }
                    // (a test run's scene is quicker than these 1 s polls: a note, not a check; 0.6.66's data showed
                    // Ultros right after the fight, so the scene does put him there)
                    Plugin.L.LogInfo($"[wc test] {name}: Ultros seen during the scene: {sawUltros}");
                    Check(!black && !WcEvents.EventBusy(), $"{name}: the field came back ({state})");
                    Check(Shown(Ultros) != "+" && Shown(Trigger) != "+", $"{name}: Ultros and the fight's trigger off the field after the fight ({Objects()})");
                    plan.InsertRange(0, new List<(float, Func<bool>)>
                    {
                        (1f, () => WcEvents.GotoMap(424, 1)),
                        (8f, () => WcEvents.GotoMap(Room, 1)),
                        (8f, () =>
                        {
                            Check(Shown(Ultros) != "+" && Shown(Trigger) != "+", $"{name}: Ultros and the fight's trigger off the field after leaving and coming back ({Objects()})");
                            return true;
                        }),
                    });
                    return true;
                }
                if (++polls < 150) { plan.Insert(0, (1f, watch)); return true; }
                Check(false, $"{name}: the fight {(sawBattle ? "didn't end" : "never started")} ({Objects()})");
                return false;
            };
            return new List<(float, Func<bool>)>
            {
                (0f, () => { Plugin.L.LogInfo($"[wc test] {name}: party [{string.Join(" ", PartyIds())}], warp {Room}:1"); return WcEvents.GotoMap(Room, 1); }),
                (6f, run),
                (1f, watch),
            };
        }
    }
}
