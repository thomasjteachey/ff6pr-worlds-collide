using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Last.Data.Master;
using Last.Data.User;
using Last.Interpreter;
using Last.Management;
using PrKit.Ff6;
using SysCall = Last.Interpreter.Instructions.SystemCall.Current;

namespace WorldsCollide.PR
{
    // In WC a recruit keeps the seed's start level, or WcRecruits applies the seed's average after joining.
    // Returning to the roster keeps the character's current level.
    static class WcJoinLevels
    {
        internal static bool Snes = true;   // Plugin.cs: config [Rules] JoinLevels
        internal static string LastJoin = "";

        public static void Patch(Harmony h)
        {
            SnesRecruitLevels.Apply(h, ChooseLevel);
            Plugin.L.LogInfo($"[wc] join levels: {(Snes ? "SNES (the PR's join averaging off in WC games)" : "the PR's")}");
        }

        static bool WcGame() => Plugin.WcMode && WcEvents.Flag(DataStorage.Category.kScenarioFlag4, WcEvents.WcGameFlag) == 1;

        static int? ChooseLevel(RecruitLevelContext join)
        {
            int id = join.CharacterId;
            if (!Snes || !WcGame() || id < 1 || id > 14) return null;
            LastJoin = $"character {id} {(join.FirstJoin ? "first join" : "rejoin")}: level {Level(id)} kept " +
                       $"(the PR would raise it to {join.NativeTarget})";
            Plugin.L.LogInfo("[wc] join levels: " + LastJoin);
            return 0;
        }

        static int Level(int id) => SnesRecruitLevels.Find(id)?.Parameter?.ConfirmedLevel() ?? 0;

        // WcTest (check=snes_rules): the game's own JoinCharacter. A recruited character rejoining the roster keeps
        // its level (the others raised well past it first, so the PR's averaging would show); a first join without
        // -sal keeps the seed's start level. Changes the roster and levels for this run only (test runs never save).
        internal static string SelfTest()
        {
            var udm = UserDataManager.Instance();
            var seed = WcSeeds.Active;
            if (udm == null || seed == null || !WcGame()) return "join levels: no WC game loaded";
            var lines = new List<string>();
            bool ok = true;
            void Check(bool pass, string line) { ok &= pass; lines.Add((pass ? "ok: " : "FAILED: ") + line); }
            string flags = seed.Flags;
            try
            {
                var roster = new List<OwnedCharacterData>();
                foreach (var o in udm.GetOwnedCharactersClone(false))
                    if (o != null && o.characterStatusId >= 1 && o.characterStatusId <= 14 && o.Parameter != null && WcEvents.IsRecruited(o.characterStatusId))
                        roster.Add(o);
                if (roster.Count < 2) return $"join levels: need two recruited characters in the roster (have {roster.Count})";
                var rejoiner = roster.OrderBy(o => o.Parameter.ConfirmedLevel()).First();
                int id = rejoiner.characterStatusId, before = rejoiner.Parameter.ConfirmedLevel();
                // the others raised past it (the live data: OwnedCharacterList, not the clones)
                foreach (var c in udm.OwnedCharacterList)
                    if (c != null && c.characterStatusId != id && roster.Any(r => r.characterStatusId == c.characterStatusId) &&
                        c.Parameter.ConfirmedLevel() < before + 10)
                        WcRecruits.RaiseTo(c, Math.Min(99, before + 10));
                SysCall.SecedeCharacter(id, false);
                LastJoin = "";
                SysCall.JoinCharacter(id, -1, (Last.Defaine.User.CorpsId)1, false, false, false);
                bool back = SnesRecruitLevels.Find(id, false) != null;
                Check(back && Level(id) == before && Snes,
                      $"rejoin: character {id} level {before} -> {Level(id)} (WC keeps it){(back ? "" : " NOT back in the roster")}; {LastJoin}");

                // a first join without -sal: the seed's start level
                int newcomer = Enumerable.Range(1, 14).FirstOrDefault(n => !WcEvents.IsRecruited(n) && SnesRecruitLevels.Find(n, false) == null);
                if (newcomer > 0)
                {
                    seed.Flags = string.Join(" ", flags.Split(' ').Where(f => f != "-sal"));
                    int start = MasterManager.Instance.GetData<CharacterStatus>(newcomer)?.Lv ?? 0;
                    LastJoin = "";
                    WcEvents.Join(newcomer);
                    Check(Level(newcomer) == start,
                          $"first join without -sal: character {newcomer} at level {Level(newcomer)}, the seed's start level {start}; {LastJoin}");
                }
                else lines.Add("skipped the first join: everyone is recruited");
            }
            catch (Exception e) { ok = false; lines.Add("FAILED: " + e.GetType().Name + ": " + e.Message); }
            finally { seed.Flags = flags; }
            return $"join levels: self-test {(ok ? "ok" : "FAILED")}; " + string.Join("; ", lines);
        }
    }
}
