using System;
using System.Collections.Generic;
using System.Linq;
using Last.Battle;
using Last.Interpreter;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static bool StartRecruitmentCheck(string script, string check)
        {
            bool started = WcEvents.RunScript(script);
            Check(started, $"{check}: started {script}");
            WcEvents.Running = false;  // Let the test observe the scene before its field script exits.
            return started;
        }

        static List<(float, Func<bool>)> Plan_esper_mountain_entry()
        {
            const int Relm = 9, EsperMountain = 425, UltrosEncounter = 476;
            var original = new List<int>();
            int waits = 0;
            Func<bool> checkBattle = null;
            checkBattle = () =>
            {
                var battle = BattlePlugManager.Instance();
                var players = battle != null && battle.IsBattle()
                    ? battle.GetPlayerUnits()?.ToArray().Where(p => p != null)
                        .Select(p => p.ownedCharacterData?.characterStatusId ?? -1).ToList()
                    : null;
                if ((players == null || players.Count == 0 || WcBattles.CurrentOriginal < 0) && ++waits < 35)
                {
                    plan.Insert(0, (1f, checkBattle));
                    return true;
                }
                Check(WcBattles.CurrentOriginal == UltrosEncounter && players != null,
                      $"esper_mountain_entry: encounter {WcBattles.CurrentOriginal} started");
                var active = PartyIds();
                Check(players != null && players.OrderBy(id => id).SequenceEqual(original.OrderBy(id => id)) && active.SequenceEqual(original),
                      $"esper_mountain_entry: kept the party [{string.Join(" ", original)}], battle [{string.Join(" ", players ?? new List<int>())}], active [{string.Join(" ", active)}]");
                return false;
            };
            return new List<(float, Func<bool>)>
            {
                (0f, () =>
                {
                    original = PartyIds();
                    Check(original.Contains(Relm), $"esper_mountain_entry: Relm starts in [{string.Join(" ", original)}]");
                    return WcEvents.GotoMap(EsperMountain, 1);
                }),
                (6f, () => StartRecruitmentCheck("sc_e_0547", "esper_mountain_entry")),
                (1f, checkBattle),
            };
        }

        static List<(float, Func<bool>)> Plan_fanatics_tower_mog()
        {
            const int Mog = 11, Umaro = 14, Tower = 476, FollowerCheck = 32;
            var original = new List<int>();
            int waits = 0, picks = 0;
            Func<bool> checkReward = null;
            checkReward = () =>
            {
                if ((Fl(DataStorage.Category.kScenarioFlag4, FollowerCheck) != 1 || WcEvents.EventBusy()) && ++waits < 25)
                {
                    plan.Insert(0, (1f, checkReward));
                    return true;
                }
                Check(Said("WC_REWARD") && !WcEvents.RewardScreenBlack,
                      "fanatics_tower_mog: reward message opened with the field visible");
                Check(WcEvents.PartyPicks == picks + 1 && WcEvents.PickMogSelectable &&
                      WcEvents.PickOpenedOn?.SequenceEqual(original) == true && PartyIds().FirstOrDefault() == Mog,
                      "fanatics_tower_mog: party picker opened on the full party and could swap in Mog");
                Check(Fl(DataStorage.Category.kScenarioFlag4, FollowerCheck) == 1 &&
                      Fl(DataStorage.Category.kScenarioFlag2, 136) == 1 && !WcEvents.EventBusy() && !ScreenBlack().Item1,
                      "fanatics_tower_mog: follower check completed and the field returned");
                string follower = Shown(33), otherNpc = Shown(15);
                Check((follower is "h" or "-") && otherNpc == "+",
                      $"fanatics_tower_mog: the follower is gone and the other NPC is back ({follower}, {otherNpc})");
                return false;
            };
            return new List<(float, Func<bool>)>
            {
                (0f, () =>
                {
                    original = PartyIds();
                    Check(original.SequenceEqual(new[] { 8, 9, 3, 5 }), $"fanatics_tower_mog: reported starting party [{string.Join(" ", original)}]");
                    WcEvents.Join(Umaro);
                    Check(OwnedChar(Umaro) != null && PartyIds().SequenceEqual(original), "fanatics_tower_mog: Umaro is in reserve");
                    WcSeeds.Active.Checks["fanatics_tower"].Rewards[0] = ("character", Mog);
                    SetFl(DataStorage.Category.kScenarioFlag2, 97, 1);    // World of Ruin
                    SetFl(DataStorage.Category.kScenarioFlag2, 168, 1);   // MagiMaster defeated
                    picks = WcEvents.PartyPicks;
                    return WcEvents.GotoMap(Tower, 1);
                }),
                (6f, () => StartRecruitmentCheck("sc_e_0776", "fanatics_tower_mog")),
                (1f, checkReward),
            };
        }
    }
}
