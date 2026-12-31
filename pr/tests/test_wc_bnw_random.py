"""Offline tests for -bnw's BNW randomizer (pr/tools/wc_bnw_random.py): WC's flags applied to BNW's data.

  pr/.venv/Scripts/python -m unittest discover -s pr/tests -p "test_wc_bnw_random.py" -v

Each test runs the randomizer on an empty port folder (the game's tables stand for the seed's) with WC's flags as
wc_run.py dumps them, and checks the result against BNW's own data (the overlay over the game's tables). Needs the
game's data (prdata) and BNW's -bnw data (WC_BNW_DIR, else wc_seed.py's DATA_DIR); skipped without them.
"""
import collections
import json
import os
import re
import shutil
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "tools"))
import kitpath  # noqa: E402,F401
import wc_bnw_overlay as O  # noqa: E402

WC_SWITCH = os.path.join(HERE, "..", "plugin", "WcPlugin", "WcBnwRules.cs")

try:
    import prdata as P
    import idmap as M
    import wc_bnw_random as R
    P.Table("ability")
    DATA_DIR = os.environ.get("WC_BNW_DIR") or __import__("wc_seed").BNW_DIR
    HAVE = os.path.exists(os.path.join(DATA_DIR, "overlay.json"))
except Exception:  # noqa: BLE001
    HAVE = False

# WC's tier tables as wc_run.py dumps them (only what the tests' flags read)
TIERS = {"tiers": [[45], [46, 48], [47, 49, 50], [1, 2, 3, 4, 16, 17, 22, 24, 26, 31, 36, 39, 44, 51, 52],
                   [0, 8, 12, 21, 25, 28, 29, 30, 33, 34, 35, 37, 38, 40, 41, 42, 53], [5, 6, 7, 13, 27],
                   [9, 10, 11, 14, 15, 18, 32], [23, 43, 20]],
         "weights": [0.04, 0.08, 0.04, 0.23, 0.22, 0.28, 0.095, 0.015], "tier_s": [[23, 0.6], [43, 0.3], [20, 0.1]]}


# WC's data/bosses.py as wc_run.py dumps it
BOSSES = [36, 100, 256, 257, 259, 260, 262, 263, 264, 265, 266, 267, 268, 269, 270, 272, 274, 275, 276, 277, 278, 279,
          280, 281, 283, 284, 285, 286, 287, 288, 289, 290, 291, 292, 294, 295, 296, 297, 298, 300, 301, 302, 303, 308,
          314, 316, 317, 318, 319, 320, 321, 322, 324, 325, 326, 327, 328, 329, 330, 331, 332, 333, 334, 336, 337, 338,
          339, 340, 341, 343, 344, 345, 346, 347, 348, 349, 350, 351, 352, 353, 354, 358, 359, 360, 361, 362, 363, 364,
          365, 371, 373, 381]
FINAL = [298, 343, 344, 345, 346, 347, 348, 349, 350, 351]


def wc_prices():
    """WC's own prices for vanilla's priceless items (data/item_custom_values.py), by SNES item id."""
    data = os.path.join(os.path.dirname(os.path.dirname(HERE)), "mods", "worlds-collide", "data")
    if not os.path.exists(os.path.join(data, "item_custom_values.py")):
        raise unittest.SkipTest("needs the mods/worlds-collide submodule")
    names = {}
    with open(os.path.join(data, "item_names.py"), encoding="utf-8") as f:
        exec(f.read(), names)   # noqa: S102  (plain dicts, without WC's args)
    with open(os.path.join(data, "item_custom_values.py"), encoding="utf-8") as f:
        return {str(names["name_id"][n]): int(v) for n, v in re.findall(r'name_id\["(.*?)"\]\s*:\s*(\d+)', f.read())}


def run(args, flags="-bnw", seed="unit", learners=None, prices=None):
    port = tempfile.mkdtemp()
    try:
        wc = {"args": dict(args, seed=seed), "esper_spell_tiers": TIERS, "chest_item_tiers": [], "item_custom_values": prices or {},
              "bosses": BOSSES, "final_battle": FINAL}
        r = R.BnwRandomizer(port, DATA_DIR, None, wc, flags)
        if learners:
            r.natural_learners = lambda: learners
        out = r.run()
        import seed_live
        master = os.path.join(port, *seed_live.MASTER_PATH.split("/"))
        tables = {fn[:-4]: seed_live.full_table(fn[:-4], os.path.join(master, fn))[0] for fn in os.listdir(master)}
        out["tables"] = tables
        out["written"] = {fn[:-4]: seed_live.full_table(fn[:-4], os.path.join(master, fn))[1] for fn in os.listdir(master)}
        out["r"] = r
        return out
    finally:
        shutil.rmtree(port, ignore_errors=True)


def jobs(jg, gid):
    r = jg.rows[int(gid)]
    return {j - 1 for j in range(1, 15) if r[f"job{j}_accept"] == "1"}


@unittest.skipUnless(HAVE, "needs the game's data and BNW's -bnw data")
class BnwRandom(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        with open(os.path.join(DATA_DIR, "bnw_data.json"), encoding="utf-8") as f:
            cls.theirs = json.load(f)
        cls.plain = run({})

    def espers(self, out):
        return {e["snes_id"]: e for e in out["espers"]}

    def test_no_flags_keeps_bnw(self):
        es = self.espers(self.plain)
        for e in self.theirs["espers"]:
            got = es[e["snes_id"]]
            self.assertEqual(got["user_status_ids"], e["user_status_ids"], e["name"])
            self.assertEqual([(s["ability_id"], s["sp"]) for s in got["spells"]],
                             [(s["ability_id"], s["sp"]) for s in e["spells"] if isinstance(s.get("ability_id"), int)], e["name"])
            self.assertEqual((got["el_bonus"], got["equip_bonus"]), (e["el_bonus"], e["equip_bonus"]), e["name"])

    def test_no_flags_equipment_is_bnws(self):
        """Every equipable item's group holds BNW's characters (found by set: no stale overlay ids)."""
        r = self.plain["r"]
        bjg, jg = r.T.base("job_group"), self.plain["tables"]["job_group"]
        for i in range(255):
            m = M.item(i)
            if not m or m[0] == "item":
                continue
            brow = r.T.base(m[0]).rows.get(m[1])
            row = self.plain["tables"][m[0]].rows.get(m[1])
            if not brow or not brow.get("equip_job_group_id"):
                continue
            want = jobs(bjg, brow["equip_job_group_id"])
            if 90 <= i <= 104:
                want -= {R.CYAN, R.SABIN}
            if 176 <= i <= 230 and i in r.locks:
                continue
            self.assertEqual(jobs(jg, row["equip_job_group_id"]), want, f"SNES item {i}")

    def test_shuffle_keeps_spells_and_costs(self):
        out = run({"esper_spells_shuffle": True})
        before = collections.Counter((s["ability_id"], s["sp"]) for e in self.theirs["espers"] for s in e["spells"]
                                     if isinstance(s.get("ability_id"), int))
        after = collections.Counter((s["ability_id"], s["sp"]) for e in out["espers"] for s in e["spells"])
        self.assertEqual(before, after)
        self.assertEqual(sorted(len(e["spells"]) for e in self.theirs["espers"]), sorted(len(e["spells"]) for e in out["espers"]))
        for e in out["espers"]:
            ids = [s["ability_id"] for s in e["spells"]]
            self.assertEqual(len(ids), len(set(ids)), e["name"])
        self.assertNotEqual([e["spells"] for e in out["espers"]], [e["spells"] for e in self.plain["espers"]])

    def test_random_spells_cost_bnw_sp(self):
        out = run({"esper_spells_random": [2, 4], "esper_spells_random_min": 2, "esper_spells_random_max": 4})
        bnw_sp = {}
        for e in self.theirs["espers"]:
            for s in e["spells"]:
                if isinstance(s.get("ability_id"), int):
                    bnw_sp[s["ability_id"]] = min(bnw_sp.get(s["ability_id"], 99), s["sp"])
        for e in out["espers"]:
            self.assertTrue(2 <= len(e["spells"]) <= 4, e["name"])
            for s in e["spells"]:
                if s["ability_id"] in bnw_sp:
                    self.assertEqual(s["sp"], bnw_sp[s["ability_id"]])

    def test_bonus_shuffle_moves_both_bonuses(self):
        out = run({"esper_bonuses_shuffle": True})
        self.assertEqual(sorted(e["el_bonus"] for e in out["espers"]), sorted(e["el_bonus"] for e in self.theirs["espers"]))
        key = lambda e: json.dumps(e["equip_bonus"], sort_keys=True)
        self.assertEqual(sorted(map(key, out["espers"])), sorted(map(key, self.theirs["espers"])))
        self.assertNotEqual([key(e) for e in out["espers"]], [key(e) for e in self.theirs["espers"]])
        kinds = {e["el_bonus"]: e["el_bonus_text"] for e in self.theirs["espers"]}
        for e in out["espers"]:
            self.assertEqual(e["el_bonus_text"], kinds[e["el_bonus"]])

    def test_bonus_random_from_bnws_kinds(self):
        out = run({"esper_bonuses_random": True, "esper_bonuses_random_percent": 100})
        equips = {json.dumps(e["equip_bonus"], sort_keys=True) for e in self.theirs["espers"] if e["equip_bonus_text"]}
        for e in out["espers"]:
            self.assertIn(e["el_bonus"], range(16))
            self.assertIn(json.dumps(e["equip_bonus"], sort_keys=True), equips)

    def test_users_random_never_gogo_umaro(self):
        out = run({"esper_equipable_random": [1, 3], "esper_equipable_random_min": 1, "esper_equipable_random_max": 3})
        for e in out["espers"]:
            self.assertTrue(1 <= len(e["users"]) <= 3)
            self.assertFalse({12, 13} & set(e["users"]))
            self.assertEqual(e["user_status_ids"], [c + 1 for c in e["users"]])

    def test_esper_learning_rows_follow_the_section(self):
        out = run({"esper_spells_shuffle": True})
        r = out["r"]
        le = out["tables"]["learning"]
        rows = collections.Counter((int(x["value1"]), r.content_ability[int(x["content_id"])])
                                   for x in le.rows.values() if x["type_id"] == "2")
        want = collections.Counter((e["content_id"], s["ability_id"]) for e in out["espers"] for s in e["spells"])
        self.assertEqual(rows, want)

    def test_stats_percent_of_bnws(self):
        out = run({"character_stat_random_percent": [50, 50], "character_stat_random_percent_min": 50,
                   "character_stat_random_percent_max": 50})
        base, cs = out["r"].T.base("character_status"), out["tables"]["character_status"]
        for sid in out["r"].overlay["tables"]["character_status"]:
            for col, _ in R.BnwRandomizer.STAT_COLS:
                v = int(base.rows[int(sid)][col] or 0)
                if v:   # a 0 stays (WC's stats_random_percent); this test's port has no overlay to give it
                    self.assertEqual(int(cs.rows[int(sid)][col]), int(v * 0.5), (sid, col))

    def test_spell_mp_value(self):
        out = run({"magic_mp_random_value": [5, 5], "magic_mp_random_value_min": 5, "magic_mp_random_value_max": 5})
        ab = out["tables"]["ability"]
        for x in out["r"].spells:
            self.assertEqual(ab.rows[x]["use_value"], "5")

    def test_gear_random_keeps_locks(self):
        out = run({"item_equipable_random": [1, 14], "item_equipable_random_min": 1, "item_equipable_random_max": 14,
                   "item_equipable_relic_random": [1, 14], "item_equipable_relic_random_min": 1,
                   "item_equipable_relic_random_max": 14})
        r, t = out["r"], out["tables"]
        jg, bjg, cs = t["job_group"], r.T.base("job_group"), t["character_status"]
        held = {c: {cs.rows[c + 1][f"command_id{k}"] for k in range(1, 7)} for c in range(14)}
        names = {}
        for i in range(176, 231):
            m = M.item(i)
            got = jobs(jg, t[m[0]].rows[m[1]]["equip_job_group_id"])
            bnw = jobs(bjg, r.T.base(m[0]).rows[m[1]]["equip_job_group_id"])
            names[i] = (got, bnw)
            if not bnw:
                self.assertEqual(got, set(), f"BNW gives SNES item {i} to no one")
        # Thief Glove (Steal -> Capture) and Heiji's Coin (Slot -> GP Rain): the seed's holders, and Gogo as in BNW
        for i, cmd in ((207, "10"), (214, "20")):
            got, bnw = names[i]
            self.assertEqual(got, {c for c in range(14) if cmd in held[c]} | ({12} & bnw), f"SNES item {i}")
        # Dragoon Seal, Sage Stone, Soul Box, Gem Box, Daryl's Soul: BNW's characters
        for i in (191, 215, 206, 216, 228):
            got, bnw = names[i]
            self.assertEqual(got, bnw, f"SNES item {i}")
        for i in range(90, 105):
            m = M.item(i)
            self.assertFalse(jobs(jg, t[m[0]].rows[m[1]]["equip_job_group_id"]) & {R.CYAN, R.SABIN}, f"shield {i}")
        moved = [i for i in range(90) if jobs(jg, t["weapon"].rows[M.item(i)[1]]["equip_job_group_id"])
                 != jobs(self.plain["tables"]["job_group"], self.plain["tables"]["weapon"].rows[M.item(i)[1]]["equip_job_group_id"])]
        self.assertGreater(len(moved), 45, "weapons' characters randomized")

    def test_natural_magic(self):
        base = self.plain["r"].T.base("learning")
        bnw_terra = sorted((int(r["value1"]), r["content_id"]) for r in base if r["type_id"] == "1" and r["job_id"] == "1")
        le = self.plain["tables"]["learning"]
        for job in ("1", "19"):
            self.assertEqual(sorted((int(r["value1"]), r["content_id"]) for r in le.rows.values()
                                    if r["type_id"] == "1" and r["job_id"] == job), bnw_terra)
        out = run({"natural_magic1": "random", "random_natural_levels1": True}, learners={"terra": 8, "celes": 6})
        le = out["tables"]["learning"]
        relm = sorted((int(r["value1"]), r["content_id"]) for r in le.rows.values() if r["type_id"] == "1" and r["job_id"] == "9")
        self.assertEqual(sorted(c for _, c in relm), sorted(c for _, c in bnw_terra))
        self.assertNotEqual([lv for lv, _ in relm], [lv for lv, _ in bnw_terra])
        self.assertFalse([r for r in le.rows.values() if r["type_id"] == "1" and r["job_id"] in ("1", "19")])

    def test_dances_shuffled(self):
        out = run({"dances_shuffle": True})
        arg, base = out["tables"]["ability_random_group"], out["r"].T.base("ability_random_group")
        step = lambda t, g: sorted(int(r["ability_id"]) for r in t.rows.values() if r["group_id"] == str(g))
        self.assertEqual(sorted(x for g in range(1, 9) for x in step(arg, g)), sorted(x for g in range(1, 9) for x in step(base, g)))
        self.assertNotEqual([step(arg, g) for g in range(1, 9)], [step(base, g) for g in range(1, 9)])
        for g in range(1, 9):   # elsewhere: the same steps as on the dance's own background, and the stumble
            self.assertEqual(step(arg, 36 + g), sorted(step(arg, g) + [R.STUMBLE]))

    # --- monsters (WC 0.6.55) -----------------------------------------------------------------------------------
    def loot(self, out, e):
        row = out["tables"]["monster"].rows[e + 1]
        return (int(row["steal_content_id1"]), int(row["steal_content_id2"])), R.BnwRandomizer._drop_pair(row)

    def test_no_flags_keeps_bnws_monsters(self):
        """No loot, -bnu or -rnc flag: BNW's monster rows (the overlay's) stand, the randomizer writes none."""
        self.assertFalse(self.plain["written"].get("monster"))
        self.assertFalse(self.plain["written"].get("ability_random_group"))

    def test_drop_pairs_round_trip(self):
        for c, r in ((0, 0), (5, 0), (0, 7), (5, 7), (5, 5)):
            self.assertEqual(R.BnwRandomizer._drop_pair(R.BnwRandomizer._drop_cols(c, r)), (c, r))

    def test_steals_and_drops_shuffled(self):
        out = run({"shuffle_steals": True, "shuffle_steals_random_percent": 0,
                   "shuffle_drops": True, "shuffle_drops_random_percent": 0})
        r = out["r"]
        base = r.T.base("monster")
        named = r._named()
        self.assertGreater(len(named), 300)
        before_s = collections.Counter(x for e in named for x in (int(base.rows[e + 1]["steal_content_id1"]),
                                                                  int(base.rows[e + 1]["steal_content_id2"])))
        after_s = collections.Counter(x for e in named for x in self.loot(out, e)[0])
        self.assertEqual(before_s, after_s, "0% random: BNW's steals, moved")
        bnw_steal = lambda e: (int(base.rows[e + 1]["steal_content_id1"]), int(base.rows[e + 1]["steal_content_id2"]))  # noqa: E731
        self.assertGreater(sum(self.loot(out, e)[0] != bnw_steal(e) for e in named), 100)
        drops = [e for e in named if e not in FINAL]
        self.assertEqual(collections.Counter(x for e in drops for x in R.BnwRandomizer._drop_pair(base.rows[e + 1])),
                         collections.Counter(x for e in drops for x in self.loot(out, e)[1]))
        for e in FINAL:   # the final battle keeps its drops
            if e in named:
                self.assertEqual(self.loot(out, e)[1], R.BnwRandomizer._drop_pair(base.rows[e + 1]), e)

    def test_random_loot_keeps_challenge_items_out(self):
        out = run({"shuffle_steals_drops": True, "shuffle_steals": True, "shuffle_steals_random_percent": 100,
                   "shuffle_drops": True, "shuffle_drops_random_percent": 100, "permadeath": True,
                   "no_moogle_charms": True})
        r = out["r"]
        banned = {M.item_content(R.FENIX_DOWN), M.item_content(r._hard_item("NonEncountItemId"))}
        got = [x for e in r._named() for pair in self.loot(out, e) for x in pair]
        self.assertFalse(banned & set(got))
        self.assertGreater(sum(1 for x in got if x), len(got) * 0.9, "100%: random items everywhere")

    def parties(self, out):
        mp = out["tables"]["monster_party"]
        return {pid: r for pid, r in mp.rows.items() if pid <= R.PARTIES}

    def test_escapes_bnws_without_escr(self):
        facts = self.plain["r"].monster_facts
        bits = set(facts["no_run"]["bnw"])
        van = P.Table("monster_party")
        wrong = 0
        for pid, r in self.parties(self.plain).items():
            mons = [int(r[f"monster{i}"]) for i in range(1, 10) if int(r[f"monster{i}"])]
            if not mons or "3" in (r["not_escape"], van.rows[pid]["not_escape"]):
                continue
            old = any(m - 1 in set(facts["no_run"]["vanilla"]) for m in mons)
            new = any(m - 1 in bits for m in mons)
            if old != new and r["not_escape"] != ("2" if new else "0"):
                wrong += 1
        self.assertEqual(wrong, 0)
        # BNW's own parties agree wherever BNW kept the formation (its changed "can't run" bits reach WC's parties)
        changed = [pid for pid, r in self.parties(self.plain).items() if r["not_escape"] != van.rows[pid]["not_escape"]]
        self.assertGreater(len(changed), 20)

    def test_escr_100_all_but_bosses_run(self):
        """-escr 100: a party can't run only for a boss in it, or where the game's own can't (the PR's event
        battles: no monster of theirs can't run)."""
        out = run({"encounters_escapable_random": 100})
        van = P.Table("monster_party")
        van_bits = set(out["r"].monster_facts["no_run"]["vanilla"])
        for pid, r in self.parties(out).items():
            mons = [int(r[f"monster{i}"]) for i in range(1, 10) if int(r[f"monster{i}"])]
            if mons and r["not_escape"] == "2":
                own = van.rows[pid]["not_escape"] == "2" and not any(m - 1 in van_bits for m in mons)
                self.assertTrue(own or any(m - 1 in set(BOSSES) | {R.SRBEHEMOTH2, R.INVINCIBLE_GUARDIAN} for m in mons), pid)

    def test_bnu_bosses_not_undead(self):
        out = run({"boss_no_undead": True})
        mo, fg = out["tables"]["monster"], out["tables"]["monster_flag_group"]
        flags = collections.defaultdict(set)
        for r in fg.rows.values():
            flags[r["group_id"]].add(r["monster_flag_id"])
        base = self.plain["r"].T.base("monster")
        was = [e for e in set(BOSSES) | {R.SRBEHEMOTH2} if int(base.rows[e + 1]["species"]) & 1]
        self.assertTrue(was, "BNW has undead bosses")
        for e in set(BOSSES) | {R.SRBEHEMOTH2}:
            row = mo.rows[e + 1]
            self.assertFalse(int(row["species"]) & 1, e)
            self.assertNotIn("2", flags.get(row["monster_flag_group_id"], set()), e)

    def test_rnc_nightshade_special(self):
        out = run({"rages_no_charm": True})
        r = out["r"]
        g = r.T.base("monster").rows[R.NIGHTSHADE + 1]["rage_ability_random_group_id"]
        got = sorted(int(x["ability_id"]) for x in out["tables"]["ability_random_group"].rows.values() if x["group_id"] == g)
        self.assertEqual(got, sorted([1, r.monster_facts["specials"][str(R.NIGHTSHADE)]]))
        bnw = sorted(int(x["ability_id"]) for x in r.T.base("ability_random_group").rows.values() if x["group_id"] == g)
        self.assertIn(343, bnw, "BNW's Nightshade Rage: Charm (kept without -rnc: test_no_flags_keeps_bnws_monsters)")

    def test_command_weapons(self):
        self.assertEqual(self.plain["command_weapons"]["runic"]["seed"], self.theirs["command_weapons"]["runic"]["bnw"])
        out = run({"swdtech_runic_all": True})
        for cmd in ("runic", "bushido"):
            self.assertGreater(len(out["command_weapons"][cmd]["seed"]), 80)
            self.assertTrue(set(self.theirs["command_weapons"][cmd]["bnw"]) <= set(out["command_weapons"][cmd]["seed"]))

    def test_same_seed_same_game(self):
        flags = {"esper_spells_shuffle": True, "esper_bonuses_shuffle": True}
        self.assertEqual(run(flags)["espers"], run(flags)["espers"])
        self.assertNotEqual(run(flags)["espers"], run(flags, seed="other")["espers"])


@unittest.skipUnless(HAVE, "needs the game's data and BNW's -bnw data")
class Overlay(unittest.TestCase):
    """The -bnw data itself (wc_bnw_overlay.build): what its rows name is there, and nothing in it changes a row a
    normal seed wouldn't put back."""

    @classmethod
    def setUpClass(cls):
        with open(os.path.join(DATA_DIR, "overlay.json"), encoding="utf-8") as f:
            cls.ov = json.load(f)
        with open(os.path.join(DATA_DIR, "bnw_data.json"), encoding="utf-8") as f:
            cls.data = json.load(f)
        cls.tables = cls.ov["tables"]

    def test_the_rules_data_is_as_new_as_the_rules(self):
        # keys BNW's rules read that an older data folder lacks (each has a fallback: the rule would just be off)
        self.assertEqual(self.data.get("cancel_turn_on_cure"), [51, 97])
        self.assertGreater(len(self.data.get("fractional_bosses", [])), 50)

    def test_monsters_flag_groups_exist(self):
        groups = {r["group_id"] for r in P.Table("monster_flag_group")}
        groups |= {r["group_id"] for r in self.tables["monster_flag_group"].values()}
        used = {r["monster_flag_group_id"] for r in self.tables["monster"].values() if "monster_flag_group_id" in r}
        self.assertEqual(used - groups - {"0"}, set())

    def test_only_new_rows_where_nothing_undoes_them(self):
        import wc_live as L
        for t, rows in self.tables.items():
            if t not in L.MANAGED_TABLES:
                self.assertEqual({int(k) for k in rows} & set(P.Table(t).rows), set(), t)

    def test_mana_battery_has_its_own_effect_row(self):
        row = self.tables["item"]["36"]["battle_effect_asset_id"]
        self.assertEqual(row, str(127 + O.EFFECT_OFFSET))
        self.assertEqual(self.tables["battle_effect_asset"][row]["asset_name"], "ef_ff6_rasp")
        with open(WC_SWITCH, encoding="utf-8") as f:
            self.assertIn(f"EffectOffset = {O.EFFECT_OFFSET};", f.read())

    def test_staged_fights_keep_the_seeds_ai(self):
        for e in O.STAGED:
            self.assertNotIn(e, self.ov["ai_slots"])
            self.assertNotIn(str(O.AI_BASE + e), self.tables["monster_ai_script"])
            self.assertNotIn("script_id", self.tables["monster"].get(str(e + 1), {}))
            self.assertNotIn(e, self.data["snes_ai"]["plugin"])
        self.assertEqual(set(self.data["snes_ai"]["plugin"]), set(self.ov["ai_slots"]), "every other script has its slot")


class Switched(unittest.TestCase):
    def test_every_switched_module_has_its_switch(self):
        # the kit modules bnw-rules' tools/gates.py leaves to the host (its SWITCHED)
        with open(WC_SWITCH, encoding="utf-8") as f:
            wc = f.read()
        self.assertTrue(re.search(r"EffectLooks\.Use\(harmony, on \?", wc))
        self.assertIn("SwitchLooks(On);", wc)


class FromWorldsCollide(unittest.TestCase):
    """O.from_wc: the finished data of a Worlds Collide package, for whoever can't read the releases it is made from."""

    def test_zip_folder_and_neither(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = os.path.join(tmp, "game")
            files = {"overlay.json": "{}", "rules.json": "{}", "ai/000.json": "[]"}
            for rel, text in files.items():
                path = os.path.join(root, *("BepInEx/WorldsCollide/data/" + rel).split("/"))
                os.makedirs(os.path.dirname(path), exist_ok=True)
                with open(path, "w", encoding="utf-8") as f:
                    f.write(text)
            pack = shutil.make_archive(os.path.join(tmp, "wc"), "zip", root)
            for source in (root, pack):
                out = os.path.join(tmp, "work", "data")
                shutil.rmtree(out, ignore_errors=True)
                os.makedirs(out)
                self.assertTrue(O.from_wc(source, out), source)
                got = sorted(os.path.relpath(os.path.join(d, n), out).replace(os.sep, "/")
                             for d, _, names in os.walk(out) for n in names)
                self.assertEqual(got, sorted(files))
            other = os.path.join(tmp, "other")
            os.makedirs(other)
            empty = shutil.make_archive(os.path.join(tmp, "empty"), "zip", other)
            for source in (other, empty):
                self.assertFalse(O.from_wc(source, os.path.join(tmp, "work", "data")), source)


@unittest.skipUnless(HAVE, "needs the game's data and BNW's -bnw data")
class Relocate(unittest.TestCase):
    """wc_bnw_overlay.relocate: the port's new rows the overlay's new rows would land on move past them, their
    references following (a real WC port: ability 301 -> function group 2001 -> condition group 2003, rows 4202+)."""

    def test_port_rows_move_with_their_references(self):
        import wc_bnw_overlay as O
        with open(os.path.join(DATA_DIR, "overlay.json"), encoding="utf-8") as f:
            ov = json.load(f)
        t = {n: (P.Table(n), set()) for n in ("condition_group", "function_group", "ability", "armor", "job_group")}
        cg, fg, ab, ar = (t[n][0] for n in ("condition_group", "function_group", "ability", "armor"))
        vg = max(int(r["group_id"]) for r in cg)
        g = vg + 1
        members = ["6", "7", "9"]
        for k, m in enumerate(members):
            rid = max(cg.rows) + 1
            cg.rows[rid] = {"id": str(rid), "group_id": str(g), "condition_id": m}
            t["condition_group"][1].add(rid)
        fid = max(fg.rows) + 1
        fg.rows[fid] = dict(fg.rows[min(fg.rows)], id=str(fid), function1_id="10", function1_value1=str(g))
        t["function_group"][1].add(fid)
        ab.rows[1] = dict(ab.rows[1], battle_function_group_id=str(fid))
        t["ability"][1].add(1)
        ar.rows[1] = dict(ar.rows[1], wear_condition_group_id=str(g))
        t["armor"][1].add(1)
        moved = O.relocate(t, ov)
        self.assertIn(fid, moved["function_group"], "function group past BNW's")
        nf = moved["function_group"][fid]
        self.assertEqual(ab.rows[1]["battle_function_group_id"], str(nf))
        ng = moved["condition_group"][g]
        self.assertEqual(fg.rows[nf]["function1_value1"], str(ng), "a function's condition group follows")
        self.assertEqual(ar.rows[1]["wear_condition_group_id"], str(ng))
        ov_rows = {int(k) for k in ov["tables"]["condition_group"]}
        got = sorted(r["condition_id"] for rid, r in cg.rows.items() if r["group_id"] == str(ng) and rid not in ov_rows)
        self.assertEqual(got, sorted(members), "the group's rows clear of BNW's ids")


@unittest.skipUnless(HAVE, "needs the game's data")
class Prices(unittest.TestCase):
    def buy(self, out):
        got = {}
        for i in range(255):
            m = M.item(i)
            row = out["tables"][m[0]].rows.get(m[1]) if m and m[0] in out["tables"] else None
            if row is not None:
                got[i] = int(row.get("buy") or 0)
        return got

    def test_no_priceless_items(self):
        """-npi: no shop gives a BNW item away (the user's Deck, 2026-12-27: Magic Cube, Leo's Crest, Gum Pod at 0 GP)."""
        prices = wc_prices()
        got = self.buy(run({"no_priceless_items": True}, prices=prices))
        self.assertEqual([i for i, p in got.items() if p <= 2], list(R.ABSENT), "only the slots no seed gives")
        self.assertEqual([i for i in R.PRICELESS if str(i) in prices], [], "WC has its own price")

    def test_loot_skips_the_empty_slots(self):
        """Steals and drops never give one of the slots BNW left empty."""
        r = run({})["r"]
        self.assertEqual([i for i in R.ABSENT if M.item_content(i) in r._loot_pool()], [])

    def test_priced_items_keep_their_price(self):
        out = run({"no_priceless_items": True}, prices=wc_prices())
        r, got = out["r"], self.buy(out)
        for i, p in got.items():
            table, rid = M.item(i)
            base = int(r.T.base(table).rows[rid].get("buy") or 0)
            if base > 2:
                self.assertEqual(p, base, f"SNES item {i}")


if __name__ == "__main__":
    unittest.main()
