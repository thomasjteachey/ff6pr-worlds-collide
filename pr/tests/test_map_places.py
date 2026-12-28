"""The places the world map names from the start (plugin WcMapPlaces.cs): the ids it leaves out or ties to Figaro Castle's
place are the game's own points for them, and the castle's flags are the ones the checks on the map go by."""
import csv
import os
import re
import sys
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "tools"))
import kitpath  # noqa: E402,F401
import prdata as P  # noqa: E402
import wc_places as W  # noqa: E402

CS = open(os.path.join(HERE, "..", "plugin", "WcPlugin", "WcMapPlaces.cs"), encoding="utf-8").read()


def ids(name):
    return {int(i) for i in re.search(name + r" = new HashSet<int> \{([^}]*)\}", CS).group(1).split(",")}


def flag(name):
    m = re.search(name + r" => Flag\(DataStorage\.Category\.kScenarioFlag(\d), (\d+)\)", CS)
    return f"ScenarioFlag{m.group(1)}", int(m.group(2)), 1


class MapPlacesTest(unittest.TestCase):
    def test_the_castle_is_named_where_the_checks_have_it(self):
        point = {k: v[0] for k, v in W.POINTS.items()}
        self.assertEqual(ids("WobEast"), {point["figaro_castle"]})
        self.assertEqual(ids("WobWest"), {point["figaro_castle_kohlingen"]})
        self.assertLess({point["wor_figaro_castle"], point["wor_ancient_castle"]}, ids("WorEast"))
        self.assertLess({point["wor_figaro_castle_kohlingen"], point["wor_ancient_castle_kohlingen"]}, ids("WorWest"))
        self.assertEqual((flag("WobAtKohlingen"), flag("Surfaced"), flag("WorAtKohlingen")), (W.WOB_WEST, W.SURFACED, W.WOR_WEST))

    @unittest.skipUnless(os.path.exists(os.path.join(P.MASTER, "gps_point.csv")), "needs the game's extracted data")
    def test_the_ids_are_the_games_points(self):
        with open(os.path.join(P.MASTER, "gps_point.csv"), encoding="utf-8-sig", newline="") as f:
            rows = {int(r["id"]): r for r in csv.DictReader(f)}
        blackjack, riverside, esper_world, floating_continent, castle, cave, ancient = 3, 27, 37, 58, 11, 66, 68      # area.csv ids
        areas = lambda name: sorted(int(rows[i]["area_id"]) for i in ids(name))     # noqa: E731
        self.assertEqual(areas("Nowhere"), [blackjack] * 3 + [riverside, esper_world, floating_continent])
        self.assertEqual([areas("WobEast"), areas("WobWest"), areas("UnderSand")], [[castle]] * 3)
        self.assertEqual([areas("WorEast"), areas("WorWest")], [[castle, cave, ancient]] * 2)
        for name in ("WorEast", "WorWest"):
            self.assertEqual(len({(rows[i]["pos_x"], rows[i]["pos_y"]) for i in ids(name)}), 1, f"{name}: one spot")
        both = [i for i, r in rows.items() if int(r["area_id"]) in (castle, cave, ancient)]
        self.assertEqual(sorted(both), sorted(set().union(*(ids(n) for n in ("WobEast", "WobWest", "UnderSand", "WorEast", "WorWest")))),
                         "every point of the castle goes by where it is")


if __name__ == "__main__":
    unittest.main()
