// The enemy_ai_each@ check's plan: moved verbatim out of WcTest.cs's CheckPlans (roadmap item 5).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        static List<(float, Func<bool>)> Plan_enemy_ai_each(string name)
        {
                // several monsters' fights in one run (PR monster ids after the @, "+"-separated; the request
                // splits checks at commas): each monster's first party, 30 s on auto with both sides kept alive
                // (monsters get HP no early party takes in a hit, topped up), its turns, counters and
                // entries/exits logged; then "Nk" lets the party kill the monster, "No" its partners, and 15 s
                // more show what the deaths bring in; the battle is then ended as the PR's BattleForceExit
                // ends one. "Nr" kills the monster only after it returns from hiding and checks Whelk's
                // head death, shell death, and natural victory. A fight whose monsters took no turn fails.
                // "Nt" and "Nu" use the front Phantom Train chest and kill after return or before the first retreat.
                var list = name.Substring(14).Split('+', ' ').Where(x => x.Trim().Length > 0).Select(x => x.Trim()).ToList();
                var steps = new List<(float, Func<bool>)>();
                int turnsAt = 0, countersAt = 0, entriesAt = 0, finalsAt = 0, party = 0;
                var exposed = new HashSet<int>();   // unique ids no longer kept alive
                var low = new HashSet<int>();       // unique ids held at 2000 HP (their low-HP branches)
                int returnMonster = 0;
                bool loweredAfterReturn = false, initialKill = false;
                string Enemies(BattlePlugManager b)
                {
                    var l = new List<string>();
                    foreach (var e in b.GetEnemyUnits())
                    {
                        var ed = e?.TryCast<BattleEnemyData>();
                        if (ed == null) continue;
                        var pr = ed.BattleUnitDataInfo?.Parameter;
                        var conds = new List<string>();
                        if (pr?.CurrentConditionList != null) foreach (var c in pr.CurrentConditionList) if (c != null) conds.Add(((int)c.ConditionType).ToString());
                        l.Add($"{ed.UniqueId}:{ed.GetMonster()?.Id} HP {pr?.CurrentHP} [{string.Join(",", conds)}]");
                    }
                    return string.Join("; ", l);
                }
                recorder = () =>
                {
                    var b = BattlePlugManager.Instance();
                    if (b == null || !b.IsBattle()) return;
                    foreach (var u in b.GetPlayerUnits())
                    {
                        var pr = u?.BattleUnitDataInfo?.Parameter;
                        if (pr != null && pr.CurrentHP > 0 && pr.CurrentHP < 9999) { if (pr.BaseMaxHp < 9999) pr.BaseMaxHp = 9999; pr.CurrentHP = 9999; }
                    }
                    if (returnMonster != 0 && !loweredAfterReturn && WcEnemyAi.Entries > entriesAt &&
                        WcEnemyAi.LastEntry.Contains(":back"))
                    {
                        foreach (var u in b.GetEnemyUnits())
                        {
                            var ed = u?.TryCast<BattleEnemyData>();
                            if (ed?.GetMonster()?.Id != returnMonster ||
                                !(Integrator.Instance?.IsBattleAICoreAlive(ed.UniqueId) ?? false)) continue;
                            var hp = ed.BattleUnitDataInfo?.Parameter;
                            if (hp == null || hp.CurrentHP <= 1) continue;
                            exposed.Add(ed.UniqueId);
                            hp.CurrentHP = 1;
                            loweredAfterReturn = true;
                            Plugin.L.LogInfo($"[wc test] enemy_ai_each@{returnMonster}: returned head core alive; lowered to 1 HP: {Enemies(b)}");
                            break;
                        }
                    }
                    foreach (var u in b.GetEnemyUnits())
                    {
                        var ed = u?.TryCast<BattleEnemyData>();
                        var pr = ed?.BattleUnitDataInfo?.Parameter;
                        if (pr == null || pr.CurrentHP <= 0 || exposed.Contains(ed.UniqueId)) continue;
                        if (initialKill && ed.GetMonster()?.Id == 310) continue;
                        if (pr.BaseMaxHp < 30000) pr.BaseMaxHp = 30000;
                        int max = low.Contains(ed.UniqueId) ? 2000 : pr.ConfirmedMaxHp();
                        if (pr.CurrentHP < max) pr.CurrentHP = max;
                    }
                };
                foreach (var item in list)
                {
                    char mode = char.IsLetter(item[item.Length - 1]) ? item[item.Length - 1] : ' ';
                    int monster = int.Parse(mode == ' ' ? item : item.Substring(0, item.Length - 1));
                    bool trainBox = mode == 't' || mode == 'u';
                    bool killAfterReturn = mode == 'r' || mode == 't';
                    if (trainBox)
                        steps.Add((0, () =>
                        {
                            bool warped = WcEvents.GotoMap(433, 1);
                            Check(warped, "warped to the front Phantom Train trap chest");
                            return warped;
                        }));
                    steps.Add((trainBox ? 4f : 1f, () =>
                    {
                        returnMonster = killAfterReturn ? monster : 0;
                        initialKill = mode == 'u';
                        party = 0;
                        exposed.Clear();
                        low.Clear();
                        loweredAfterReturn = false;
                        if (killAfterReturn || initialKill) WcRewards.LastResultGil = -1;
                        if (trainBox) party = 2433;
                        else foreach (var kv in MasterManager.Instance.GetList<global::Last.Data.Master.MonsterParty>())
                        {
                            var p = kv.Value;
                            if (p == null || p.Id >= 2000) continue;
                            if (new[] { p.Monster1, p.Monster2, p.Monster3, p.Monster4, p.Monster5, p.Monster6, p.Monster7, p.Monster8, p.Monster9 }.Contains(monster)) { party = p.Id; break; }
                        }
                        Check(party > 0, $"enemy_ai_each@{monster}: a party with it ({party})");
                        if (party <= 0) return true;
                        turnsAt = WcEnemyAi.Turns; countersAt = WcEnemyAi.Counters; entriesAt = WcEnemyAi.Entries; finalsAt = WcEnemyAi.Finals;
                        if (trainBox)
                        {
                            WcBattles.BuiltParty = -1;
                            bool opened = WcEvents.RunScript("sc_e_0641");
                            Check(opened, "opened the front Phantom Train trap chest");
                            if (opened) WcEvents.Running = false; // The chest script waits for the battle to finish.
                            return opened;
                        }
                        WcBattles.Queue(party);
                        return true;
                    }));
                    steps.Add((7f, () =>
                    {
                        if (party <= 0) return true;
                        var b = BattlePlugManager.Instance();
                        Check(b != null && b.IsBattle(), $"enemy_ai_each@{monster}: in battle (party {party})");
                        if (trainBox) Check(WcBattles.BuiltParty == party, $"Phantom Train chest started Presenter party {WcBattles.BuiltParty}");
                        // The encounter's HP scaling runs during battle setup. Set up the lethal hit after it.
                        if (initialKill && b != null)
                        {
                            foreach (var u in b.GetEnemyUnits())
                            {
                                if (u?.GetMonster()?.Id != 310) continue;
                                u.BattleUnitDataInfo.Parameter.CurrentHP = 1;
                                Plugin.L.LogInfo("[wc test] Presenter head exposed at 1 HP on its first appearance");
                                break;
                            }
                        }
                        Last.UI.BattleUIManager.Instance?.SetIsAuto(true);
                        if (b != null) Plugin.L.LogInfo($"[wc test] enemy_ai_each@{monster}: start: {Enemies(b)}");
                        return true;
                    }));
                    for (int k = 0; k < 11; k++)
                    {
                        int round = k;
                        steps.Add((5f, () =>
                        {
                            if (party <= 0) return true;
                            var b = BattlePlugManager.Instance();
                            var ui = Last.UI.BattleUIManager.Instance;
                            if (ui != null && !ui.IsAuto()) ui.SetIsAuto(true);
                            if (b == null || !b.IsBattle()) return true;
                            Plugin.L.LogInfo($"[wc test] enemy_ai_each@{monster}: {5 * (round + 1)} s: {Enemies(b)}");
                            if (round == 5 && (mode == 'k' || mode == 'o' || mode == 'l'))
                            {
                                // the deaths: the monster itself (k) or its partners (o), at 1 HP for the party to finish
                                foreach (var u in b.GetEnemyUnits())
                                {
                                    var ed = u?.TryCast<BattleEnemyData>();
                                    if (ed == null) continue;
                                    bool it = ed.GetMonster()?.Id == monster;
                                    if ((mode == 'o') == it) continue;
                                    var pr = ed.BattleUnitDataInfo.Parameter;
                                    if (mode == 'l') { low.Add(ed.UniqueId); pr.CurrentHP = 2000; continue; }
                                    exposed.Add(ed.UniqueId);
                                    if (pr.CurrentHP > 1) pr.CurrentHP = 1;
                                }
                                Plugin.L.LogInfo($"[wc test] enemy_ai_each@{monster}: {(mode == 'k' ? "it at 1 HP" : mode == 'l' ? "it held at 2000 HP" : "its partners at 1 HP")} " +
                                                 $"(units {string.Join(",", exposed.Concat(low))})");
                            }
                            if (round < 10) return true;
                            int t = WcEnemyAi.Turns - turnsAt;
                            Check(t > 0 || initialKill && WcEnemyAi.Finals > finalsAt, $"enemy_ai_each@{monster}: its fight's monsters took WC turns ({t}; {WcEnemyAi.Counters - countersAt} counters, " +
                                         $"{WcEnemyAi.Entries - entriesAt} entries/exits, last {WcEnemyAi.LastEntry}; {WcEnemyAi.Finals - finalsAt} deaths)");
                            if (mode == 't')
                                Check(WcEnemyAi.Entries >= entriesAt + 2 && WcEnemyAi.LastEntry.Contains(":back"),
                                      $"Presenter head withdrew and returned ({WcEnemyAi.LastEntry})");
                            if (killAfterReturn || initialKill)
                            {
                                if (killAfterReturn) Check(loweredAfterReturn, $"enemy_ai_each@{monster}: head returned with a live AI core and was exposed at 1 HP");
                                else Check(WcEnemyAi.Entries == entriesAt, "Presenter head died before withdrawing");
                                Check(WcEnemyAi.Finals > finalsAt && WcEnemyAi.LastFinal.Contains("monster 309"),
                                      $"enemy_ai_each@{monster}: head death script ran ({WcEnemyAi.Finals - finalsAt} deaths; {WcEnemyAi.LastFinal})");
                                bool foundHead = false, foundShell = false;
                                foreach (var u in b.GetEnemyUnits())
                                {
                                    var ed = u?.TryCast<BattleEnemyData>();
                                    if (ed?.GetMonster()?.Id != 310 && ed?.GetMonster()?.Id != 258) continue;
                                    if (ed.GetMonster().Id == 310) foundHead = true;
                                    if (ed.GetMonster().Id == 258) foundShell = true;
                                    var hp = ed.BattleUnitDataInfo?.Parameter;
                                    bool unable = false;
                                    if (hp?.CurrentConditionList != null)
                                        foreach (var c in hp.CurrentConditionList)
                                            if (c != null && (int)c.ConditionType == 5) unable = true;
                                    bool dead = hp != null && hp.CurrentHP == 0 && unable;
                                    Check(dead, $"enemy_ai_each@{monster}: monster {ed.GetMonster()?.Id} dead, HP {hp?.CurrentHP} ({Enemies(b)})");
                                }
                                Check(foundHead && foundShell, $"enemy_ai_each@{monster}: both Whelk monsters were found ({Enemies(b)})");
                                Check(WcRewards.LastResultGil >= 0,
                                      $"enemy_ai_each@{monster}: natural victory reached reward result before forced end (gil {WcRewards.LastResultGil})");
                            }
                            var j = b.BattleEndJugment;
                            if (j != null) { j.SetEnabled(true); j.CurrentEndJugmentType = BattleEndJugment.EndJugmentType.Normal; j.isForce = true; }
                            return true;
                        }));
                    }
                    steps.Add((8f, () =>
                    {
                        var b = BattlePlugManager.Instance();
                        if (b != null && b.IsBattle()) Plugin.L.LogInfo($"[wc test] enemy_ai_each@{monster}: still in battle 8 s after the forced end");
                        return true;
                    }));
                }
                steps.Add((1f, () => { recorder = null; return true; }));
                return steps;
            }
    }
}
