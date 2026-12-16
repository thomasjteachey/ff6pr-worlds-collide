using System;
using System.Collections.Generic;
using System.Linq;
using BraveNewWorld.Rules;
using HarmonyLib;
using Last.Management;
using Harness = PrKit.Harness;
using Hooks = PrKit.Hooks;
using KeyMenu = Last.UI.KeyInput.ResultMenuController;
using KeySkill = Last.UI.KeyInput.ResultSkillController;
using TouchSkill = Last.UI.Touch.ResultSkillController;

namespace BraveNewWorld.PR
{
    // BNW's "<name> gained an EL" (c2.asm Show_EL: battle message $46 after the level-ups, once per
    // character whose EL went up, d1.asm ".46 db !char_name, gained an EL") on the PR's victory
    // screen. The PR's keyboard/gamepad result menu (Last.UI.KeyInput.ResultMenuController, decompiled
    // tools/decomp/bnw_engine) draws its sentence rows on the points page: ShowPointsInit calls
    // ResultSkillController.SetJobProficiencyLevelUpList(CharacterList) when Any character's
    // IsJobProficiencyLevelUp is set (the other games' job level-ups), and that makes one row per flagged
    // character in the other games (FF6 makes none). EsperHooks flags each character whose EL went up
    // (EsperHooks.ElGains, same order), and the postfix below makes BNW's line for each of them.
    // (Until 2026-11-20 this hooked SetLevelUpList, which only the abilities page (state 6) calls: FF6's
    // battles never reach it, so the row never showed.) Input and touch use their own result prefabs.
    static class EsperResultRows
    {
        internal static int RowsShown;
        internal static string LastRow = "";

        public static void Apply(Harmony h)
        {
            Hooks.Patch(h, typeof(KeySkill), "SetJobProficiencyLevelUpList", typeof(EsperResultRows), postfix: nameof(Rows_Postfix));
            Hooks.Patch(h, typeof(TouchSkill), "SetJobProficiencyLevelUpList", typeof(EsperResultRows), postfix: nameof(TouchRows_Postfix));
            foreach (var m in new[] { "SetLearningList", "SetLevelUpList", "Close" })
            {
                Hooks.Patch(h, typeof(KeySkill), m, typeof(EsperResultRows), prefix: nameof(Clear));
                Hooks.Patch(h, typeof(TouchSkill), m, typeof(EsperResultRows), prefix: nameof(Clear));
            }
            Harness.Register("bnwel", SetUp, "bnwel [bank <EL> <unspent EL> <SP>]: the party's esper users one EP short " +
                "of their next EL, each with an esper; bank stages progress for screenshots (memory only; test runs never save)");
            Harness.Register("bnwesperequipcheck", _ => CheckEquip(), "bnwesperequipcheck: exercise allowed and blocked Esper equips");
            Harness.Register("lvready", LevelReady, "lvready: each party member one EXP short of the next level, so the next " +
                "won battle opens the victory screen's level-up window (memory only)");
        }

        static string CheckEquip()
        {
            var user = UserDataManager.Instance();
            if (user?.OwnedCharacterList == null || !EsperHooks.Restrict) return "error: load a save with equip restrictions enabled";
            var owned = user.OwnedCharacterList;
            var espers = TestKit.Espers(EsperHooks.D).ToArray();
            var taken = new HashSet<int>();
            foreach (var c in owned)
                if (c != null && c.MagicStoneId > 0) taken.Add(c.MagicStoneId);
            foreach (var c in owned)
            {
                if (c == null) continue;
                int statusId = c.characterStatusId;
                var available = espers.Where(e => !taken.Contains(e.ContentId) && user.OwnedMagicStoneList.Contains(e.ContentId));
                var allowed = available.FirstOrDefault(e => e.UserStatusIds.Contains(statusId));
                var blocked = available.FirstOrDefault(e => !e.UserStatusIds.Contains(statusId));
                if (allowed == null || blocked == null) continue;
                int id = c.Id, original = c.MagicStoneId;
                var client = new OwnedCharacterClient();
                try
                {
                    client.SetMagicStone(id, allowed.ContentId);
                    if (FindOwned(user, id)?.MagicStoneId != allowed.ContentId) return "error: permitted esper failed to equip";
                    client.SetMagicStone(id, blocked.ContentId);
                    if (FindOwned(user, id)?.MagicStoneId != allowed.ContentId) return "error: forbidden esper was not blocked";
                    return $"esper equip check: {c.Name} equipped {allowed.Name}, blocked {blocked.Name}";
                }
                finally { client.SetMagicStone(id, original); }
            }
            return "error: no character with two unequipped test espers; giveespers all first";
        }

        // harness: one EXP short of the next level (the victory screen's level-up window, its Magicite row hidden)
        static string LevelReady(string[] a)
        {
            var udm = UserDataManager.Instance();
            var mm = Last.Data.Master.MasterManager.Instance;
            if (udm == null || mm == null) return "error: no save loaded";
            var total = new Dictionary<int, int>();
            foreach (var kv in mm.GetList<Last.Data.Master.ExpTable>())
                if (kv.Value != null && kv.Value.GroupId == 1) total[kv.Value.Lv] = kv.Value.TotalExp;
            var party = udm.GetOwnedCharactersClone(false);
            if (party == null || party.Count == 0) return "error: no party";
            var done = new List<string>();
            foreach (var c in party)
            {
                var o = c == null ? null : FindOwned(udm, c.Id);
                if (o == null) continue;
                int lv = o.Parameter?.BaseLevel ?? 0;
                if (!total.TryGetValue(lv + 1, out int next)) { done.Add($"{o.Name}: Lv {lv} max"); continue; }
                o.AdditionalExp += next - 1 - o.CurrentExp;   // CurrentExp is read-only (status EXP + additional)
                done.Add($"{o.Name}: Lv {lv}, EXP {o.CurrentExp} (next at {next})");
            }
            return "lvready: " + string.Join("; ", done);
        }

        // The rows: FF6's own "<name> learned <spell>!" rows (CreateContents), with the spell part hidden.
        // Not the job level-up rows: FF6 has no prefab for those (CreateLevelUpContents threw "asset path
        // not found (group:key_battle, assetKey:)" every time, so until 2026-11-29 no EL line ever showed).
        static readonly List<UnityEngine.GameObject> ours = new List<UnityEngine.GameObject>();

        public static void Rows_Postfix(KeySkill __instance)
        {
            if (!BnwGate.Active) return;
            var parent = __instance?.view?.contentsParent;
            if (parent == null) return;
            DrawRows(name =>
            {
                var row = __instance.CreateContents(parent);
                var v = row?.view;
                return v == null ? null : SetRow(row.gameObject, name, v.NameText, v.ConjunctionText,
                    v.IconTextView?.gameObject, v.LearnedText, v.EndText);
            });
        }

        public static void TouchRows_Postfix(TouchSkill __instance)
        {
            if (!BnwGate.Active) return;
            var parent = __instance?.view?.ContentsParent;
            if (parent == null) return;
            DrawRows(name =>
            {
                var row = __instance.CreateContents(parent);
                var v = row?.view;
                return v == null ? null : SetRow(row.gameObject, name, v.NameText, v.ConjunctionText,
                    v.IconTextView?.gameObject, v.LearnedText, v.EndText);
            });
        }

        static UnityEngine.GameObject SetRow(UnityEngine.GameObject row, string name, UnityEngine.UI.Text nameText,
            UnityEngine.UI.Text conjunction, UnityEngine.GameObject icon, UnityEngine.UI.Text learned, UnityEngine.UI.Text end)
        {
            row.SetActive(true);
            if (nameText != null) nameText.text = name;
            if (conjunction != null) conjunction.text = " gained an EL";
            if (icon != null) icon.SetActive(false);
            if (learned != null) learned.text = "";
            if (end != null) end.text = "";
            return row;
        }

        static void DrawRows(Func<string, UnityEngine.GameObject> create)
        {
            if (!EsperHooks.Levels || EsperHooks.ElGains.Count == 0) return;
            try
            {
                Clear();
                foreach (var name in EsperHooks.ElGains)
                {
                    var row = create(name);
                    if (row == null) continue;
                    ours.Add(row);
                    string text = $"{name} gained an EL";
                    RowsShown++;
                    LastRow = text;
                    Plugin.L.LogInfo($"[espers] victory screen: \"{text}\" (BNW's EL message)");
                }
            }
            catch (Exception e) { Hooks.WarnOnce("EsperResultRows", e); }
            finally { EsperHooks.ElGains.Clear(); }
        }

        // the next page (level-up abilities, learned spells) or the menu closing: our rows go
        public static void Clear()
        {
            if (!BnwGate.Active) return;
            foreach (var go in ours)
                if (go != null && !go.WasCollected) UnityEngine.Object.Destroy(go);
            ours.Clear();
        }

        // harness: the party ready to gain an EL in the next battle
        static string SetUp(string[] a)
        {
            bool bank = a.Length > 0;
            int el = 0, unspent = 0, sp = 0;
            if (bank && (a.Length != 4 || a[0] != "bank" ||
                !int.TryParse(a[1], out el) || el < 1 || el > 24 ||
                !int.TryParse(a[2], out unspent) || unspent < 1 || unspent > el ||
                !int.TryParse(a[3], out sp) || sp < 1 || sp > 30))
                return "error: bnwel bank <EL 1..24> <unspent EL 1..EL> <SP 1..30>";
            var D = EsperHooks.D;
            var udm = UserDataManager.Instance();
            if (D == null || udm == null) return "error: no save loaded";
            var party = udm.GetOwnedCharactersClone(false);
            if (party == null || party.Count == 0) return "error: no party";
            var done = new List<string>();
            var client = new OwnedCharacterClient();
            foreach (var c in party)
            {
                if (c == null) continue;
                int sid = c.characterStatusId;
                if (sid < 1 || sid > D.Rules.MaxElCharacterStatusId) continue;
                if (EsperHooks.EsperOf(c) == null)
                {
                    foreach (var e in TestKit.Espers(D))
                    {
                        if (Array.IndexOf(e.UserStatusIds, sid) < 0) continue;
                        if (!udm.OwnedMagicStoneList.Contains(e.ContentId))
                        {
                            // a new game owns none: given for this run (test runs never save), as the F8 test kit does
                            new OwnedItemClient().AddMagicStone(e.ContentId);
                            if (!udm.OwnedMagicStoneList.Contains(e.ContentId)) udm.OwnedMagicStoneList.Add(e.ContentId);
                        }
                        bool taken = false;
                        foreach (var o in udm.OwnedCharacterList)
                            if (o != null && o.MagicStoneId == e.ContentId) { taken = true; break; }
                        if (taken) continue;
                        client.SetMagicStone(c.Id, e.ContentId);
                        break;
                    }
                }
                var esper = EsperHooks.EsperOf(FindOwned(udm, c.Id) ?? c);
                if (esper == null) { done.Add($"{c.Name}: no esper"); continue; }
                var p = EsperStore.Get(sid);
                if (bank)
                {
                    p.El = el;
                    p.ElBank = unspent;
                    p.SpBank = sp;
                }
                int need = EsperRules.NextElAt(D, p.El);
                if (need <= 0) { done.Add($"{c.Name}: EL max"); continue; }
                p.Ep = need - 1;
                EsperStore.Put(sid, p);
                done.Add($"{c.Name}: EL {p.El}, EP {p.Ep}, unspent {p.ElBank}, SP {p.SpBank} with {esper.Name}");
            }
            EsperStore.Invalidate();
            return "bnwel: " + string.Join("; ", done);
        }

        static Last.Data.User.OwnedCharacterData FindOwned(UserDataManager udm, int id)
        {
            foreach (var o in udm.OwnedCharacterList)
                if (o != null && o.Id == id) return o;
            return null;
        }
    }
}
