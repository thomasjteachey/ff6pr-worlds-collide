"""Offline tests for -bnw's BNW randomizer (pr/tools/wc_bnw_random.py): WC's flags applied to BNW's data.

  pr/.venv/Scripts/python -m unittest discover -s pr/tests -p "test_wc_bnw_random.py" -v

Each test runs the randomizer on an empty port folder (the game's tables stand for the seed's) with WC's flags as
wc_run.py dumps them, and checks the result against BNW's own data (the overlay over the game's tables). Needs the
game's data (prdata) and BNW's -bnw data (WC_BNW_DIR, else wc_seed.py's BNW_DIR); skipped without them.
"""
import collections
import json
import os
import shutil
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "tools"))
import kitpath  # noqa: E402,F401

try:
    import prdata as P
    import idmap as M
    import wc_bnw_random as R
    P.Table("ability")
    BNW_DIR = os.environ.get("WC_BNW_DIR") or __import__("wc_seed").BNW_DIR
    HAVE = os.path.exists(os.path.join(BNW_DIR, "overlay.json"))
except Exception:  # noqa: BLE001
    HAVE = False

# WC's tier tables as wc_run.py dumps them (only what the tests' flags read)
TIERS = {"tiers": [[45], [46, 48], [47, 49, 50], [1, 2, 3, 4, 16, 17, 22, 24, 26, 31, 36, 39, 44, 51, 52],
                   [0, 8, 12, 21, 25, 28, 29, 30, 33, 34, 35, 37, 38, 40, 41, 42, 53], [5, 6, 7, 13, 27],
                   [9, 10, 11, 14, 15, 18, 32], [23, 43, 20]],
         "weights": [0.04, 0.08, 0.04, 0.23, 0.22, 0.28, 0.095, 0.015], "tier_s": [[23, 0.6], [43, 0.3], [20, 0.1]]}


def run(args, flags="-bnw", seed="unit", learners=None):
    port = tempfile.mkdtemp()
    try:
        wc = {"args": dict(args, seed=seed), "esper_spell_tiers": TIERS, "chest_item_tiers": [], "item_custom_values": {}}
        r = R.BnwRandomizer(port, BNW_DIR, None, wc, flags)
        if learners:
            r.natural_learners = lambda: learners
        out = r.run()
        import seed_live
        master = os.path.join(port, *seed_live.MASTER_PATH.split("/"))
        tables = {fn[:-4]: seed_live.full_table(fn[:-4], os.path.join(master, fn))[0] for fn in os.listdir(master)}
        out["tables"] = tables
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
        with open(os.path.join(BNW_DIR, "bnw_data.json"), encoding="utf-8") as f:
            cls.bnw = json.load(f)
        cls.plain = run({})

    def espers(self, out):
        return {e["snes_id"]: e for e in out["espers"]}

    def test_no_flags_keeps_bnw(self):
        es = self.espers(self.plain)
        for e in self.bnw["espers"]:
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
        before = collections.Counter((s["ability_id"], s["sp"]) for e in self.bnw["espers"] for s in e["spells"]
                                     if isinstance(s.get("ability_id"), int))
        after = collections.Counter((s["ability_id"], s["sp"]) for e in out["espers"] for s in e["spells"])
        self.assertEqual(before, after)
        self.assertEqual(sorted(len(e["spells"]) for e in self.bnw["espers"]), sorted(len(e["spells"]) for e in out["espers"]))
        for e in out["espers"]:
            ids = [s["ability_id"] for s in e["spells"]]
            self.assertEqual(len(ids), len(set(ids)), e["name"])
        self.assertNotEqual([e["spells"] for e in out["espers"]], [e["spells"] for e in self.plain["espers"]])

    def test_random_spells_cost_bnw_sp(self):
        out = run({"esper_spells_random": [2, 4], "esper_spells_random_min": 2, "esper_spells_random_max": 4})
        bnw_sp = {}
        for e in self.bnw["espers"]:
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
        self.assertEqual(sorted(e["el_bonus"] for e in out["espers"]), sorted(e["el_bonus"] for e in self.bnw["espers"]))
        key = lambda e: json.dumps(e["equip_bonus"], sort_keys=True)
        self.assertEqual(sorted(map(key, out["espers"])), sorted(map(key, self.bnw["espers"])))
        self.assertNotEqual([key(e) for e in out["espers"]], [key(e) for e in self.bnw["espers"]])
        kinds = {e["el_bonus"]: e["el_bonus_text"] for e in self.bnw["espers"]}
        for e in out["espers"]:
            self.assertEqual(e["el_bonus_text"], kinds[e["el_bonus"]])

    def test_bonus_random_from_bnws_kinds(self):
        out = run({"esper_bonuses_random": True, "esper_bonuses_random_percent": 100})
        equips = {json.dumps(e["equip_bonus"], sort_keys=True) for e in self.bnw["espers"] if e["equip_bonus_text"]}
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

    def test_same_seed_same_game(self):
        flags = {"esper_spells_shuffle": True, "esper_bonuses_shuffle": True}
        self.assertEqual(run(flags)["espers"], run(flags)["espers"])
        self.assertNotEqual(run(flags)["espers"], run(flags, seed="other")["espers"])


if __name__ == "__main__":
    unittest.main()
