#!/usr/bin/env python3
"""Where each of WC's checks is on the world maps, for the marks on the minimap (WcCheckMarks.cs).

A place names one of the game's own map points (its gps_point.csv: the entrances the world map names), never a
coordinate: resolve() reads the position from the game's table when the bundle is made, and wc_events.write_track
puts it into baseline/wc_track.json. tests/test_wc.py holds every check to a place or a reason, and
each place to the room whose script gives the check's reward.

A check can have several places. The ones that hold now are marked: its world's, and only while its story flags
("when") say so (the castle that moves, the Lone Wolf's two ends).
"""
import csv
import os

import prdata as P

WOB, WOR = 1, 2                    # the game's point groups (gps.csv), and the world maps 1 and 2

# The game's map points by the place they name: gps_point.csv's id, and its area's id (area.csv), which resolve()
# checks: a game update that renumbers the points fails here instead of moving the marks.
POINTS = {
    "narshe": (7, 7), "figaro_castle": (8, 11), "figaro_castle_kohlingen": (9, 11), "south_figaro": (11, 8),
    "gau_father_house": (14, 16), "doma": (15, 18), "kohlingen": (18, 33), "jidoor": (21, 35), "opera_house": (22, 39),
    "tzen": (24, 48), "south_figaro_cave": (33, 10), "mt_kolts": (34, 13), "lete_river": (35, 15),
    "imperial_camp": (36, 17), "phantom_train": (39, 22), "baren_falls": (42, 26), "serpent_trench": (45, 2),
    "zozo": (46, 38), "magitek_factory": (48, 43), "sealed_gate": (50, 63), "burning_house": (51, 56),
    "esper_mountain": (52, 60), "veldt": (54, 76),
    # the World of Ruin
    "wor_tzen": (58, 48), "wor_mobliz": (60, 77), "wor_figaro_castle": (65, 11), "wor_figaro_castle_kohlingen": (66, 11),
    "wor_kohlingen": (67, 33), "wor_opera_house": (74, 39), "wor_narshe": (75, 7), "wor_doma": (76, 18),
    "wor_figaro_cave": (78, 10), "wor_daryl_tomb": (80, 47), "wor_jidoor": (73, 35), "wor_mt_zozo": (82, 31),
    "wor_veldt_cave": (83, 57), "wor_owzer_mansion": (84, 36), "wor_umaro_cave": (87, 46),
    "wor_phoenix_cave": (91, 50), "wor_fanatics_tower": (92, 59), "wor_zone_eater": (93, 45), "wor_ebots_rock": (94, 67),
    "wor_ancient_castle": (97, 68), "wor_ancient_castle_kohlingen": (98, 68), "wor_kefka_tower": (99, 42),
    "wor_veldt": (100, 76),
}
FIRST_WOR_POINT = 55               # the World of Ruin's group starts here (gps_point_group.csv)

# the game's ids of the airships (OwnedTransportationData)
BLACKJACK, FALCON = 4, 5


def at(point, *when):
    return {"point": point, "when": list(when)}


def aboard(ship, why):
    """A check with no place of its own on the map, done from an airship: its mark is on the ship, where it stands."""
    return {"ship": ship, "world": WOB if ship == BLACKJACK else WOR, "when": [], "why": why}


# Figaro Castle's trips (sc_e_0278/0279 in the World of Balance, sc_e_0673/0674/0675 in the World of Ruin)
WOB_WEST, WOB_EAST = ("ScenarioFlag1", 142, 1), ("ScenarioFlag1", 142, 0)     # at Kohlingen's desert, at Figaro's
UNDER, SURFACED = ("ScenarioFlag2", 80, 0), ("ScenarioFlag2", 80, 1)          # the ruined world's castle: still in the sand
WOR_WEST, WOR_EAST = ("ScenarioFlag2", 81, 1), ("ScenarioFlag2", 81, 0)
ENGINE_DONE = ("ScenarioFlag4", 12, 1)      # the Tentacles are beaten: the castle's rooms are free of them
# Narshe's cliff (sc_e_0438/0439): Mog or the Gold Hairpin. The other of the two waits in the World of Ruin
# (the moogles' room, sc_e_0778)
TOOK_HAIRPIN, TOOK_MOG = ("ScenarioFlag1", 216, 1), ("ScenarioFlag1", 215, 1)
NO_CHOICE = (("ScenarioFlag1", 215, 0), ("ScenarioFlag1", 216, 0))

WHEEL = "chosen at the Falcon's wheel: Doom Gaze flies over the whole map"
FLOATING = "reached from the Blackjack's wheel: the Floating Continent has no entrance on the map"

ANCIENT_CASTLE = [at("wor_figaro_cave", UNDER), at("wor_ancient_castle", SURFACED, WOR_EAST),
                  at("wor_ancient_castle_kohlingen", SURFACED, WOR_WEST)]

# wc_events.CHECK_FLAGS's names -> places
PLACES = {
    # the World of Balance
    "whelk": [at("narshe")],
    "narshe_battle": [at("narshe")],
    "narshe_moogle_defense": [at("narshe")],
    "south_figaro": [at("south_figaro")],
    "south_figaro_cave_wob": [at("south_figaro_cave")],
    "mt_kolts": [at("mt_kolts")],
    "lete_river": [at("lete_river")],
    "imperial_camp": [at("imperial_camp")],
    "doma_wob": [at("doma")],
    "phantom_train": [at("phantom_train")],
    "baren_falls": [at("baren_falls")],
    "serpent_trench": [at("serpent_trench")],
    "gau_father_house": [at("gau_father_house")],
    "opera_house_wob": [at("opera_house")],
    "magitek_factory": [at("magitek_factory")],
    "magitek_factory_2": [at("magitek_factory")],
    "magitek_factory_3": [at("magitek_factory")],
    "sealed_gate": [at("sealed_gate")],
    "burning_house": [at("burning_house")],
    "esper_mountain": [at("esper_mountain")],
    "zozo": [at("zozo")],                               # in the World of Ruin WC's drunk lies before the only way up
    "floating_continent": [aboard(BLACKJACK, FLOATING)],
    "floating_continent_2": [aboard(BLACKJACK, FLOATING)],
    "floating_continent_3": [aboard(BLACKJACK, FLOATING)],
    # both worlds
    "tzen": [at("tzen"), at("wor_tzen")],
    "auction_1": [at("jidoor"), at("wor_jidoor")],
    "auction_2": [at("jidoor"), at("wor_jidoor")],
    "kohlingen": [at("kohlingen"), at("wor_kohlingen")],
    "veldt": [at("veldt"), at("wor_veldt")],            # any battle on the Veldt: the game's own point for it
    "figaro_castle_wob": [at("figaro_castle", WOB_EAST), at("figaro_castle_kohlingen", WOB_WEST),
                          at("wor_figaro_cave", ENGINE_DONE, UNDER),
                          at("wor_figaro_castle", ENGINE_DONE, SURFACED, WOR_EAST),
                          at("wor_figaro_castle_kohlingen", ENGINE_DONE, SURFACED, WOR_WEST)],
    "lone_wolf": [at("narshe", *NO_CHOICE), at("wor_narshe", TOOK_HAIRPIN)],
    "lone_wolf_2": [at("narshe", *NO_CHOICE), at("wor_narshe", TOOK_MOG)],
    # the World of Ruin
    "figaro_castle_wor": [at("wor_figaro_cave")],
    "ancient_castle": ANCIENT_CASTLE,
    "ancient_castle_dragon": ANCIENT_CASTLE,
    "tritoch": [at("wor_narshe")],
    "narshe_wor": [at("wor_narshe")],
    "narshe_wor_2": [at("wor_narshe")],
    "narshe_dragon": [at("wor_narshe")],
    "umaro_cave": [at("wor_umaro_cave")],
    "collapsing_house": [at("wor_tzen")],
    "mobliz_wor": [at("wor_mobliz")],
    "daryl_tomb": [at("wor_daryl_tomb")],
    "owzer_mansion": [at("wor_owzer_mansion")],
    "opera_house_dragon": [at("wor_opera_house")],
    "doma_wor": [at("wor_doma")],
    "doma_wor_throne": [at("wor_doma")],
    "doma_wor_3": [at("wor_doma")],
    "mt_zozo": [at("wor_mt_zozo")],                     # WC sells the Rust-Rid in the World of Ruin only
    "mt_zozo_dragon": [at("wor_mt_zozo")],
    "phoenix_cave": [at("wor_phoenix_cave")],
    "phoenix_cave_dragon": [at("wor_phoenix_cave")],
    "fanatics_tower": [at("wor_fanatics_tower")],
    "fanatics_tower_2": [at("wor_fanatics_tower")],
    "fanatics_tower_dragon": [at("wor_fanatics_tower")],
    "zone_eater": [at("wor_zone_eater")],
    "ebots_rock": [at("wor_ebots_rock")],
    "veldt_cave_wor": [at("wor_veldt_cave")],
    "kefka_tower": [at("wor_kefka_tower")],
    "kefka_tower_dragon_g": [at("wor_kefka_tower")],
    "kefka_tower_dragon_s": [at("wor_kefka_tower")],
    "doom_gaze": [aboard(FALCON, WHEEL)],
}


def points(master=None):
    """The game's map points: {id: (world, x, y, area id)}, x and y in the map picture's own 800 x 800 units."""
    out = {}
    with open(os.path.join(master or P.MASTER, "gps_point.csv"), encoding="utf-8-sig", newline="") as f:
        for r in csv.DictReader(f):
            i = int(r["id"])
            out[i] = (WOB if i < FIRST_WOR_POINT else WOR, int(r["pos_x"]), int(r["pos_y"]), int(r["area_id"]))
    return out


def resolve(check, table):
    """A check's places as wc_track.json has them: [{world, x, y}] or [{world, ship}], with "when" [[flag set 1-4, index,
    value]] where the place depends on the story. table: points()."""
    out = []
    for p in PLACES[check]:
        if "ship" in p:
            e = {"world": p["world"], "ship": p["ship"]}
        else:
            i, area = POINTS[p["point"]]
            world, x, y, got = table[i]
            assert got == area, f"the game's map point {i} is area {got} now, not {area} ({p['point']})"
            e = {"world": world, "x": x, "y": y}
        if p["when"]:
            e["when"] = [[int(name[len("ScenarioFlag"):]), index, value] for name, index, value in p["when"]]
        out.append(e)
    return out
