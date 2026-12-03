// The bushido_charge check: how long each Bushido technique charges in a WC seed, against SNES WC's.
using System;
using System.Collections.Generic;
using System.Linq;
using PrKit;
using Last.Battle;
using Last.Data.Master;
using Last.Data.User;
using Last.Management;
using UnityEngine;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        // Players (2026-12-03): "swdtek 7 though is much slower" than SNES WC with -fst. The PR's Bushido is
        // picked from a list and then charges as the act's chant (BattleProgressATBFF6.GetChantingTime:
        // for a Bushido command, ability_wait x 20 / (20 x the battle speed) = ability_wait seconds, no
        // Agility, Haste or Slow term; decompiled tools/decomp/battle). The SNES's gauge
        // (C1/7D87 mask, -fst: 0) reaches technique N after (N - 1) x 32 frame-counter steps, then the act
        // waits its command's $10 (C2/067B, SnesAtbRules.WaitSeconds); the fix: WcSwdTech. Here: test battle 7, Active mode,
        // the battle speed at its default (x1), the monsters stopped; the first party member's ATB is
        // filled, each technique queued through the ATB's own input (BattleProgressATB.SetActData) and timed
        // from the queue to the act leaving the chant list, in game time. Logs the master's ability_wait
        // (the seed's), the chant the game gave, and the SNES's time for it.
        static List<(float, Func<bool>)> Plan_bushido_charge(string name)
        {
            const double Fps = 60.0988;
            // SNES WC -fst, tools/snes_swdtech_charge.py (2026-12-03): frames from SwdTech chosen to the wait set
            // per technique (the gauge opens in 16, a step a frame, technique N at 32 (N - 1), the pick +2)
            int[] SnesGauge = { 18, 49, 81, 113, 145, 177, 209, 241 };
            int savedMode = -1, savedSpeed = -1, tech = 0, phase = 0;
            float tSet = 0, tLeft = 0, chant = -1, settle = 0;
            BattlePlayerData hero = null;
            BattleActData act = null;
            var rows = new List<string>();
            var ownRows = new List<string>();
            var gameRows = new List<string>();
            int pass = 0;                                   // 0: the game's own chant (SnesAtb's waits off), 1: as 0.6.31 shipped, 2: WcSwdTech
            var measured = new double[8];
            var snes = new double[8];
            bool Has(BattleUnitData u, int type) => u?.BattleUnitDataInfo?.Parameter?.CurrentConditionList?.ToArray().Any(c => c != null && c.ConditionType == type) ?? false;
            BattleProgressATB Atb() => BattlePlugManager.Instance()?.BattleProgress?.TryCast<BattleProgressATB>();
            void Hold()
            {
                var battle = BattlePlugManager.Instance();
                var foes = battle?.GetEnemyUnits();
                if (foes != null)
                    foreach (var e in foes)
                    {
                        if (e == null) continue;
                        if (!Has(e, 17)) BattleUtility.AddCondition(e, (Last.Defaine.ConditionType)17);   // Stop
                        var ep = e.BattleUnitDataInfo?.Parameter;
                        if (ep != null && ep.CurrentHP > 0 && ep.BaseMaxHp < 30000) ep.BaseMaxHp = 30000;
                        if (ep != null && ep.CurrentHP > 0 && ep.CurrentHP < ep.ConfirmedMaxHp()) ep.CurrentHP = ep.ConfirmedMaxHp();
                    }
                var hp = hero?.BattleUnitDataInfo?.Parameter;
                if (hp != null && hp.CurrentHP < hp.ConfirmedMaxHp()) hp.CurrentHP = hp.ConfirmedMaxHp();
            }
            float ChantOf(BattleUnitData u)
            {
                var list = Atb()?.chantingInfo;
                if (list == null || u == null) return -1;
                for (int i = 0; i < list.Count; i++)
                    if (list[i]?.actData?.AttackUnitData != null && list[i].actData.AttackUnitData.Pointer == u.Pointer) return list[i].time;
                return -1;
            }
            bool Step()
            {
                var battle = BattlePlugManager.Instance();
                var atb = Atb();
                if (battle == null || !battle.IsBattle() || atb == null) { Check(false, "bushido_charge: the battle ended early"); return false; }
                Hold();
                float now = Time.time;
                if (phase == 0)                                   // fill the gauge, then queue technique `tech`
                {
                    if (now < settle) return true;
                    if (atb.IsChantTimeActDataByUnit(hero) && now < settle + 10f) return true;   // the last act still going
                    if (atb.GetAtbGaugeByUnitData(hero) < 100f) { atb.ChangeATBGaugeByUnitData(hero, 100f); settle = now + 0.3f; return true; }
                    var enemy = battle.GetEnemyUnits()?.ToArray().FirstOrDefault(e => e != null && e.BattleUnitDataInfo?.Parameter?.CurrentHP > 0);
                    var cmd = Master.Get<Command>(12);
                    var ab = Master.Get<Ability>(124 + tech);
                    WcSwdTech.Enabled = pass == 2;
                    SnesAtb.CommandWaits = pass != 0;
                    if (enemy == null || cmd == null || ab == null) { Check(false, $"bushido_charge: monster {enemy != null}, command 12 {cmd != null}, ability {124 + tech} {ab != null}"); return false; }
                    var abilities = new Il2CppSystem.Collections.Generic.List<Ability>();
                    abilities.Add(ab);
                    var targets = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<BattleUnitData>(1);
                    targets[0] = enemy;
                    act = new BattleActData(hero, targets, cmd, abilities, BattleActData.ActType.Normal,
                        BattleActData.TargetType.SingleEnemy, BattleActData.ArmType.Right, (BattleActData.ActAbilityType)0, 1, false);
                    atb.SetActData(act);
                    tSet = now;
                    chant = -1;
                    phase = 1;
                    return true;
                }
                if (phase == 1)                                   // charging: the chant's start value, then its end
                {
                    float c = ChantOf(hero);
                    if (c >= 0)
                    {
                        if (chant < 0 || c > chant) chant = c;
                        // the chant is set: Oblivion (Cleave, instant death) acts as Fang instead, so the
                        // passes don't run out of monsters (the time measured is the chant's)
                        if (tech == 7 && act?.abilityList != null && act.abilityList.Count > 0 && act.abilityList[0]?.Id == 131)
                            act.abilityList[0] = Master.Get<Ability>(124);
                        return true;
                    }
                    if (chant < 0 && now - tSet < 1f) return true;   // not in the list yet (or no chant at all)
                    tLeft = now;
                    phase = 2;
                    return true;
                }
                // phase 2: the act played out (the gauge reset), then the next technique
                if (atb.GetAtbGaugeByUnitData(hero) >= 100f && now - tLeft < 10f) return true;
                var p = hero.BattleUnitDataInfo.Parameter;
                int agi = p.ConfirmedAgility();
                int wait = Master.Get<Ability>(124 + tech)?.AbilityWait ?? -1;
                measured[tech] = tLeft - tSet;
                snes[tech] = SnesGauge[tech] / Fps + SnesAtbRules.WaitSeconds(16, agi, false, 0, false, false);
                (pass == 0 ? gameRows : pass == 1 ? ownRows : rows).Add($"{tech + 1}:{measured[tech]:0.00}s (ability_wait {wait}, chant {chant:0.00}; SNES -fst {snes[tech]:0.00})");
                Plugin.L.LogInfo($"[wc test] bushido_charge{(pass == 0 ? " (the game's own chant)" : pass == 1 ? " (WcSwdTech off)" : "")}: technique {tech + 1} (ability {124 + tech}) charged {measured[tech]:0.00} s of game time; ability_wait {wait}, the chant given {chant:0.00}; SNES WC -fst {snes[tech]:0.00} s (Speed {agi})");
                tech++;
                phase = 0;
                settle = now + 0.5f;
                if (tech < 8) return true;
                if (pass < 2)
                {
                    Plugin.L.LogInfo(pass == 0
                        ? $"[wc test] bushido_charge: the game's own chant (SnesAtb's command waits off): {string.Join("; ", gameRows)}"
                        : $"[wc test] bushido_charge: without WcSwdTech (the kit's SnesAtb wait only): {string.Join("; ", ownRows)}");
                    pass++;
                    tech = 0;
                    return true;
                }
                WcSwdTech.Enabled = true;
                SnesAtb.CommandWaits = true;
                bool ok = Enumerable.Range(0, 8).All(i => Math.Abs(measured[i] - snes[i]) < 0.15);
                Check(ok, $"bushido_charge: each technique's charge = SNES WC's with -fst (Speed {agi}): {string.Join("; ", rows)}");
                var cfg = UserDataManager.Instance()?.Config;
                if (cfg != null && savedMode >= 0) cfg.BattleModeIndex = savedMode;
                if (cfg != null && savedSpeed >= 0) cfg.BattleSpeed = savedSpeed;
                return false;
            }
            var steps = new List<(float, Func<bool>)>
            {
                (0, () => { WcBattles.Queue(7); Plugin.L.LogInfo("[wc test] bushido_charge: party 7 queued"); return true; }),
                (8, () =>
                {
                    var battle = BattlePlugManager.Instance();
                    var cfg = UserDataManager.Instance()?.Config;
                    hero = battle?.GetPlayerUnits()?.ToArray().FirstOrDefault(u => u != null);
                    if (battle == null || !battle.IsBattle() || cfg == null || hero == null || Atb() == null)
                    { Check(false, "bushido_charge: a battle with a party member"); return false; }
                    Check(WcSeeds.Active?.Flags?.Split(' ').Contains("-fst") ?? false, $"bushido_charge: the seed has -fst");
                    savedMode = cfg.BattleModeIndex; savedSpeed = cfg.BattleSpeed;
                    cfg.BattleModeIndex = 0;                      // Active
                    cfg.BattleSpeed = 2;                          // x1 (GetBattleSpeedByConfigValue)
                    Hold();
                    Plugin.L.LogInfo("[wc test] bushido_charge: ability_wait 124-131 = " +
                                     string.Join(",", Enumerable.Range(124, 8).Select(i => Master.Get<Ability>(i)?.AbilityWait ?? -1)) +
                                     $"; character {hero.ownedCharacterData?.characterStatusId}, Speed {hero.BattleUnitDataInfo?.Parameter?.ConfirmedAgility()}");
                    return true;
                }),
            };
            for (int i = 0; i < 30000; i++) steps.Add((0.05f, Step));
            steps.Add((0, () => { Check(false, "bushido_charge: didn't finish"); return false; }));
            return steps;
        }
    }
}
