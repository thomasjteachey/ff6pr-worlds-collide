"""Worlds Collide's check NPCs look like their reward (WC re-skins them: the user's playtest,
2026-11-06: "Celes" freed at South Figaro was Relm and should have looked like her).

WC sets a check NPC's sprite to the reward: the reward character (0-13), or for an esper or
item a soldier, imp, merchant or ghost (WC's own random pick), or magicite. wc_run.py records
every sprite WC's events set ({dump}_npcs.json: SNES map, NPC id, sprite); here each such SNES
NPC is paired with the PR map entity (or entities: the PR keeps some NPCs in several event
layers) that shows it, and the seed's copy of that map file shows the reward's PR art
(the entity's asset_id, a mapobject id). A character's art follows WC's -cspr like the
party's (port.port_character_art).

The pairs were found from the SNES NPC's vanilla sprite and position, the PR map group of the
check, and the PR entity showing that character there (2026-11-06; positions agree within a
row where the PR kept the SNES layout). SNES NPCs without a pair keep the PR's art: Baren Falls' Gau, the Serpent Trench Edgar,
the Magitek Factory's others and the Opera House's, Zozo's esper, Mt. Kolts (a palette only), Ebot's
Rock (Gungho's table), Imperial Camp's Cyan, Mobliz's other Terras, Deathgaze's magicite.
"""
import json
import os

import kitpath  # noqa: E402,F401  (the modding kit's tools, when it's this repository's kit/ submodule)
import prdata as P

_M = "Assets/GameAssets/Serial/Res/Map"
PAIRS = {
    # (SNES map, NPC id): [(PR file under pr/vanilla, object id)]  WC module, vanilla character
    (22, 0x18): [(f"map_20030/{_M}/Map_20030/Map_20030/ev_e_0250.json", 36),      # narshe_battle, Banon
                 (f"map_20030/{_M}/Map_20030/Map_20030/ev_e_0256.json", 77),
                 (f"map_20030/{_M}/Map_20030/Map_20030/ev_e_0257.json", 41)],
    (23, 0x1C): [(f"map_20040/{_M}/Map_20040/Map_20040/ev_e_0437.json", 35)],      # lone_wolf, Mog
    (51, 0x19): [(f"map_30011/{_M}/Map_30011/Map_30011_2/ev_e_0018.json", 34)],   # narshe_moogle_defense, Terra
    (58, 0x10): [(f"map_20051/{_M}/Map_20051/Map_20051_13/ev_e_0026.json", 24),   # figaro_castle_wob, Edgar
                 (f"map_20051/{_M}/Map_20051/Map_20051_13/ev_e_0029.json", 25)],
    (64, 0x1A): [(f"map_30621/{_M}/Map_30621/Map_30621_6/ev_e_0672.json", 7)],   # figaro_castle_wor, Gerad in the engine room
    (83, 0x13): [(f"map_20071/{_M}/Map_20071/Map_20071_12/ev_e_0079.json", 14)],  # south_figaro, Celes
    (115, 0x10): [(f"map_20090/{_M}/Map_20090/Map_20090/ev_e_0097.json", 25)],    # gau_father_house, Shadow
    (125, 0x11): [(f"map_30850/{_M}/Map_30850/Map_30850/ev_e_0937.json", 27)],    # doma_wor: Cyan in his dream, fishing,
    (125, 0x13): [(f"map_30850/{_M}/Map_30850/Map_30850/ev_e_0936.json", 26)],    # training,
    (126, 0x14): [(f"map_30851/{_M}/Map_30851/Map_30851_6/ev_e_0938.json", 13)],  # in the bedroom,
    (126, 0x17): [(f"map_30851/{_M}/Map_30851/Map_30851_8/ev_e_0939.json", 22)],  # in the throne room,
    (143, 0x10): [(f"map_30830/{_M}/Map_30830/Map_30830/ev_e_0903.json", 27)],    # on the train,
    (319, 0x10): [(f"map_30841/{_M}/Map_30841/Map_30841_2/ev_e_0934.json", 148)],  # before the mines
    (320, 0x11): [(f"map_30841/{_M}/Map_30841/Map_30841_1/ev_e_0933.json", 148)],  # and in them
    (150, 0x10): [(f"map_20340/{_M}/Map_20340/Map_20340/ev_e_0650.json", 60)],    # mobliz_wor, Terra
    (152, 0x10): [(f"map_30440/{_M}/Map_30440/Map_30440/ev_e_0189.json", 423)],   # phantom_train, the ghost
    (191, 0x10): [(f"map_20131/{_M}/Map_20131/Map_20131_1/ev_e_0285.json", 10),   # kohlingen, Shadow
                  (f"map_20381/{_M}/Map_20381/Map_20381_1/ev_e_0681.json", 10)],
    (208, 0x13): [(f"map_30631/{_M}/Map_30631/Map_30631_5/ev_e_0773.json", 16)],  # owzer_mansion, Relm
    (233, 0x25): [(f"map_20161/{_M}/Map_20161/Map_20161_6/entity_default.json", 13)],  # opera_house_wob, Setzer on the stage
    (240, 0x18): [(f"map_20210/{_M}/Map_20210/Map_20210/ev_e_0405.json", 45)],    # magitek_factory, Setzer in Vector
    (278, 0x10): [(f"map_30791/{_M}/Map_30791/Map_30791_8/ev_e_0865.json", 3)],   # zone_eater, Gogo
    (305, 0x11): [(f"map_20330/{_M}/Map_20330/Map_20330/ev_e_0636_1.json", 167)], # collapsing_house, Sabin
    (313, 0x10): [(f"map_30781/{_M}/Map_30781/Map_30781_2/ev_e_0828.json", 68)],  # phoenix_cave, Locke
    (351, 0x1D): [(f"map_30541/{_M}/Map_30541/Map_30541_9/ev_e_0539.json", 203)], # burning_house, Shadow after the Flame Eater
    (353, 0x12): [(f"map_30761/{_M}/Map_30761/Map_30761_4/ev_e_0744.json", 18)],  # veldt_cave_wor, Shadow
    (353, 0x13): [(f"map_30761/{_M}/Map_30761/Map_30761_4/ev_e_0745.json", 20)],  # veldt_cave_wor, Relm
    (362, 0x13): [(f"map_30700/{_M}/Map_30700/Map_30700/ev_e_0001.json", 72)],    # fanatics_tower, Strago
    (391, 0x16): [(f"map_40034/{_M}/Map_40034/Map_40034/ev_e_0558.json", 43)],    # sealed_gate, Kefka
    (408, 0x11): [(f"map_30811/{_M}/Map_30811/Map_30811_7/entity_default.json", 15)],  # ancient_castle, the queen
    (90, 0x15): [(f"map_30641/{_M}/Map_30641/Map_30641_1/ev_e_0667.json", 6)],    # figaro_castle_wor, Gerad at the pond
}
PAIRS[(22, 0x25)] = PAIRS[(22, 0x18)]                       # narshe_battle's second Banon
for _m, _n in ((371, 0x11), (372, 0x11), (373, 0x10), (375, 0x1C)):   # esper_mountain, Relm in each room
    PAIRS[(_m, _n)] = [(f"map_30561/{_M}/Map_30561/Map_30561_2/ev_e_0547.json", 17),
                       (f"map_30561/{_M}/Map_30561/Map_30561_2/ev_e_0546.json", 28)]

# The SNES's one throne room (map 58) is two PR rooms; the WoR copy (map 260) has no Edgar layer,
# so WC's baseline gives it one: the WoB layer (wc_events.wor_throne_files) made to fit there.
WOB_THRONE = f"map_20051/{_M}/Map_20051/Map_20051_13/ev_e_0029.json"
WOR_THRONE = f"map_20371/{_M}/Map_20371/Map_20371_13/ev_e_0029.json"
PAIRS[(58, 0x10)].append((WOR_THRONE, 25))


def wor_throne_layer(doc):
    """The WoB throne layer as the WoR room needs it: the same room, but its walkable floor is the
    Upper layer (its default layer's objects are in UpperObject), and only Edgar (entity 18): the
    WoB layer's soldier stands below the room's bounds (y 65 of 64) for a story scene."""
    for group in doc.get("layers", []):
        if group.get("name") == "GroundObject":
            group["name"] = "UpperObject"
        group["objects"] = [o for o in group.get("objects", [])
                            if any(p["name"] == "entity_id" and p["value"] == 18 for p in o.get("properties", []))]
    assert [o["id"] for g in doc["layers"] for o in g["objects"]] == [25], "the WoB throne layer changed"
    return doc


# The PR's WoR Kohlingen layer is vanilla Setzer, but WC's baseline replaces it with a copy of
# the WoB check layer. A seed that re-skins that copy must start from the same source too.
KOHLINGEN_WOB = f"map_20131/{_M}/Map_20131/Map_20131_1/ev_e_0285.json"
KOHLINGEN_WOR = f"map_20381/{_M}/Map_20381/Map_20381_1/ev_e_0681.json"
# The drunk before Zozo's pub in the World of Ruin (wc_events.zozo_drunk_files): a layer of his own, from the street's where
# vanilla's lies.
ZOZO_STREET = f"map_30510/{_M}/Map_30510/Map_30510"
ZOZO_PUB_DRUNK = f"{ZOZO_STREET}/ev_wc_zozo_drunk.json"
# Who stands with the bird on Mt. Zozo's cliff when the reward is a character (wc_events.mt_zozo_person_files): the scene's own
# layer and one person more.
ZOZO_CLIFF = f"map_30690/{_M}/Map_30690/Map_30690"
ZOZO_CLIFF_PERSON = f"{ZOZO_CLIFF}/ev_wc_zozo_person.json"
PAIRS[(181, 0x12)] = [(ZOZO_CLIFF_PERSON, 15)]              # mt_zozo, Cyan
# a layer WC adds or replaces -> the game's file the player's setup makes it from (wc_gamedata.make_recipe)
BASES = {KOHLINGEN_WOR: KOHLINGEN_WOB, WOR_THRONE: WOB_THRONE, ZOZO_PUB_DRUNK: f"{ZOZO_STREET}/entity_default.json",
         ZOZO_CLIFF_PERSON: f"{ZOZO_CLIFF}/ev_e_0735.json"}

# the PR's map art (mapobject ids): a PR character's NPC sprite, and WC's other sprites
CHARACTER_NPC = {**{c: 119 + c for c in range(1, 15)}, 15: 136, 16: 140, 17: 139, 31: 141, 33: 138}
# -cspr (character sprites): WC's sprite id -> the PR character whose art it is (0-13 the party, 14 Soldier =
# Biggs/Wedge's, 16 Leo, 17 Banon, 20 Ghost, 21 Kefka; Imp / Esper Terra / Merchant have no PR art of their own and keep
# the character's)
SPRITE_ART = {**{i: i + 1 for i in range(14)}, 14: 31, 16: 16, 17: 15, 20: 17, 21: 33}
WC_SPRITE_NPC = {14: 141, 15: 135, 16: 140, 17: 136, 18: 134, 19: 223, 20: 139, 21: 138, 91: 96}


def files():
    """The PR map files a seed may re-skin (wc_live.managed_files: the plugin swaps them)."""
    return sorted({f for pairs in PAIRS.values() for f, _ in pairs})


def asset_for(sprite, flags):
    """The PR art for a WC NPC sprite; a character's follows -cspr (SPRITE_ART)."""
    if 0 <= sprite <= 13:
        donor = sprite + 1
        if "-cspr" in flags and flags.index("-cspr") + 1 < len(flags):
            ids = [int(x) for x in flags[flags.index("-cspr") + 1].split(".") if x.isdigit()]
            if sprite < len(ids):
                donor = SPRITE_ART.get(ids[sprite], donor)
        return CHARACTER_NPC.get(donor)
    return WC_SPRITE_NPC.get(sprite)


def apply(dump, flags, port_dir, log):
    """Re-skin the paired PR entities in the port's copies of their map files (a file the port
    already wrote, a chest map, is edited in place). Returns the files written."""
    if not os.path.exists(dump):
        return []
    sets = json.load(open(dump, encoding="utf-8")).get("set", [])
    edits = {}                                    # rel -> {object id: asset}
    for r in sets:
        if "sprite" not in r:
            continue                              # a palette alone (no PR equivalent)
        asset = asset_for(r["sprite"], flags)
        pairs = PAIRS.get((r["map"], r["npc"]))
        if asset is None or not pairs:
            continue
        for rel, obj in pairs:
            edits.setdefault(rel, {})[obj] = asset
    written = []
    for rel, objs in sorted(edits.items()):
        dest = os.path.join(port_dir, *rel.split("/"))
        src = dest if os.path.exists(dest) else os.path.join(P.VANILLA, *BASES.get(rel, rel).split("/"))
        with open(src, encoding="utf-8") as f:
            doc = json.load(f)
        if rel == KOHLINGEN_WOR:
            doc["name"] = "ev_e_0681"
            for group in doc.get("layers", []):
                for obj in group.get("objects", []):
                    props = {p["name"]: p for p in obj.get("properties", [])}
                    script = props.get("script_id", {}).get("value")
                    if script == 313:
                        props["entity_id"]["value"] = 9
                        props["script_id"]["value"] = 709
                    elif script == 315:
                        props["action_id"]["value"] = 0
                        props["script_id"]["value"] = 0
        if rel == WOR_THRONE:
            doc = wor_throne_layer(doc)
        n = 0
        for layer in doc.get("layers", []) or []:
            for o in layer.get("objects", []) or []:
                if o.get("id") in objs:
                    for prop in o.get("properties", []):
                        if prop["name"] == "asset_id" and prop["value"] != objs[o["id"]]:
                            prop["value"] = objs[o["id"]]
                            n += 1
        if n:
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            with open(dest, "w", encoding="utf-8") as f:
                f.write(json.dumps(doc, ensure_ascii=False, separators=(",", ":")))
            written.append(rel)
    log(f"check NPCs: {len(written)} map files show their reward ({sum(len(v) for v in edits.values())} entities)")
    return written
