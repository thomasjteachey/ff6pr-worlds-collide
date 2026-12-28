"""Items the seed's game doesn't have (tools/wc_absent_items.py): Worlds Collide itself, run with and without the list
in every way it deals items. None of them is dealt, and nothing else in the seed changes. Needs WC's input (the vanilla
ROM, or the shipped data) and the mods/worlds-collide submodule.

  pr/.venv/Scripts/python -m unittest discover -s pr/tests -p "test_wc_absent_items.py" -v
"""
import concurrent.futures
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
PR = os.path.dirname(HERE)
TOOLS = os.path.join(PR, "tools")
WC = os.path.join(PR, "..", "mods", "worlds-collide")
sys.path.insert(0, TOOLS)
import kitpath  # noqa: E402,F401  (the modding kit's tools, when it's this repository's kit/ submodule)
import prdata as P  # noqa: E402
import wc_basedata  # noqa: E402

ROM = not os.path.exists(wc_basedata.PATH)       # the vanilla ROM where the shipped data isn't built
SOURCE = P.VANILLA_ROM if ROM else wc_basedata.PATH
GONE = [16, 17, 66, 115, 136, 151, 188, 212, 213]
# every way WC deals items: shops, chests, Colosseum rewards, the auction, starting junk, an objective's items
MODES = {"shuffled": "-sisr 20 -ccsr 20 -crsr 20 -sj 24 -oa 67.1.1.3.11",
         "tiered": "-sirt -ccrt -crr 100 -ari",
         "scaled": "-ccrs -npi"}


class Seed:
    """What one run of WC deals, read from its ROM."""

    def __init__(self, folder, flags, gone):
        os.makedirs(folder)
        dump, out = os.path.join(folder, "dump.json"), os.path.join(folder, "out.bin")
        env = dict(os.environ, WC_ROMFREE="" if ROM else "1", WC_BASE=wc_basedata.PATH, PYTHONIOENCODING="utf-8",
                   WC_PORT_ABSENT=" ".join(map(str, gone)))
        p = subprocess.run([sys.executable, os.path.join(TOOLS, "wc_run.py"), dump, "-i", SOURCE, "-o", out,
                            "-s", "absent1"] + flags.split(), cwd=WC, env=env, capture_output=True, text=True,
                           encoding="utf-8", errors="replace")
        if p.returncode:
            raise AssertionError(p.stderr[-800:])
        import wc_run
        d = wc_run.read_output(out)
        d = self.rom = d[len(d) % 0x8000:]          # without a copier header
        self.events = json.load(open(dump, encoding="utf-8"))
        self.shops = [list(d[a + 1:a + 9]) for a in range(0x47AC0, 0x47F40, 9)]
        chests = [d[a:a + 5] for a in range(0x2D8634, 0x2D8E5B - 4, 5)]
        self.chests = [c[4] if c[3] & 0x40 else None for c in chests]
        self.coliseum = [d[a + 2] for a in range(0x1FB600, 0x1FBA00, 4)]

        def sale(a):
            if d[a] == 0xB2:
                a = (d[a + 1] | d[a + 2] << 8 | d[a + 3] << 16) + 0x0A0000
            return d[a + 1] if d[a] == 0x80 else None
        self.auction = [sale(a) for a in (0xB5012, 0xB55A4, 0xB56FF, 0xB5C9F)]
        base = os.path.splitext(dump)[0]
        self.scaled = json.load(open(base + "_ccrs.json"))["items"] if os.path.exists(base + "_ccrs.json") else []
        self.objectives = [i for o in json.load(open(base + "_objectives.json", encoding="utf-8")) for i, _ in o["items"]]


@unittest.skipUnless(os.path.exists(SOURCE) and os.path.exists(os.path.join(WC, "wc.py")),
                     "needs the vanilla ROM or the shipped data, and the mods/worlds-collide submodule")
class AbsentItems(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.mkdtemp(prefix="wc_absent_")
        jobs = {(m, bool(g)): (os.path.join(cls.tmp, f"{m}{len(g)}"), f, g) for m, f in MODES.items() for g in ([], GONE)}
        with concurrent.futures.ThreadPoolExecutor(3) as pool:
            cls.seeds = dict(zip(jobs, pool.map(lambda j: Seed(*j), jobs.values())))

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def lists(self, seed, mode):
        out = {"shops": [i for s in seed.shops for i in s], "chests": seed.chests, "auction": seed.auction,
               "scaled": seed.scaled, "objectives": seed.objectives}
        if mode != "scaled":        # rewards WC left alone are the game's own
            out["coliseum"] = seed.coliseum
        return out

    def test_none_is_dealt(self):
        for mode in MODES:
            for what, items in self.lists(self.seeds[mode, True], mode).items():
                self.assertEqual([i for i in items if i in GONE], [], f"{mode}: {what}")

    def test_wc_deals_them_without_the_list(self):
        """The check above means something: without the list each mode deals some."""
        for mode, some in (("shuffled", ("shops", "chests", "coliseum", "auction", "objectives")),
                           ("tiered", ("shops", "chests", "coliseum")), ("scaled", ("shops", "scaled", "auction"))):
            got = self.lists(self.seeds[mode, False], mode)
            for what in some:
                self.assertTrue(any(i in GONE for i in got[what]), f"{mode}: {what}")

    def test_the_rest_of_the_seed_stays(self):
        for mode in MODES:
            a, b = self.seeds[mode, False], self.seeds[mode, True]
            self.assertEqual(a.events, b.events, f"{mode}: rewards and the start party")
            old, new = self.lists(a, mode), self.lists(b, mode)
            for what in old:
                self.assertEqual(len(old[what]), len(new[what]), f"{mode}: {what}")
                self.assertEqual([(x, y) for x, y in zip(old[what], new[what]) if x != y and x not in GONE], [], f"{mode}: {what}")

    def test_no_shop_sells_an_item_twice(self):
        for mode in MODES:
            for a, b in zip(self.seeds[mode, False].shops, self.seeds[mode, True].shops):
                a, b = ([i for i in s if i != 0xFF] for s in (a, b))
                if len(set(a)) == len(a):
                    self.assertEqual(len(set(b)), len(b), f"{mode}: {a} -> {b}")

    def test_starting_junk(self):
        """-sj: as many starting items as without the list, none of them absent (the ROM's AddItem commands)."""
        import re
        runs = lambda s: max((m.group() for m in re.finditer(rb"(?:\x80[\x00-\xff]){20,}", bytes(s.rom[0xC0000:0xD0000]))), key=len)  # noqa: E731
        a, b = (list(runs(self.seeds["shuffled", g])[1::2]) for g in (False, True))
        self.assertEqual(len(a), len(b))
        self.assertEqual([i for i in b if i in GONE], [])


if __name__ == "__main__":
    unittest.main()
