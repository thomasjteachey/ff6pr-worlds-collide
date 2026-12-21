// A player's MC seed report (2026-12-02, Discord): the reproductions, one check each.
//   banon_path      Narshe's snowfield before Kefka at Narshe: past Banon to the cliffs' path (Lone Wolf)
//   lone_wolf_chase Narshe's cliffs: the Lone Wolf chase starts only with Mog recruited (WC's gate)
//   lone_wolf_mog_first Narshe's cliffs: Mog talked to first clears the cliff (2026-12-17 softlock)
//   narshe_parties  Kefka at Narshe: WC's two parties, and WC's "find another ally" with one recruit
//   fc_kohlingen_wob / fc_kohlingen_wor   Figaro Castle on the Kohlingen side: out, then back in
//   kt_skip_go      Kefka's Tower skip taken: from the formation to the final room
using System;
using System.Collections.Generic;
using System.Linq;
using Last.Data.User;
using Last.Interpreter;
using Last.Management;
using UnityEngine;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static Vector3? EntityCell(int id)
        {
            try
            {
                var fc = Field();
                var e = fc?.GetFieldEntity(id);
                if (e == null) return null;
                var c = fc.ConvertWorldPositionToCellPosition(e.transform.position);
                return new Vector3(Mathf.Round(c.x), Mathf.Round(c.y), c.z);
            }
            catch (Exception) { return null; }
        }

        static string ScriptState()
        {
            var integ = Integrator.Instance;
            string at;
            try { at = $"{WcEvents.PlayerCell()}"; } catch (Exception) { at = "?"; }
            return $"map {UserDataManager.Instance()?.CurrentMapId} at {at}, script '{integ?.scriptName}' " +
                   $"(working {integ?.working}, main {integ?.IsMainCoreAlive()}, reserved {integ?.ExistsReserveScript()})";
        }

        // Banon (entity 23) stood in front of the one-tile path north (the user's tester: "you cant get
        // by the guy for k@n to do it first"): from the path's top (point 2), walk south past him
        static List<(float, Func<bool>)> Plan_banon_path(string name)
        {
            const int Snowfield = 19, Banon = 23;
            Vector3? start = null, banon = null;
            return new List<(float, Func<bool>)>
            {
                (0f, () => { Check(WcEvents.GotoMap(Snowfield, 2), "banon_path: warp to the snowfield's north end (map 19 point 2)"); return true; }),
                (8f, () =>
                {
                    start = WcEvents.PlayerCell();
                    banon = EntityCell(Banon);
                    Plugin.L.LogInfo($"[wc test] banon_path: player {start}, Banon {banon} ({Shown(Banon)}), {ScriptState()}");
                    Walk(0, -1, 5);
                    return true;
                }),
                (6f, () =>
                {
                    var end = WcEvents.PlayerCell();
                    bool past = start.HasValue && end.HasValue && banon.HasValue &&
                                Mathf.Abs(end.Value.y - start.Value.y) > Mathf.Abs(banon.Value.y - start.Value.y);
                    Check(Shown(Banon) == "+" && past,
                          $"banon_path: walked south from {start} to {end}, Banon at {banon} ({Shown(Banon)}): {(past ? "past him" : "blocked")}");
                    return false;
                }),
            };
        }

        // The Lone Wolf chase on Narshe's cliffs (map 20): WC gates the chase itself on Mog (no Mog: no
        // thief, ScenarioFlag1 213 stays 0); with Mog the chase starts (213 = 1)
        static List<(float, Func<bool>)> Plan_lone_wolf_chase(string name)
        {
            const int Cliffs = 20, Mog = 11;
            int F1(int i) => Fl(DataStorage.Category.kScenarioFlag1, i);
            return new List<(float, Func<bool>)>
            {
                (0f, () => { Check(WcEvents.GotoMap(Cliffs, 1), "lone_wolf_chase: warp to Narshe's cliffs (map 20)"); return true; }),
                (8f, () =>
                {
                    SetFl(DataStorage.Category.kScenarioFlag4, WcEvents.Recruited + Mog, 0);
                    Plugin.L.LogInfo($"[wc test] lone_wolf_chase: SF1 212 {F1(212)} 213 {F1(213)}, Mog recruited 0, {ScriptState()}");
                    return true;
                }),
                (0f, RunWith("sc_e_0436", "lone_wolf_chase (no Mog)")),
                (6f, () =>
                {
                    Check(F1(213) == 0, $"lone_wolf_chase: no Mog, no chase (SF1 213 {F1(213)})");
                    SetFl(DataStorage.Category.kScenarioFlag4, WcEvents.Recruited + Mog, 1);
                    return true;
                }),
                (0f, RunWith("sc_e_0436", "lone_wolf_chase (Mog)")),
                (10f, () =>
                {
                    Check(F1(213) == 1, $"lone_wolf_chase: with Mog the chase starts (SF1 213 {F1(213)}), {ScriptState()}");
                    return false;
                }),
            };
        }

        // The Lone Wolf's cliff (map 20) with Mog talked to first (the user's playtest, 2026-12-17: "if i
        // talk to mog first, lone wolf doesn't fall down and i can't leave"): the reward, then the Lone
        // Wolf (33), Mog (32), both talk triggers (27, 28) and the push-back step trigger (34) gone
        static List<(float, Func<bool>)> Plan_lone_wolf_mog_first(string name)
        {
            const int Cliffs = 20, Mog = 11, LoneWolfCheck = 21, LoneWolf2Check = 22;
            int F1(int i) => Fl(DataStorage.Category.kScenarioFlag1, i);
            var s1 = DataStorage.Category.kScenarioFlag1;
            var s4 = DataStorage.Category.kScenarioFlag4;
            return new List<(float, Func<bool>)>
            {
                (0f, () =>
                {
                    // the two hanging at the cliff's edge (sc_e_0437 seen): the map places ev_e_0438
                    foreach (var (f, v) in new[] { (212, 1), (213, 1), (214, 1), (215, 0), (216, 0) }) SetFl(s1, f, v);
                    SetFl(s4, WcEvents.Recruited + Mog, 1);
                    SetFl(s4, LoneWolfCheck, 0);
                    SetFl(s4, LoneWolf2Check, 0);
                    Check(WcEvents.GotoMap(Cliffs, 1), "lone_wolf_mog_first: warp to Narshe's cliffs (map 20)");
                    return true;
                }),
                (8f, () =>
                {
                    Plugin.L.LogInfo($"[wc test] lone_wolf_mog_first: before: entities 32 33 27 28 34 {ShownAll(32, 33, 27, 28, 34)}, {ScriptState()}");
                    Check(Shown(34) == "+", $"lone_wolf_mog_first: the push-back trigger is placed ({Shown(34)})");
                    return true;
                }),
                (0f, RunWith("sc_e_0438", "lone_wolf_mog_first")),
                (12f, () =>
                {
                    string after = ShownAll(32, 33, 27, 28, 34);
                    Check(Said("WC_REWARD") && Fl(s4, LoneWolfCheck) == 1 && F1(215) == 1,
                          $"lone_wolf_mog_first: the reward (check {Fl(s4, LoneWolfCheck)}, SF1 215 {F1(215)}); lines {Lines()}");
                    Check(!after.Contains("+"), $"lone_wolf_mog_first: Mog, the Lone Wolf, their triggers and the push-back gone ({after}), {ScriptState()}");
                    Check(!WcEvents.EventBusy(), $"lone_wolf_mog_first: the scene ended ({ScriptState()})");
                    return false;
                }),
            };
        }

        // Kefka at Narshe: one recruit -> "Hurry! Find another ally!", nothing else; then with the
        // seed's party: no tutorial, two parties, and repeated swaps on the snowfield
        static List<(float, Func<bool>)> Plan_narshe_parties(string name)
        {
            const int Snowfield = 19;
            var kept = new Dictionary<int, int>();
            int F1(int i) => Fl(DataStorage.Category.kScenarioFlag1, i);
            int F3(int i) => Fl(DataStorage.Category.kScenarioFlag3, i);
            var steps = new List<(float, Func<bool>)>
            {
                (0f, () => { Check(WcEvents.GotoMap(Snowfield, 2), "narshe_parties: warp to the snowfield (map 19)"); return true; }),
                (8f, () =>
                {
                    // one recruit only (the first recruited keeps the bit)
                    bool first = true;
                    for (int id = 1; id <= 14; id++)
                    {
                        kept[id] = Fl(DataStorage.Category.kScenarioFlag4, WcEvents.Recruited + id);
                        if (kept[id] == 1) { if (!first) SetFl(DataStorage.Category.kScenarioFlag4, WcEvents.Recruited + id, 0); first = false; }
                    }
                    return true;
                }),
                (0f, RunWith("sc_e_0256", "narshe_parties (one recruit)", 0)),
                (5f, () =>
                {
                    Check(Said("WC_NARSHE_ALLY") && !Said("E0256_00_019_a_01") && (UserDataManager.Instance()?.CurrentMapId ?? -1) == Snowfield,
                          $"narshe_parties: one recruit: WC's line, no battle ({OnMap()}); lines {Lines()}");
                    foreach (var kv in kept) SetFl(DataStorage.Category.kScenarioFlag4, WcEvents.Recruited + kv.Key, kv.Value);
                    WcEvents.PartiesOrganized = 0;
                    return true;
                }),
                (2f, RunWith("sc_e_0256", "narshe_parties", 0)),   // "Are you ready?": yes (no tutorial question after)
            };
            for (int k = 0; k < 30; k++)
            {
                bool last = k == 29;
                steps.Add((2f, () =>
                {
                    Plugin.L.LogInfo($"[wc test] narshe_parties: {ScriptState()}, parties asked {WcEvents.PartiesOrganized}, SF1 137 {F1(137)}, SF3 41 {F3(41)}");
                    bool setUp = F1(137) == 1 && F3(41) == 1 && (UserDataManager.Instance()?.CurrentMapId ?? -1) == Snowfield && !WcEvents.EventBusy();
                    if (!setUp && !last) return true;
                    var corps = UserDataManager.Instance()?.corpsList;
                    var ids = new List<string>();
                    for (int i = 0; corps != null && i < corps.Count; i++) ids.Add($"{corps[i].CharacterId}:{(int)corps[i].Id}");
                    Check(!Said("E0256_01_999_a_01") && !Said("E0256_01_999_a_03"), $"narshe_parties: no battle tutorial; lines {Lines()}");
                    Check(WcEvents.PartiesOrganized == 2, $"narshe_parties: the formation asked for {WcEvents.PartiesOrganized} parties (want 2); corps [{string.Join(" ", ids)}]");
                    Check(setUp, $"narshe_parties: the battle set up on the snowfield (SF1 137 {F1(137)}, SF3 41 {F3(41)}; {ScriptState()})");
                    if (setUp)
                        plan.InsertRange(0, NarshePartySwaps(PartyIds()));
                    return setUp;
                }));
            }
            return steps;
        }

        static IEnumerable<(float, Func<bool>)> NarshePartySwaps(List<int> firstParty)
        {
            List<int> secondParty = null;
            // The field's resident script runs the same switch as the player's party-switch input.
            for (int swap = 1; swap <= 3; swap++)
            {
                int number = swap;
                yield return (0f, RunWith("sc_sht_corps", $"narshe_parties: swap {number}"));
                yield return (3f, () =>
                {
                    var party = PartyIds();
                    int active = Fl(DataStorage.Category.kScenarioVariable, 4);
                    bool expected = number == 1 ? !party.SequenceEqual(firstParty) :
                        party.SequenceEqual(number == 2 ? firstParty : secondParty);
                    if (number == 1) secondParty = party;
                    bool switched = !WcEvents.EventBusy() && active == number % 2 && party.Count > 0 && expected;
                    Check(switched,
                          $"narshe_parties: swap {number} reached slot {active + 1}, party [{string.Join(" ", party)}]; {ScriptState()}");
                    return switched;
                });
            }
            yield return (0f, () =>
            {
                // The other parties the field remembers (drawn on their map until forgotten).
                int before = Last.Map.SaveMapManager.Instance?.SaveData?.OtherPartyDataList?.Count(p => p != null) ?? -1;
                WcEvents.ClearOtherParties();
                int after = Last.Map.SaveMapManager.Instance?.SaveData?.OtherPartyDataList?.Count(p => p != null) ?? -1;
                Check(after == 0, $"narshe_parties: other parties remembered during the battle: {before} ({WcEvents.LastOtherParties}); after WC:one_party {after}");
                return false;
            });
        }

        // the kit harness's picture of the game (its "shot" command) into the game's folder, when
        // the run has a graphics device (a -nographics run draws nothing)
        static void TestShot(string name)
        {
            try
            {
                var shot = typeof(PrKit.Harness).GetMethod("Shot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                string path = System.IO.Path.Combine(BepInEx.Paths.GameRootPath, "wc_" + name + ".png");
                Plugin.L.LogInfo($"[wc test] shot {path}: {shot?.Invoke(null, new object[] { new[] { path, "960" } })}");
            }
            catch (Exception e) { Plugin.L.LogInfo($"[wc test] shot {name}: {e.GetBaseException().Message}"); }
        }

        // what stops the party at a gate: the game's move test (FieldController.IsCanMoveToDestPosition)
        // for the cells around it, and every field entity within a cell and a half of the cell north
        static void GateProbe(string name)
        {
            try
            {
                var fc = Field();
                var p = fc?.player;
                if (p == null) { Plugin.L.LogInfo($"[wc test] {name} probe: no player"); return; }
                var at = fc.ConvertWorldPositionToCellPosition(p.transform.position);
                var parts = new List<string>();
                foreach (var (dx, dy) in new[] { (0, -1), (-1, -1), (1, -1), (0, 1), (-1, 0), (1, 0) })
                {
                    var dest = fc.ConvertCellPositionToWorldPosition(new Vector3(Mathf.Round(at.x) + dx, Mathf.Round(at.y) + dy, at.z));
                    bool ok = fc.IsCanMoveToDestPosition(p, ref dest);
                    parts.Add($"({dx},{dy}) {(ok ? "free" : "blocked")}");
                }
                Plugin.L.LogInfo($"[wc test] {name} probe: player cell {at} layer {p.gameObject.layer} z {p.transform.position.z:0.##}; moves {string.Join(", ", parts)}");
                foreach (var e in UnityEngine.Object.FindObjectsOfType<Last.Entity.Field.FieldEntity>())
                {
                    if (e == null) continue;
                    var c = fc.ConvertWorldPositionToCellPosition(e.transform.position);
                    if (Mathf.Abs(c.x - Mathf.Round(at.x)) > 1.5f || Mathf.Abs(c.y - (Mathf.Round(at.y) - 1)) > 1.5f) continue;
                    Plugin.L.LogInfo($"[wc test] {name} probe: entity '{e.gameObject.name}' {e.GetIl2CppType().Name} cell {c} layer {e.gameObject.layer} z {e.transform.position.z:0.##} active {e.gameObject.activeInHierarchy}");
                }
            }
            catch (Exception e) { Plugin.L.LogInfo($"[wc test] {name} probe: {e.GetBaseException().Message}"); }
        }

        // Figaro Castle, the Kohlingen side: as the trip's arrival leaves the flags, out the gate
        // (the castle's exit script), then north into the castle again from the world map
        static List<(float, Func<bool>)> Plan_fc_kohlingen(string name, bool wor)
        {
            int castle = wor ? 247 : 21, world = wor ? 2 : 1;
            int[] doors = wor ? new[] { 154, 155 } : new[] { 209, 210 };
            string exit = wor ? "sc_e_0674_0" : "sc_e_0279_0";
            return new List<(float, Func<bool>)>
            {
                (0f, () =>
                {
                    WcEncounters.Off = true;   // a random battle on the walk to the door isn't the check (12-03 flake)
                    if (wor)
                    {
                        foreach (var f in new[] { 41, 97, 79, 80, 81 }) SetFl(DataStorage.Category.kScenarioFlag2, f, 1);
                        if (name.Contains("figside")) { SetFl(DataStorage.Category.kScenarioFlag2, 81, 0); SetFl(DataStorage.Category.kScenarioFlag2, 82, 1); }   // the Figaro side
                        else SetFl(DataStorage.Category.kScenarioFlag2, 82, 0);
                        SetFl(DataStorage.Category.kScenarioFlag2, 169, name.EndsWith("_stuck") ? 1 : 0);   // stuck: every WC trip in the WoR ends so
                        if (name.EndsWith("_parked"))   // the Falcon already on this map: no world sync onto the gate
                        {
                            var falcon = WcEvents.Vehicle(WcEvents.FalconId);
                            if (falcon != null) { falcon.MapId = world; falcon.Position = new UnityEngine.Vector3(56, 62, 0); falcon.SetDataStorageFlag(true); }
                            DataStorage.Instance.Set(DataStorage.Category.kTreasureFlag4, 131 + WcEvents.FalconId, 1);
                        }
                    }
                    else
                    {
                        SetFl(DataStorage.Category.kScenarioFlag1, 138, 1);
                        SetFl(DataStorage.Category.kScenarioFlag1, 142, 1);
                        SetFl(DataStorage.Category.kScenarioFlag1, 143, 0);
                        SetFl(DataStorage.Category.kScenarioFlag4, 206, 1);
                    }
                    SetFl(DataStorage.Category.kScenarioFlag4, 134, 1);
                    SetFl(DataStorage.Category.kScenarioFlag4, 133, 0);
                    Check(WcEvents.GotoMap(castle, 1), $"{name}: warp to Figaro Castle's gate (map {castle}), the castle on the Kohlingen side");
                    return true;
                }),
                (8f, RunWith(exit, name)),
                (8f, () =>
                {
                    Plugin.L.LogInfo($"[wc test] {name}: out: {ScriptState()}; doors {string.Join(" ", doors.Select(d => $"{d}{Shown(d)}@{EntityCell(d)}"))}");
                    Check((UserDataManager.Instance()?.CurrentMapId ?? -1) == world, $"{name}: out on the world map ({OnMap()})");
                    TestShot(name + "_out"); GateProbe(name + " out");
                    Walk(0, -1, 0.4f);   // a control: a step away from the gate (can the party move at all?)
                    return true;
                }),
                (1.5f, () =>
                {
                    Plugin.L.LogInfo($"[wc test] {name}: after the step south: {ScriptState()}; riding {Riding()?.Id.ToString() ?? "nothing"}");
                    Walk(0, 1, 4);
                    return true;
                }),
                (5f, () =>
                {
                    if ((UserDataManager.Instance()?.CurrentMapId ?? -1) != castle) { TestShot(name + "_blocked"); GateProbe(name); }
                    Check((UserDataManager.Instance()?.CurrentMapId ?? -1) == castle, $"{name}: back into the castle from the Kohlingen side ({ScriptState()})");
                    return false;
                }),
            };
        }

        // A recruited Mog leaving the vanilla way (the moogles' leave after the defense calls
        // SecedeCharacter(11, true)): his equipment stays in the inventory
        static List<(float, Func<bool>)> Plan_mog_gear(string name)
        {
            const int Mog = 11;
            var worn = new List<int>();
            Dictionary<int, int> before = null;
            OwnedCharacterData MogData() => UserDataManager.Instance()?.OwnedCharacterList?.ToArray().FirstOrDefault(c => c != null && c.characterStatusId == Mog);
            return new List<(float, Func<bool>)>
            {
                (2f, () =>
                {
                    if (MogData() == null) WcEvents.Join(Mog);
                    SetFl(DataStorage.Category.kScenarioFlag4, WcEvents.Recruited + Mog, 1);
                    return true;
                }),
                (2f, () =>
                {
                    var mog = MogData();
                    if (mog?.EquipmentData != null)
                        foreach (var kv in mog.EquipmentData)
                            if (kv.Value != null && kv.Value.ContentId > 0) worn.Add(kv.Value.ContentId);
                    before = Inventory();
                    Check(worn.Count > 0, $"mog_gear: Mog wears [{string.Join(" ", worn)}] (inventory counts [{string.Join(" ", worn.Select(w => before.GetValueOrDefault(w)))}])");
                    int kept = WcEvents.SecedesKept;
                    Last.Interpreter.Instructions.SystemCall.Current.SecedeCharacter(Mog, true);
                    Check(WcEvents.SecedesKept == kept + 1, "mog_gear: the leave kept a recruit's equipment");
                    return true;
                }),
                (1f, () =>
                {
                    var after = Inventory();
                    var lost = worn.Distinct().Where(w => after.GetValueOrDefault(w) < before.GetValueOrDefault(w)).ToList();
                    Check(lost.Count == 0, $"mog_gear: after the leave, inventory counts [{string.Join(" ", worn.Select(w => $"{w}:{before.GetValueOrDefault(w)}->{after.GetValueOrDefault(w)}"))}]");
                    return false;
                }),
            };
        }

        // Kefka's Tower skip: the formation's script (sc_e_0966_3_1) on its own map, (Straight to
        // Kefka.), then wherever it goes: the final room (map 571) and its lineup, or a hang
        static List<(float, Func<bool>)> Plan_kt_skip_go(string name)
        {
            const int Formation = 584, Stairway = 570, FinalRoom = 571;
            var maps = new List<int>();
            bool reported = false;
            var steps = new List<(float, Func<bool>)>
            {
                (0f, () =>
                {
                    WcEvents.TestKtSkip = true;
                    Check(WcEvents.GotoMap(Formation, 1), "kt_skip_go: warp to the formation map (584)");
                    return true;
                }),
                (6f, RunWith("sc_e_0966_3_1", "kt_skip_go", 0)),
            };
            for (int k = 0; k < 40; k++)
            {
                bool last = k == 39;
                steps.Add((2f, () =>
                {
                    if (reported) return false;
                    int map = UserDataManager.Instance()?.CurrentMapId ?? -1;
                    if (maps.Count == 0 || maps[maps.Count - 1] != map) maps.Add(map);
                    Plugin.L.LogInfo($"[wc test] kt_skip_go: {ScriptState()}, parties asked {WcEvents.PartiesOrganized}");
                    // the final room's scene, cut as SNES WC's: Kefka appears, then the room reloads
                    // for the final lineup (sc_e_1002_5) and the battle (sc_e_1004); no talk and no
                    // Light of Judgment on the world map (map 2)
                    string script = Integrator.Instance?.scriptName ?? "";
                    bool lineup = map == FinalRoom && (script == "sc_e_1002_5" || script == "sc_e_1004");
                    if (!lineup && !last) return true;
                    reported = true;
                    Check(Said("WC_KT_ASK"), $"kt_skip_go: the skip offered; lines {Lines()}");
                    Check(lineup && !maps.Contains(2) && !Said("E1002_00_571_a_04"),
                          $"kt_skip_go: the final room's scene to the lineup (maps [{string.Join(" ", maps)}], want {Stairway}/{FinalRoom}; {ScriptState()}; lines {Lines()})");
                    return false;
                }));
            }
            return steps;
        }
    }
}
