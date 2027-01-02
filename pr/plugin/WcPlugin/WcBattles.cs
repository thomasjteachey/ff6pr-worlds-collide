using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Last.Interpreter;
using Last.Management;
using PrKit;
using MasterManager = Last.Data.Master.MasterManager;
using MonsterParty = Last.Data.Master.MonsterParty;

namespace WorldsCollide.PR
{
    // WC's boss / dragon / statue shuffles (-bbs -bbr -drloc -stloc -bmbd -srp3) and random fixed
    // encounters (-fer): the seed's event battles that changed, as PR monster parties (wc_seed.py
    // battle_remap). The PR's events name their parties in the script: Encount lists up to four
    // candidates (iValues 0-3), EncountBoss one (iValues 0). Both are script commands
    // (External.Misc), so the swap happens there: the party ids are replaced for the call and put
    // back after it (the script's operands are shared by every run of that script).
    static class WcBattles
    {
        internal static string LastSwap = "";

        public static void Patch(Harmony h)
        {
            var encounters = ScriptedEncounters.Register(h, ChooseParties);
            Plugin.L.LogInfo($"[wc] battles: {encounters.Installed} of 2 encounter commands hooked");
            // the background a battle is built on (the headless monster-box test reads it)
            var create = AccessTools.Method(typeof(global::Last.Battle.InstantiateManager), "Create");
            if (create != null) h.Patch(create, postfix: new HarmonyMethod(typeof(WcBattles), nameof(Create_Postfix)));
            var bgId = AccessTools.Method(typeof(global::Last.Battle.BattleEnemyInstanceData), "GetBackgroundId");
            if (bgId != null) h.Patch(bgId, postfix: new HarmonyMethod(typeof(WcBattles), nameof(BackgroundId_Postfix)));
            var bgm = AccessTools.Method(typeof(global::Last.Battle.BattleEnemyInstanceData), "GetBgmId");
            if (bgm != null) h.Patch(bgm, postfix: new HarmonyMethod(typeof(WcBattles), nameof(BgmId_Postfix)));
            else Plugin.L.LogWarning("[wc] battles: BattleEnemyInstanceData.GetBgmId not found (swapped fights keep no field song)");
            BattleActCreation.Observe(h, ObserveAct);
        }

        // A swapped event fight keeps the field's song where the fight it replaces did (the user, 2026-12-17:
        // "floating continent airship gauntlet interrupts the song with the standard fight song"). The air
        // force's parties 176/177 have battle song 0 (the field's song goes on), as their SNES formations
        // 175/176 have battle music off; -fer puts random parties there with the battle theme (6). SNES WC
        // does the same (its random formations bring their own music flag): the user chose the song here.
        // The battle asks its BattleEnemyInstanceData for the song (GetBgmId: the party row's), and plays
        // it on the second channel, or resumes the field's for 0 (BattleController.PlayBGM: a Harmony
        // prefix there never ran, 2026-12-17 laptop runs, while GetBgmId's postfix did, once a battle).
        static bool keepSongPending;
        static float keepSongAt;
        internal static int KeptSongs;   // tests: fights that kept the field's song

        internal static int BgmOf(int party) =>
            global::Last.Data.Master.MasterManager.Instance?.GetData<global::Last.Data.Master.MonsterParty>(party)?.BattleBgmAssetId ?? -1;

        public static void BgmId_Postfix(ref int __result)
        {
            try
            {
                if (!keepSongPending) return;
                keepSongPending = false;
                if (__result == 0 || UnityEngine.Time.realtimeSinceStartup - keepSongAt > 60) return;   // not this battle's
                Plugin.L.LogInfo($"[wc] battle: keeps the field's song, as the fight it replaces did (the party's was {__result})");
                __result = 0;
                KeptSongs++;
            }
            catch (Exception e) { WcRunner.WarnOnce("keep-song", e); }
        }

        // The Cultists' Tower's magic-only status goes with the place, as on the SNES (the tower's
        // events set battle event bit $3EBB bit 0; the PR puts its SysCall in the tower parties'
        // battle script 9024). The seed gives a swapped party the tower's script where the event is
        // the tower's and the target has no script of its own, and the default where the target is a
        // tower party fought elsewhere (wc_seed.place_script). A boss with a battle script of its own
        // (Air Force, Chadarnook, Hidon...) keeps its script; for it, the status comes from here: the
        // game's own SysCall (SystemCall.Current.ZealotTowerConditionStart, which reads only the
        // battle's player units, never its MainCore: tools/decomp/zealot), as the battle is first seen
        // with its units (BattleStarted, from WcScaling.Update, where the monsters get scaled), before
        // its intro ends. (A Harmony prefix on External.Battle.WaitToBattleStart, where sc_b_2024 runs
        // it, threw at patch time in the headless test, 2026-11-12, and took the battle hooks after it.)
        const int TowerScript = 9024;
        static bool towerPending;
        static float towerPendingAt;
        internal static int TowerStarts;   // tests: how many times the status was given

        static int ScriptOf(int party) =>
            global::Last.Data.Master.MasterManager.Instance?.GetData<global::Last.Data.Master.MonsterParty>(party)?.ScriptNameId ?? -1;

        static void TowerStart()
        {
            if (!towerPending) return;
            towerPending = false;
            try
            {
                if (UnityEngine.Time.realtimeSinceStartup - towerPendingAt > 60) return;   // not this battle's
                global::Last.Interpreter.Instructions.SystemCall.Current.ZealotTowerConditionStart(new MainCore());
                TowerStarts++;
                Plugin.L.LogInfo("[wc] battle: the Cultists' Tower's magic-only status for a boss with its own battle script");
            }
            catch (Exception e) { WcRunner.WarnOnce("tower-status", e); }
        }

        internal static void Queue(int party) => PrKit.Seeds.ChestBattles.Queue(party);

        // WC's "Suplex A Train" (battle/suplex_train_check.py): Sabin's Suplex (the PR's Meteor
        // Strike, ability 134) on the Phantom Train (monster 263), wherever WC put it
        const int Suplex = 134, PhantomTrain = 263;

        static void ObserveAct(global::Last.Battle.BattleActData battleActData)
        {
            try
            {
                if (WcTestState.Running) RecordAct(battleActData);
                if (!Active() || battleActData?.abilityList == null || battleActData.abilityList.Count == 0) return;
                int ability = battleActData.abilityList[0]?.Id ?? 0;
                // -lel: a lore an enemy uses (Lore abilities 140-163) is learned after the battle
                if (ability >= 140 && ability <= 163 && battleActData.AttackUnitData?.TryCast<global::BattlePlayerData>() == null)
                    PrKit.Ff6.SnesRages.SeenLore(ability);
                if (ability != Suplex) return;
                var b = global::Last.Battle.BattlePlugManager.Instance();
                var enemies = b?.GetEnemyUnits();
                if (enemies != null && enemies.Any(e => e?.GetMonster()?.Id == PhantomTrain)) WcTrack.SetQuest("Suplex A Train");
            }
            catch (Exception e) { WcRunner.WarnOnce("suplex", e); }
        }

        // tests: every act built in a battle (attacker's character status, command, targets: e for a
        // monster, c<status> for a character)
        internal static readonly List<(int Who, int Command, string Targets)> Acts = new List<(int, int, string)>();

        static void RecordAct(global::Last.Battle.BattleActData act)
        {
            try
            {
                int who = act?.AttackUnitData?.GetOwnedCharacterData()?.characterStatusId ?? -1;
                var parts = new List<string>();
                var targets = act?.TargetUnitDatas;
                for (int i = 0; targets != null && i < targets.Length; i++)
                {
                    var t = targets[i];
                    if (t == null) continue;
                    var owned = t.TryCast<global::Last.Battle.BattleEnemyData>() != null ? null : t.GetOwnedCharacterData();
                    parts.Add(owned != null ? "c" + owned.characterStatusId : "e");
                }
                Acts.Add((who, act?.Command?.Id ?? 0, string.Join(" ", parts)));
            }
            catch (Exception) { }
        }

        // the replacement for a vanilla party, or the party itself. Several candidates: one picked
        // by the seed and the party (the same each time in a seed, as WC keeps fixed encounters)
        internal static int Map(int party)
        {
            var s = WcSeeds.Active;
            if (s == null || s.Battles.Count == 0 || !s.Battles.TryGetValue(party, out var to) || to.Length == 0) return party;
            int h = party * 31;
            foreach (var c in s.SeedText ?? "") h = h * 33 + c;
            int first = (h & 0x7fffffff) % to.Length;
            var master = MasterManager.Instance;
            // Older seeds can point at a SNES formation with no PR party (WC issue #68).
            for (int i = 0; i < to.Length; i++)
            {
                int candidate = to[(first + i) % to.Length];
                if (candidate > 0 && master?.GetData<MonsterParty>(candidate) != null) return candidate;
            }
            return party;
        }

        static bool Active() => Plugin.WcMode && WcSeeds.Active != null &&
                                WcEvents.Flag(DataStorage.Category.kScenarioFlag4, WcEvents.WcGameFlag) == 1;

        // the event battle about to start: the party it fights -> the party the script named (WC's
        // battle quests count the event's battle, whatever WC put there); set by the next battle
        static readonly Dictionary<int, int> pending = new Dictionary<int, int>();
        internal static int CurrentOriginal = -1;

        // a battle starts (WcScaling sees it): its party (events leave the battle's MonsterParty
        // unset: then the event's candidate whose line-up holds the monsters on screen), and the
        // script's party it came from
        internal static int BattleStarted(global::Last.Battle.BattlePlugManager battle)
        {
            int party = battle?.MonsterParty?.Id ?? -1;
            if (party < 0 && pending.Count > 0)
            {
                var ids = battle?.GetEnemyUnits()?.Select(e => e?.GetMonster()?.Id ?? 0).Where(i => i > 0).ToList() ?? new List<int>();
                foreach (var cand in pending.Keys)
                {
                    var members = Members(cand);
                    if (ids.Count > 0 && ids.GroupBy(i => i).All(g => members.Count(m => m == g.Key) >= g.Count())) { party = cand; break; }
                }
                if (party < 0 && pending.Keys.Count == 1) party = pending.Keys.First();
            }
            CurrentOriginal = party >= 0 && pending.TryGetValue(party, out var o) ? o : -1;
            pending.Clear();
            TowerStart();
            return party;
        }

        internal static List<int> Members(int party)
        {
            var list = new List<int>();
            var row = global::Last.Data.Master.MasterManager.Instance?.GetData<global::Last.Data.Master.MonsterParty>(party);
            if (row == null) return list;
            for (int k = 1; k <= 9; k++)
                if (typeof(global::Last.Data.Master.MonsterParty).GetProperty("Monster" + k)?.GetValue(row) is int m && m > 0) list.Add(m);
            return list;
        }

        internal static int BuiltParty = -1, BuiltBackground = -1, PartyBackground = -1;

        public static void Create_Postfix(int __0, int __1)
        {
            BuiltParty = __0;
            BuiltBackground = __1;
        }

        // a battle built with background 0 (a script's Encount) takes its party's: this
        public static void BackgroundId_Postfix(int __result) => PartyBackground = __result;

        static (int[] Parties, Action Completed)? ChooseParties(bool _, IReadOnlyList<int> parties)
        {
            towerPending = false;
            keepSongPending = false;
            if (!Active() || PrKit.Seeds.ChestBattles.Starting) return null;
            // a monster-in-a-box: the port gave its script the seed's battle (port_chests), which
            // the remap (by party) could only make wrong
            var script = global::Last.Interpreter.Integrator.Instance?.scriptName;
            if (script != null && WcSeeds.Active.Boxes.Contains(script)) return null;
            var mapped = new int[parties.Count];
            var origins = new Dictionary<int, int>();
            bool needsTower = false;
            // some of an event's like fights have a pack of their own in WC (six of the burning house's flames)
            int[] own = null;
            if (script != null && parties.Count > 1) WcSeeds.Active.OwnBattles.TryGetValue((script, parties[0], parties[1]), out own);
            // the script's parties all keep the field's song and one was swapped: the fight keeps it too
            bool originalsKeepSong = true, swapped = false;
            var log = new List<string>();
            for (int k = 0; k < parties.Count; k++)
            {
                int party = parties[k];
                mapped[k] = party;
                if (party <= 0) continue;
                if (BgmOf(party) != 0) originalsKeepSong = false;
                int to = own?.Length > 0 ? own[k % own.Length] : Map(party);
                mapped[k] = to;
                origins[to] = party;
                if (to == party) continue;
                swapped = true;
                if (ScriptOf(party) == TowerScript && ScriptOf(to) != TowerScript)
                    needsTower = true;
                log.Add($"{party} -> {to}");
            }
            return (mapped, () =>
            {
                pending.Clear();
                foreach (var (replacement, original) in origins) pending[replacement] = original;
                towerPending = needsTower;
                if (needsTower) towerPendingAt = UnityEngine.Time.realtimeSinceStartup;
                keepSongPending = swapped && originalsKeepSong;
                if (keepSongPending) keepSongAt = UnityEngine.Time.realtimeSinceStartup;
                if (log.Count > 0)
                {
                    LastSwap = string.Join(", ", log);
                    Plugin.L.LogInfo($"[wc] battle: party {LastSwap}");
                }
            });
        }
    }
}
