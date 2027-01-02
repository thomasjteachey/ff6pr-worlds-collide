"""Worlds Collide's event changes as PR event scripts (static: the same for every seed).

Per-seed choices (start party, each check's reward) stay out of the scripts: a script calls
SysCall "WC:<name>" and the plugin (WcPlugin/WcEvents.cs) does the seed's part, reading the
active seed's wc_seed.json. These files ship in the WorldsCollide Magicite folder
(wc_live.write_baseline).

Changes so far (WC's own flags: ScenarioFlag4 0-131, unused by vanilla scripts; WC_GAME = 0):
 * New Game (sc_e_0001, the opening on the cliff): with a WC seed active the plugin sets up
   WC's start (the seed's party, gil/items/espers) and the game begins on the
   Blackjack's deck in the World of Balance, airship parked outside Narshe (WC event/start.py).
   Without a seed, or in the title's attract demo, the vanilla opening runs.
 * Tzen's esper seller (WC event/tzen.py; sc_e_0427 WoB, sc_e_0640 WoR, sc_map_20190): there
   from the start; the seed's reward for the seed's price in each world (WC:offer / WC:pay /
   WC:reward); buying it sets the check's flag and both vanilla "bought" flags.
 * Ancient Castle's stone queen (WC event/ancient_castle.py, sc_e_0890): the seed's reward instead
   of Raiden, if the gate character (Edgar) has been recruited (with -cg).
 * Gau's father's house (WC event/gau_father_house.py, sc_map_20090 / sc_e_0097): the NPC is
   there until the check is done (gate Shadow); talking gives the seed's reward.
 * Kohlingen's inn (WC event/kohlingen.py, sc_map_20131_1 / sc_map_20381_1 / sc_e_0285): the NPC
   is there until the check is done (gate Setzer); the PR's two world-specific copies both match
   the SNES's shared inn map.
 * Recruit scenes as checks (`talk_reward`): talking gives the seed's reward at once if the gate
   is met (WC strips these cutscenes): Owzer's Mansion (sc_e_0775), the Zone Eater's Gogo
   (sc_e_0865), Mt. Zozo's Cyan (sc_e_0735), Umaro's cave (sc_e_0790; the carving's Midgardsormr
   is left out, `skip`).
 * Post-boss checks (`gate_at` on the scene that starts the fight, `reward_at` on the vanilla join
   or done flag after it): Esper Mountain (sc_e_0547 / _1), Figaro Castle WoR's engine room
   (sc_e_0672 / _1), Tzen WoR's collapsing house (sc_map_20330 / sc_e_0639). Narshe WoR's weapon
   shop (sc_e_0873): the smith gives the seed's first reward. With character gating the vanilla
   character of each scene has joined already when its gate is open, so the vanilla joins left
   in the scenes are harmless.
 * The Magitek Factory's first reward (WC: Ifrit / Shiva): either magicite pickup (sc_e_0399 /
   sc_e_0400) gives it and both disappear; the second after Number 024 (magitek_024), the third
   at the tubes' end (magitek_tubes).
 * The airships' wheels (WC event/airship.py): the Blackjack's adds "Fly to the World of Ruin",
   the Falcon's "Fly to the World of Balance"; the plugin puts the other airship where this one
   is (WC:to_wor / WC:to_wob) and the party flies on in the other world. "After obtaining the
   Falcon" (ScenarioFlag2 97) and "after the collapse" (ScenarioFlag2 41: the merged WoB/WoR towns
   show their WoR state) are set in the WoR and cleared in the WoB, as WC does with IN_WOR /
   GOT_FALCON. The Falcon's also offers "Search the skies" (Doom Gaze's fight, gate Setzer)
   until Doom Gaze's check is done. The airships' unequip NPCs also change the party (WC's
   "Change party members.") and, with -eu, unequip Umaro too.
 * Tritoch (WC event/tritoch.py, sc_e_0780_1): the seed's reward after the battle.
 * Zozo (WC event/zozo.py, sc_map_30511_12 / sc_e_0303): only Ramuh at the top (gate Terra; the World of Balance only); his
   scene gives the seed's reward. (WC also randomizes the clock puzzle: not ported, the PR's clock
   and its hints stay vanilla, so they still agree.)
 * Story scenes outside the checks (story_scenes, NO_SCENE_LAYERS): not placed or skipped where
   they start (the Blackjack's engine room, Doma's poisoning, Esper Mountain's espers...); the
   Magitek Factory's end as WC's (magitek_tubes, magitek_escape). tools/wc_scene_audit.py lists
   the scenes and vanilla joins a WC game can still reach.

  .venv/Scripts/python tools/wc_events.py OUT_DIR     (writes the scripts, prints a summary)
"""
import copy
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import kitpath  # noqa: E402,F401  (the modding kit's tools, when it's this repository's kit/ submodule)
import pr_script as S  # noqa: E402
import prdata as P  # noqa: E402

BLACKJACK, FALCON = 4, 5   # transportation ids
WOB_MAP, WOR_MAP = 1, 2    # Map_10010 / Map_10020
DECK_MAP = 119             # Map_20170, the Blackjack's deck (Falcon's: 268, Map_20390)
NARSHE_PARK = (84, 34)     # WC parks the airship here (SNES and PR world tiles agree)
LETE_WASHUP = (161, 37)    # PR WoB point 35 (SNES WC's corresponding tile is 93, 41)
BAREN_LANDING = (192, 105)  # player tile on arrival at PR WoB point 37
FIGARO_CAVE_CASTLE_SIDE = (73, 95)  # PR WoB point 3, out of South Figaro's cave by the castle (SNES WC: 73, 94)
FIGARO_CAVE_TOWN_SIDE = (75, 104)   # PR WoB point 4, out by the town (SNES WC: 75, 103)
WC_VAR = 6                 # map-local variable the plugin sets to 1 when it ran WC's start

# WC's own flags live in ScenarioFlag4 0-131, which no vanilla script sets or tests (saved with
# the game like every story flag)
WC_FLAGS = "ScenarioFlag4"
WC_GAME = 0                # this save is a Worlds Collide game (set by WC's start)

# PR story flags (tools/pr_flags.py) for WC's SNES event bits
GOT_FALCON = ("ScenarioFlag2", 97)   # "after obtaining the Falcon": WC sets IN_WOR + GOT_FALCON in the WoR
COLLAPSED = ("ScenarioFlag2", 41)    # "after the world's collapse": the PR's merged WoB/WoR towns (40
                                     # maps: Narshe, Figaro...) show their WoR state with it = IN_WOR
# The places the map menu names (ScenarioFlag4 132 up = gps_point.csv's map_flag 900 up). One flag serves both worlds;
# never a WC flag.
NARSHE_KNOWN = ("ScenarioFlag4", 132)
CASTLE_EAST = ("ScenarioFlag4", 133)     # Figaro Castle in its own desert
CASTLE_WEST = ("ScenarioFlag4", 134)     # Figaro Castle in Kohlingen's desert
CASTLE_CAVE = ("ScenarioFlag4", 206)     # the World of Ruin: under the sand, reached through the cave

# each check's done flag (WC's FinishCheck): WC_FLAGS index, by WC event module
CHECK_FLAGS = {
    "tzen": 1,
    "ancient_castle": 2,
    "gau_father_house": 3,
    "kohlingen": 4,
    "tritoch": 5,
    "zozo": 6,
    "owzer_mansion": 7,
    "zone_eater": 8,
    "mt_zozo": 9,
    "umaro_cave": 10,
    "esper_mountain": 11,
    "figaro_castle_wor": 12,
    "collapsing_house": 13,
    "narshe_wor": 14,
    "magitek_factory": 15,      # its first reward (Ifrit/Shiva); 2nd: Number 024 (29), 3rd: the tubes (20)
    "doma_wor": 16,             # Cyan wakes (WC's reward 1)
    "doma_wor_throne": 17,      # the throne (reward 2); the dream's Three Stooges (reward 3): doma_wor_3 (30)
    "mobliz_wor": 18,
    "doom_gaze": 19,
    "magitek_factory_3": 20,    # the factory's third reward (the tube espers' scene); 2nd = Number 024: magitek_factory_2 (29)
    "lone_wolf": 21,            # Mog after the chase (reward 1)
    "lone_wolf_2": 22,          # the Gold Hairpin's place (reward 2)
    "daryl_tomb": 23,
    "baren_falls": 24,          # where Gau is met and named after the falls
    "south_figaro": 25,
    "figaro_castle_wob": 26,
    "mt_kolts": 27,
    "narshe_wor_2": 28,         # the smith's second reward (WC: a guard in the mines gives it; here: the smith)
    "magitek_factory_2": 29,    # after Number 024
    "doma_wor_3": 30,           # the dream's Three Stooges
    "veldt": 31,                # Gau's dried-meat scene
    "fanatics_tower": 32,       # Strago at the tower's foot (reward 1)
    "fanatics_tower_2": 33,     # the top's treasure (reward 2)
    "ebots_rock": 34,
    "burning_house": 35,
    "whelk": 36,
    # WC's 8 dragons (event/eight_dragons.py: one item each, in its reward order)
    "narshe_dragon": 37, "mt_zozo_dragon": 38, "opera_house_dragon": 39, "kefka_tower_dragon_g": 40,
    "kefka_tower_dragon_s": 41, "ancient_castle_dragon": 42, "phoenix_cave_dragon": 43, "fanatics_tower_dragon": 44,
    "auction_1": 45,            # WC's reward1 (10,000 gil in WC): the Zona Seeker's sale
    "auction_2": 46,            # WC's reward2 (20,000): the Golem's
    "kefka_tower": 47,          # after the Ultima Buster (WC: Atma, "Cell Beast")
    "floating_continent": 48,   # Shadow's join on arrival (reward 1)
    "floating_continent_2": 49, # after the Ultima Weapon (reward 2)
    "floating_continent_3": 50, # the escape, on the Blackjack's deck (reward 3)
    "veldt_cave_wor": 51,       # after the Behemoth King
    "lete_river": 52,           # after Ultros on the raft
    "sealed_gate": 53,          # instead of Terra rejoining at the gate
    "serpent_trench": 54,       # on arrival at Nikeah
    "phantom_train": 55,        # after the Phantom Train
    "south_figaro_cave_wob": 56,  # after the Tunnel Armor
    "doma_wob": 57,             # after the siege's Captain
    "phoenix_cave": 58,         # at Locke's chest in the end room
    "narshe_battle": 59,        # after Kefka at Narshe
    "opera_house_wob": 60,      # after Ultros at the opera
    "imperial_camp": 61,        # after Cyan's third fight
    "narshe_moogle_defense": 62,  # after the Marshal
}
MOOGLE_OFFERED = 130       # ScenarioFlag4: Arvis's moogle-defense offer was accepted
# WC's own check names (its Track menu, constants/objectives/condition_bits.py) for each ported check
TRACK_NAMES = {
    "tzen": "Tzen Thief", "ancient_castle": "Ancient Castle", "gau_father_house": "Gau's Father's House",
    "kohlingen": "Kohlingen Cafe", "tritoch": "Tritoch Cliff", "zozo": "Zozo Tower", "owzer_mansion": "Owzer's Mansion",
    "zone_eater": "Zone Eater", "mt_zozo": "Mt. Zozo", "umaro_cave": "Umaro's Cave", "esper_mountain": "Esper Mountain",
    "figaro_castle_wor": "Figaro Castle Engine", "collapsing_house": "Collapsing House",
    "narshe_wor": "Narshe Weapon Shop", "narshe_wor_2": "Narshe Weapon Shop Mines",
    "magitek_factory": "Magitek Factory Trash", "magitek_factory_2": "Magitek Factory Guard",
    "magitek_factory_3": "Magitek Factory Finish", "doma_wor": "Doma Dream Awaken", "doma_wor_throne": "Doma Dream Throne",
    "doma_wor_3": "Doma Dream Door", "mobliz_wor": "Mobliz Attack", "doom_gaze": "Search The Skies",
    "lone_wolf": "Lone Wolf Chase", "lone_wolf_2": "Lone Wolf Moogle Room", "daryl_tomb": "Daryl's Tomb",
    "baren_falls": "Baren Falls", "south_figaro": "South Figaro Prisoner", "figaro_castle_wob": "Figaro Castle Throne",
    "mt_kolts": "Mt. Kolts", "veldt": "Veldt", "fanatics_tower": "Fanatic's Tower Follower",
    "fanatics_tower_2": "Fanatic's Tower Leader", "ebots_rock": "Ebot's Rock", "burning_house": "Burning House",
    "whelk": "Whelk Gate",
    "narshe_dragon": "Narshe Dragon", "mt_zozo_dragon": "Mt. Zozo Dragon", "opera_house_dragon": "Opera House Dragon",
    "kefka_tower_dragon_g": "Kefka's Tower Dragon G", "kefka_tower_dragon_s": "Kefka's Tower Dragon S",
    "ancient_castle_dragon": "Ancient Castle Dragon", "phoenix_cave_dragon": "Phoenix Cave Dragon",
    "fanatics_tower_dragon": "Fanatic's Tower Dragon",
    "auction_1": "Auction 1", "auction_2": "Auction 2", "kefka_tower": "Kefka's Tower Cell Beast",
    "floating_continent": "Floating Cont. Arrive", "floating_continent_2": "Floating Cont. Beast",
    "floating_continent_3": "Floating Cont. Escape", "veldt_cave_wor": "Veldt Cave", "lete_river": "Lete River",
    "sealed_gate": "Sealed Gate", "serpent_trench": "Serpent Trench", "phantom_train": "Phantom Train",
    "south_figaro_cave_wob": "South Figaro Cave", "doma_wob": "Doma Siege", "phoenix_cave": "Phoenix Cave",
    "narshe_battle": "Narshe Battle", "opera_house_wob": "Opera House Disruption", "imperial_camp": "Imperial Camp",
    "narshe_moogle_defense": "Narshe Moogle Defense",
}
RECRUITED = 100            # + character status id (1-14): joined in this WC game (the plugin sets these)
SCRATCH = 131              # the plugin's answer to WC:gate (1 = the check may be done)
# One-time repairs of old saves. Until 2026-12-26 they were ScenarioFlag4 132-134, which are the game's own map point
# flags (gps_point.csv's map_flag 900-902): see NARSHE_KNOWN and CASTLE_EAST above.
LETE_AIRSHIP_REPAIRED = 87     # for saves made after the old airship-less river exit
COLLAPSING_HOUSE_REPAIRED = 88 # a field-control reset for saves made by the old short ending
MT_KOLTS_REPAIRED = 89         # a map reload for saves with vanilla Vargas-scene puppets left behind
FIGARO_CASTLE_SEEN = 90        # the party has been to Figaro Castle: the map menu may name it (castle_map_points)
FIGARO_CAVE_INSIDE = 86    # in South Figaro cave's castle-side room: its ledge brings the Blackjack (south_figaro_cave_ledge)
ARRIVE = 127               # a check's end changes map: the map's own script puts the party on SNES WC's cell (arrive_on_entry)
PICK_PARTY = 99            # the plugin's answer to WC:reward: 1 = a character joined (the party pick follows)
REWARD_LINE = 129          # the plugin's: a reward given in a battle; the battle script shows its line
PARTY_MENU = "\u30d1\u30fc\u30c6\u30a3\u7de8\u6210\uff1a\uff11\u30d1\u30fc\u30c6\u30a3"   # the PR's party select, one party
AIRSHIP_PARTY_CHOICE = "WC_AIRSHIP_PARTY"
# the unequip services in WC's words: under WC's "What do you need?" the PR's answers to its own
# "Need to unequip some party members?" (E0345_00_120_c_01/02) don't say they unequip
AIRSHIP_UNEQUIP_RESERVE_CHOICE = "WC_AIRSHIP_UNEQUIP_RESERVE"
AIRSHIP_UNEQUIP_ALL_CHOICE = "WC_AIRSHIP_UNEQUIP_ALL"
SKIES_PENDING = 128        # ScenarioFlag4: (Search the skies.)'s deck fight is on; the wheel's script, its follow-up, ends it
# Off for 0.6.10 (2026-11-21, lean coordinator): wc-11's search_skies run lost the game both times as the fight started
# (log ends at "[wc] battle: party 464 -> 20063"; build/test_logs/20261121-122657_wc10-search_skies.log). Not the sky
# background copy: wc-12 (22:48) with no copy (party 464 -> 488, bg 19) died the same way
# (build/test_logs/20261121-224822_wc11-search_skies.log). Suspect this script's path: ChangeMap sc_e_FAoutboard_1,
# デスゲイズ配置, boarding the Falcon (乗り物に乗る) and the bird's-eye view on the deck map, then the battle. Back on for 0.6.11
# with the fight started on the deck instead (falcon_helm).
SEARCH_THE_SKIES = True
DOOM_GAZE_PARTY = 464      # the PR's Doom Gaze fight (sc_e_0964's EncountBoss; WcBattles swaps in the seed's boss)
# the airship unequip NPC's two services (the PR's Current.RemoveEquipmentReserveMember / AllMember)
UNEQUIP_RESERVE = "控えメンバーの装備を外す"   # those not in the party
UNEQUIP_ALL = "全員の装備を外す"                                 # all members

# story flags WC's start sets (its event modules' init_event_bits), as PR flags
START_FLAGS = [
    ("ScenarioFlag2", 172),   # GOT_ODIN + no Odin statue (ancient_castle.py): the PR's "got Odin"
    ("ScenarioFlag1", 159),   # the opera's stage ready (its trigger: the performance, WC's "Perform In
    ("ScenarioFlag1", 166),   # Opera" quest, opera_performance) + the letter read (the disruption check)
    # WC's start-of-game state (event/start.py and each event's init_event_bits), the PR flags
    # that play the same role (research 2026-11-05; flags that start a story sequence or close a
    # check's place left out: SF1 12-14, 64, 136-138, 178, 194, 207, 225; SF2 2, 19, 28):
    ("ScenarioFlag1", 7),     # no save point tutorial
    ("ScenarioFlag1", 8),     # Narshe's mine door open (Biggs/Wedge's scene done)
    ("ScenarioFlag1", 10), ("ScenarioFlag1", 11),   # Narshe's opening over (no raid battles, no frozen esper scene)
    ("ScenarioFlag1", 68), ("ScenarioFlag1", 69),   # Terra's scenario over (Arvis' house, the cave's soldier)
    ("ScenarioFlag1", 26), ("ScenarioFlag1", 98),   # South Figaro cave's Figaro side open, no spring line
    ("ScenarioFlag1", 27), ("ScenarioFlag1", 58), ("ScenarioFlag1", 61),   # South Figaro: Shadow, Celes found, clock
    ("ScenarioFlag1", 42), ("ScenarioFlag1", 47),   # Banon met, the hideout open: the Lete River raft reachable
    ("ScenarioFlag1", 135),   # Sabin's scenario over (no mountain on the walk to Nikeah)
    ("ScenarioFlag1", 158),   # the opera's overture seen: the impresario's disruption trigger; no Shadow leaving at Narshe
    ("ScenarioFlag1", 201),   # no Setzer coin toss in the cabin (it grounds the Blackjack)
    ("ScenarioFlag1", 212),   # the Lone Wolf chase on Narshe's cliffs
    ("ScenarioFlag3", 34),    # no free Genji Glove
    ("ScenarioFlag3", 36),    # no chocobo tutorial
    ("ScenarioFlag3", 68),    # Terra and Locke reached Figaro Castle (sc_e_0024): the WoB world map
                              # (and sc_map_30030) play Terra's theme, not Narshe's (wob_world_map)
    ("ScenarioFlag2", 1), ("ScenarioFlag2", 9),     # Gestahl's dinner over: Albrook's port, Tzen, Maranda freed; no Leo at Albrook
    ("ScenarioFlag2", 23),    # Esper Mountain's statue scene seen
    ("ScenarioFlag2", 209), ("ScenarioFlag2", 210), ("ScenarioFlag2", 211), ("ScenarioFlag2", 212),   # Shadow's dreams
    ("ScenarioFlag2", 60), ("ScenarioFlag2", 61), ("ScenarioFlag2", 62), ("ScenarioFlag2", 63), ("ScenarioFlag2", 64),
    ("ScenarioFlag2", 98), ("ScenarioFlag2", 99),   # Mobliz WoR up to the last Phunbaba
    ("ScenarioFlag2", 201), ("ScenarioFlag2", 202), # Ebot's Rock open
    ("ScenarioFlag2", 171),   # the Ancient Castle found (no flashback at the entrance)
    ("ScenarioFlag2", 137),   # the moogle room in the WoR
    ("ScenarioFlag2", 103),   # Rust-Rid for sale in Zozo (in the World of Ruin only: mt_zozo_way_in)
    # Figaro Castle in the WoR (WC event/figaro_castle_wor.py, nikeah.py: the robbers' boat boarded,
    # the thieves at the cave's turtle): Gerad met at Nikeah, the ferry, South Figaro, the cave cleared
    ("ScenarioFlag2", 72), ("ScenarioFlag2", 73), ("ScenarioFlag2", 74), ("ScenarioFlag2", 75),
]

# text the scripts show (story_mes_en; empty speaker in story_cha_en). WC_REWARD is set by
# the plugin before each reward line (WC:reward).
MESSAGES = {
    "WC_AIRSHIP_SERVICE": "What do you need?",
    AIRSHIP_PARTY_CHOICE: "Change party members.",
    AIRSHIP_UNEQUIP_RESERVE_CHOICE: "Unequip those not in party.",   # WC event/airship.py
    AIRSHIP_UNEQUIP_ALL_CHOICE: "Unequip all members.",
    "WC_HELM_WOR": "(Fly to the World of Ruin.)",
    "WC_HELM_WOB": "(Fly to the World of Balance.)",
    "WC_HELM_SKIES": "(Search the skies.)",
    "WC_REWARD": "<CT>Obtained a reward!",
    "WC_MOOGLE_ASK": "Kupo! The Empire is attacking the mines! Will you help the moogles?",
    "WC_MOOGLE_YES": "(Defend the mines.)",
    "WC_MOOGLE_NO": "(Not now.)",
    "WC_KT_ASK": "The way to Kefka is open. Go straight to him?",
    "WC_KT_YES": "(Straight to Kefka.)",
    "WC_KT_NO": "(Climb the tower.)",
    "WC_UMARO_CLIFF": "There's an opening in the cliff.",
    # WC event/burning_house.py with -cg (dialog 1936: "You're strangers... 100000000 GP"), in the
    # PR's own words for the stranger's price (E0429_00_184_a_01)
    "WC_THAMASA_INN": "You're outsiders... It's gonna cost you 100,000,000 gil if you wanna stay here.",
    # WC event/figaro_castle_wor.py with -cg (dialog 2379)
    "WC_SIEGFRIED_WAIT": "Pretty dangerous from here on. Wait here.",
    # WC event/narshe_battle.py (dialog 878, over the Mog tutorial)
    "WC_NARSHE_ALLY": "Hurry! Find another ally!",
    "WC_WELL_DONE": "Well done.",
    # WC event/ebots_rock.py (dialogs 2881, 2879), with the PR's name for the coral
    "WC_CORAL_ASK": "Hand over some coral?",
    "WC_CORAL_YES": "(Sure.)",
    "WC_CORAL_NO": "(I don't think so.)",
    "WC_CORAL_MORE": "Muurp... That was great. <WAIT00>Bring me some more!!",
}
NOT_ENOUGH_GIL = "S9999_999_a_12"


def flag(f, i):
    return S.op("SetFlag", i=[i], s=[f])


def reset(f, i):
    return S.op("ResetFlag", i=[i], s=[f])


def if_flag(f, i, value, target):
    return S.op("Branch", i=[i, value, target], s=[f, EQ, "imm"])


def opening():
    """sc_e_0001: its first SysCall (the attract-demo flag) moves into an added block that runs
    WC's start when a seed is active (else back to the vanilla opening)."""
    sc = S.load("sc_e_0001")
    ms = sc["Mnemonics"]
    demo = ms[1]["operands"]["sValues"][0]
    assert ms[1]["mnemonic"] == "SysCall" and demo == ADVERTISE_DEMO, "opening changed"
    S.hook(sc, 1, "wc_start", [
        S.op("SysCall", s=[demo]),
        # WC:start decides: a seed is active and New Game was picked on the title (the vanilla
        # script's map-local 7 is 1 for the title's attract demo, 0 for a New Game; an earlier
        # version of this hook had it backwards and skipped WC's start on every real New Game)
        S.op("SysCall", s=["WC:start"]),
        S.op("Branch", i=[WC_VAR, 0, 1], s=["MapLocalVariable", EQ, "imm"]),  # no seed: vanilla from index 2
        flag(WC_FLAGS, WC_GAME),
    ] + [flag(*f) for f in START_FLAGS] + [
        S.op("SysCall", s=[LEAVE + TERRA]),          # the opening's party (Terra, Biggs, Wedge) leaves
        S.op("SysCall", s=[LEAVE + BIGGS]),
        S.op("SysCall", s=[LEAVE + WEDGE]),
        S.op("SysCall", s=["WC:party"]),              # the seed's starting characters join
        S.op("SetVehicle", i=[BLACKJACK, WOB_MAP, NARSHE_PARK[0], NARSHE_PARK[1], 0, 0]),
        S.op("ChangeMap", i=[DECK_MAP, 1, 0, 0, 1, 0], s=["sc_e_BJinboard_1"]),
        S.op("Exit"),
    ])
    return sc


EQ = "\uff1d"
ADVERTISE_DEMO = "\u30a2\u30c9\u30d0\u30bf\u30a4\u30ba\u30c7\u30e2\u30d5\u30e9\u30b0\u3092\u8a2d\u5b9a"
LEAVE = "\u30e1\u30f3\u30d0\u30fc\u96e2\u8131\uff1a"   # "member leaves: "
TERRA, BIGGS, WEDGE = "\u30c6\u30a3\u30ca", "\u30d3\u30c3\u30af\u30b9", "\u30a6\u30a7\u30c3\u30b8"
GPS_TO_PLAYER = "GPS\u306e\u5bfe\u8c61\u3092\u30d7\u30ec\u30a4\u30e4\u30fc\u306b"


def selection(choice, target):
    return S.op("Branch", i=[0, choice, target], s=["MessageSelection", EQ, "imm"])


def wheel(sc, at, lift_off, nothing, pose, choice_key, call, world_flags, to_map, arrive, extra=None, third=None):
    """A deck's wheel: the vanilla code at `at` (just after the label 通常時) moves into a block
    that, in a WC game, offers (Take the wheel.) / <choice_key> / (Never mind.). extra = (choice
    key, jump target, gate module, done check): one more choice first while the gate is met and
    the check isn't done (the Floating Continent). third = (choice key, gate module, done check,
    ops): one more choice after <choice_key>, on the same terms, whose ops (in this block) run
    when it is picked (Doom Gaze's Search the skies, WC's order: Lift-off / World of Balance /
    Search The Skies / Not just yet)."""
    first = []
    if extra:
        key, target, module, done = extra
        first = [
            if_flag(WC_FLAGS, CHECK_FLAGS[done], 1, "@plain"),
        ] + gate(module, "@plain") + [
            S.op("Select", s=[key, "E0412_00_119_c_01", choice_key, "E0412_00_119_c_02"]),
            selection(0, target),
            selection(1, lift_off),
            selection(2, "@switch"),
            S.op("Jump", i=[nothing]),
            S.label("plain"),
        ]
    tail = []
    if third:
        key, module, done, ops = third
        first += [
            if_flag(WC_FLAGS, CHECK_FLAGS[done], 1, "@two"),
        ] + gate(module, "@two") + [
            S.op("Select", s=["E0412_00_119_c_01", choice_key, key, "E0412_00_119_c_02"]),
            selection(0, lift_off),
            selection(1, "@switch"),
            selection(2, "@third"),
            S.op("Jump", i=[nothing]),
            S.label("two"),
        ]
        tail = [S.label("third")] + ops
    S.hook(sc, at, "wc_helm", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),                         # not a WC game: vanilla
    ] + first + [
        S.op("Select", s=["E0412_00_119_c_01", choice_key, "E0412_00_119_c_02"]),
        selection(0, lift_off),                                              # take the wheel
        selection(1, "@switch"),
        S.op("Jump", i=[nothing]),                                           # never mind
        S.label("switch"),
        S.op("Call", i=[pose]),                                              # the deck's lift-off pose
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        S.op("SysCall", s=[call]),                                           # the other airship goes here
    ] + world_flags + [
        S.op("SysCall", s=[GPS_TO_PLAYER]),
        S.op("ChangeMap", i=[to_map, 1, 0, 0, 1, 0], s=[arrive]),
        S.op("Exit"),
    ] + tail)


def blackjack_helm():
    """The Blackjack's wheel (sc_e_BJoutboard, WoB): (Fly to the World of Ruin.) (WC
    event/airship.py: Lift-off / World of Ruin / Not just yet), and (Head to the Floating
    Continent.) once Shadow is found (WC event/floating_continent.py), any party size (vanilla:
    exactly three, [86])."""
    sc = S.load("sc_e_BJoutboard")
    ms = sc["Mnemonics"]
    assert [ms[i]["label"] for i in (6, 16, 111, 113)] == ["\u901a\u5e38\u6642", "\u767a\u9032\u3059\u308b",
                                                           "\u306a\u306b\u3082\u3057\u306a\u3044",
                                                           "\u767a\u9032\u3059\u308b\u30d1\u30da\u30c3\u30c8"], "Blackjack wheel changed"
    assert ms[22]["label"] == "\u9b54\u5927\u9678\u3078\u5411\u304b\u3046" and ms[86]["mnemonic"] == "BranchByNumOfMember", \
        "Blackjack wheel's Floating Continent path changed"
    wheel(sc, 7, lift_off=16, nothing=111, pose=113, choice_key="WC_HELM_WOR", call="WC:to_wor",
          world_flags=[flag(*GOT_FALCON), flag(*COLLAPSED)], to_map=WOR_MAP, arrive="sc_e_FAoutboard_1",
          extra=("E0559_00_119_c_01", 22, "floating_continent", "floating_continent_3"))
    S.hook(sc, 86, "wc_any_party", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[94]),
    ])
    # WC enters the trip after Setzer's "Let's find a way onto that thing!" (its wheel jumps to
    # CA/581A, past dialog $084D) and removes "Let's form a party of three!" with the 3-member
    # check (CA/582A-5839): the party menu takes up to four and neither line shows
    assert [ms[i]["operands"]["sValues"][0] for i in (24, 25)] == ["E0560_00_119_a_01", "E0560_00_119_a_02"], \
        "Floating Continent lines moved"
    wc_jump(sc, 24, 25)
    return sc


def falcon_helm():
    """The Falcon's wheel (sc_e_FAoutboard, WoR): (Fly to the World of Balance.), and Doom Gaze's
    (Search the skies.) while its gate is met (WC: Setzer recruited, with -cg) and Doom Gaze isn't
    beaten (WC event/airship.py doom_gaze_mod: the wheel's 3rd choice until DEFEATED_DOOM_GAZE; here
    until the check's flag, which his reward sets). Picked: the PR's Doom Gaze fight (sc_e_0964's
    EncountBoss) starts on the deck, as WC fights him, with SKIES_PENDING set. Starting it in the
    sky instead (falcon_skies_arrival, 0.6.10's try) lost the game as the fight started, with or
    without wc_seed.event_looks' copy (wc-11, wc-12 2026-11-21). A battle's follow-up loads from
    the map it starts on, and the deck's package has this script and sc_e_0964_2 (the reward
    scene), not the sky's sc_e_0964_1; so the follow-up is this script, whose added start does
    sc_e_0964_1's work while SKIES_PENDING is set: beaten, the reward scene (sc_e_0964_2, then
    back in the air); escaped (his HP kept), back on the deck, and the choice stays. With -dgne whoever is in
    his place is beaten once the fight is over, as on the SNES: his kept HP says nothing of them (2027-01-02:
    Doom Gaze in the factory had left his, and the sky's boss "escaped" for good)."""
    sc = S.load("sc_e_FAoutboard")
    ms = sc["Mnemonics"]
    assert [ms[i]["label"] for i in (4, 7, 12, 14)] == ["\u901a\u5e38\u6642", "\u767a\u9032\u3059\u308b",
                                                        "\u4f55\u3082\u3057\u306a\u3044", "hand_up"], "Falcon wheel changed"
    assert ms[11]["mnemonic"] == "ChangeMap" and ms[11]["operands"]["iValues"][0] == WOR_MAP and \
        ms[11]["operands"]["sValues"][0] == "sc_e_FAoutboard_1", "Falcon take-off changed"
    fight = S.load("sc_e_0964")["Mnemonics"][1]
    assert fight["mnemonic"] == "EncountBoss" and fight["operands"]["iValues"][0] == DOOM_GAZE_PARTY and \
        fight["operands"]["sValues"][0] == "sc_e_0964_1", "Doom Gaze's sky fight changed"
    after = S.load("sc_e_0964_1")["Mnemonics"]
    assert after[1]["mnemonic"] == "Branch" and after[1]["operands"]["iValues"][2] == 4 and \
        after[3]["mnemonic"] == "ChangeMap" and after[3]["operands"]["sValues"][0] == "sc_e_0964_2" and \
        after[6]["mnemonic"] == "FadeIn", "Doom Gaze's after-battle script changed"
    assert ms[2]["mnemonic"] == "Branch" and ms[1]["label"], "Falcon wheel's start changed"
    fight = copy.deepcopy(fight)
    fight["label"] = ""
    fight["operands"]["sValues"][0] = "sc_e_FAoutboard"
    escaped = copy.deepcopy(after[1])           # his HP left (ScenarioVariable): not beaten
    escaped["operands"]["iValues"][2] = "@escaped"
    wheel(sc, 5, lift_off=7, nothing=12, pose=14, choice_key="WC_HELM_WOB", call="WC:to_wob",
          world_flags=[reset(*GOT_FALCON), reset(*COLLAPSED)], to_map=WOB_MAP, arrive="sc_e_BJoutboard_1",
          third=("WC_HELM_SKIES", "doom_gaze", "doom_gaze", [
              flag(WC_FLAGS, SKIES_PENDING),
              fight,
              S.op("Exit"),
          ]) if SEARCH_THE_SKIES else None)
    if SEARCH_THE_SKIES:
        S.hook(sc, 2, "wc_skies_after", [
            if_flag(WC_FLAGS, SKIES_PENDING, 0, "@vanilla"),
            reset(WC_FLAGS, SKIES_PENDING),
            S.op("SysCall", s=["WC:has -dgne"]),
            if_flag(WC_FLAGS, SCRATCH, 1, "@beaten"),
            escaped,
            S.label("beaten"),
            copy.deepcopy(after[3]),            # beaten: the reward scene on the deck, then the sky
            S.op("Exit"),
            S.label("escaped"),
            copy.deepcopy(after[6]),
            S.op("Exit"),
        ])
    return sc


def airship_party_npc(script, msg_at, reserve_at, everyone_at, nothing_at):
    """Add WC's party organizer to one of the otherwise-identical airship unequip NPCs."""
    sc = S.load(script)
    ms = sc["Mnemonics"]
    assert ms[msg_at]["mnemonic"] == "Msg" and ms[msg_at]["operands"]["sValues"][0] == "E0345_00_120_a_01", \
        f"{script} unequip NPC changed"
    assert ms[msg_at + 1]["mnemonic"] == "Select" and ms[msg_at + 1]["operands"]["sValues"][:3] == [
        "E0345_00_120_c_01", "E0345_00_120_c_02", "E0345_00_120_c_03"], \
        f"{script} unequip choices changed"
    S.hook(sc, msg_at, "wc_party_npc", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Msg", s=["WC_AIRSHIP_SERVICE"]),
        S.op("Select", s=[AIRSHIP_PARTY_CHOICE, AIRSHIP_UNEQUIP_RESERVE_CHOICE,
                          AIRSHIP_UNEQUIP_ALL_CHOICE, "E0345_00_120_c_03"]),
        selection(0, "@party"),
        selection(1, reserve_at),       # unequip members outside the current party
        selection(2, everyone_at),      # unequip everybody
        S.op("Jump", i=[nothing_at]),  # don't do a thing
        S.label("party"),
        S.op("ColorFade", i=[0, 0, 0, 255]),
        S.op("HideMob"),
        S.op("SysCall", s=[PARTY_MENU]),
        S.op("RestoreMob"),
        S.op("ColorFade", i=[0, 0, 0, 0]),
        S.op("SysCall", s=["WC:party_refresh"]),
        S.op("FinishPuppet"),
        S.op("Exit"),
    ])
    # -eu (WC event/airship.py, equipable_umaro): both unequip services also take Gogo's and
    # Umaro's equipment (recruited; "those not in the party": not in it). The PR's own calls
    # (Current.RemoveEquipmentFromMembers, tools/decomp/unequip) skip Umaro (status id 14) only;
    # WC:eu_unequip does him after them when the seed has -eu (WcRecruits.EuUnequip)
    for start, call, which in ((reserve_at, UNEQUIP_RESERVE, "reserve"), (everyone_at, UNEQUIP_ALL, "all")):
        at = next(n for n in range(start, len(ms)) if ms[n]["mnemonic"] == "SysCall")
        assert ms[at]["operands"]["sValues"][0] == call and not ms[at]["label"], f"{script} unequip ({which}) changed"
        moved = copy.deepcopy(ms[at])
        S.hook(sc, at, f"wc_eu_{which}", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            moved,
            S.op("SysCall", s=[f"WC:eu_unequip {which}"]),
            S.op("Jump", i=[at]),
        ])
    return sc


def blackjack_party_npc():
    """The Blackjack's unequip NPC also organizes a WC party."""
    return airship_party_npc("sc_e_0345", 1, 6, 15, 24)


def falcon_party_npc_grounded():
    """The first Falcon copy of the unequip NPC also organizes a WC party."""
    return airship_party_npc("sc_e_0678", 2, 7, 17, 27)


def falcon_party_npc():
    """The Falcon interior's unequip NPC also organizes a WC party."""
    return airship_party_npc("sc_e_0704", 2, 7, 17, 27)


_picks = 0


def if_person(module, target, n=0):
    """On to `target` when the seed's n-th reward of that WC event is a character (WC:theme, asked for all of them)."""
    return [S.op("SysCall", s=[f"WC:theme {module} {n} {','.join(map(str, CHARACTER_THEMES))}"]),
            if_flag(WC_FLAGS, SCRATCH, 1, target)]


def pick_party():
    """WC's RecruitAndSelectParty: after a character reward (WC:reward set PICK_PARTY) the party
    select screen, as the PR's party-switch points open it (black, the field's figures hidden),
    then the leader redrawn where the party stands (WC:party_refresh: the PR's own points reload
    the map instead, which would cut the check's scene short)."""
    global _picks
    _picks += 1
    done = f"wc_picked_{_picks}"
    return [
        if_flag(WC_FLAGS, PICK_PARTY, 0, f"@{done}"),
        S.op("ColorFade", i=[0, 0, 0, 255]),
        S.op("HideMob"),
        S.op("SysCall", s=[PARTY_MENU]),
        S.op("RestoreMob"),
        S.op("ColorFade", i=[0, 0, 0, 0]),
        S.op("SysCall", s=["WC:party_refresh"]),
        S.label(done),
    ]


# WC (music/song_utils.py, the events' character_music_mod): where a check's vanilla scene cues
# its character's theme, WC plays the reward character's theme instead (a character reward;
# otherwise the vanilla one). PR character id -> PlayBGM id (bgm_asset id: Terra's Theme ...)
CHARACTER_THEMES = {1: 27, 2: 5, 3: 14, 4: 12, 5: 8, 6: 8, 7: 23, 8: 49, 9: 50, 10: 42, 11: 48, 12: 19,
                    13: 59, 14: 62}
_themes = 0


def reward_theme(module, vanilla, n=0):
    """PlayBGM the seed's reward character's theme (the plugin's WC:theme answers per theme),
    else `vanilla` (the scene's own character theme)."""
    global _themes
    _themes += 1
    done = f"wc_theme_{_themes}"
    by_bgm = {}
    for c, bgm in CHARACTER_THEMES.items():
        by_bgm.setdefault(bgm, []).append(c)
    ops = []
    for bgm, chars in by_bgm.items():
        ops += [S.op("SysCall", s=[f"WC:theme {module} {n} {','.join(map(str, chars))}"]),
                if_flag(WC_FLAGS, SCRATCH, 1, f"@{done}_{bgm}")]
    ops += [S.op("PlayBGM", i=[vanilla, 1]), S.op("Jump", i=[f"@{done}"])]
    for bgm in by_bgm:
        ops += [S.label(f"{done}_{bgm}"), S.op("PlayBGM", i=[bgm, 1]), S.op("Jump", i=[f"@{done}"])]
    return ops + [S.label(done)]


_tells = 0


def reward_line(se=True):
    """The fanfare and the line of a reward; a character has neither: SNES WC goes from the scene straight to the party menu,
    where they stand."""
    global _tells
    _tells += 1
    done = f"wc_told_{_tells}"
    return [if_flag(WC_FLAGS, PICK_PARTY, 1, f"@{done}")] + ([S.op("PlaySE", i=[105, 1])] if se else []) + [
        S.op("Msg", s=["WC_REWARD"]),
        S.label(done),
    ]


def give(module, flags=(), n=0, check=None, se=True, theme=None, pick=None):
    """The check's reward line: WC:reward (the seed's n-th reward of that WC event), the
    "Obtained ..." text, the check's done flag (CHECK_FLAGS[check or module]) and `flags`; a
    character then gets WC's party pick (pick_party). se=False: no fanfare (PlaySE keeps its
    handle in a script-local: not in scripts that count with one, sc_e_0975). theme: the
    vanilla scene's character theme (PlayBGM id), which WC swaps for the reward character's
    (reward_theme), played before the line. pick="unless_scratch": the party pick after any
    reward unless SCRATCH was 1 before the call (a WC:has test; WC:reward leaves SCRATCH alone)."""
    always = [] if pick is None else [
        if_flag(WC_FLAGS, SCRATCH, 1, f"@wc_nopick_{module}_{n}"),
        flag(WC_FLAGS, PICK_PARTY),
        S.label(f"wc_nopick_{module}_{n}"),
    ]
    return (reward_theme(module, theme, n) if theme else []) + [
        reset(WC_FLAGS, PICK_PARTY),
        S.op("SysCall", s=[f"WC:reward {module} {n}"]),
    ] + reward_line(se) + [
        flag(WC_FLAGS, CHECK_FLAGS[check or module]),
    ] + [flag(*f) for f in flags] + always + pick_party()


TZEN_BOUGHT = [("ScenarioFlag1", 206), ("ScenarioFlag2", 57)]   # vanilla: bought in the WoB / WoR


def tzen_seller(name, at, world, offer_key, after):
    """Tzen's esper seller (WC event/tzen.py): the seed's reward (esper or item) for the seed's
    price in each world (WC randomizes both); buying in one world sells out the other."""
    sc = S.load(name)
    ms = sc["Mnemonics"]
    assert ms[at]["mnemonic"] == "Msg" and ms[at]["operands"]["sValues"][0] == offer_key, f"{name} changed"
    S.hook(sc, at, "wc_tzen", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["tzen"], 1, after),               # sold: the vanilla after-line
        S.op("SysCall", s=[f"WC:offer tzen {world} {offer_key}"]),
        S.op("Msg", s=[offer_key]),
        S.op("Select", i=[0, 0, 1]),
        selection(1, "@no"),
        S.op("SysCall", s=[f"WC:pay tzen {world}"]),
        S.op("Branch", i=[0, 1, "@paid"], s=["MapLocalVariable", EQ, "imm"]),
        S.op("Msg", s=[NOT_ENOUGH_GIL]),
        S.op("Exit"),
        S.label("paid"),
    ] + give("tzen", TZEN_BOUGHT) + [
        S.label("no"),
        S.op("Exit"),
    ])
    return sc


def tzen_wob():
    return tzen_seller("sc_e_0427", 2, 0, "E0427_00_132_a_01", after=16)


def tzen_wor():
    return tzen_seller("sc_e_0640", 3, 1, "E0427_01_132_a_01", after=20)


def mobliz_letters():
    """The soldier's five letters (sc_e_0225, Maranda's post; WC event/mobliz_wob.py): each costs what the seed says."""
    sc = S.load("sc_e_0225")
    ms = sc["Mnemonics"]
    for n, at in enumerate((5, 16, 27, 38, 49)):
        key = ms[at]["operands"]["sValues"][0]
        assert ms[at]["mnemonic"] == "Msg" and ms[at + 3]["mnemonic"] == "RemoveGil" and \
            ms[at + 4]["operands"]["sValues"][0] == "MapLocalVariable", "Maranda's post changed"
        S.hook(sc, at, f"wc_postage_{n}", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            S.op("SysCall", s=[f"WC:offer mobliz_wob {n} {key}"]),
            S.op("Msg", s=[key]),
            S.op("Jump", i=[at]),
        ])
        S.hook(sc, at + 3, f"wc_post_{n}", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            S.op("SysCall", s=[f"WC:pay mobliz_wob {n}"]),      # sets what the next step asks (RemoveGil's own answer)
            S.op("Jump", i=[at + 3]),
        ])
    return sc


def gate(module, closed):
    """WC's character gate (with -cg): WC:gate sets SCRATCH to 1 when the check's gating
    character has been recruited (or the seed has no gating); else go to `closed`."""
    return [
        S.op("SysCall", s=[f"WC:gate {module}"]),
        if_flag(WC_FLAGS, SCRATCH, 0, closed),
    ]


def ancient_castle():
    """The stone queen (sc_e_0890, Ancient Castle; WC event/ancient_castle.py, gate Edgar): the
    seed's reward instead of Odin becoming Raiden (WC players never get Odin: GOT_ODIN at the
    start = the PR's ScenarioFlag2 172, which also makes the queen's event appear)."""
    sc = S.load("sc_e_0890")
    ms = sc["Mnemonics"]
    assert ms[18]["mnemonic"] == "Msg" and ms[18]["operands"]["sValues"][0] == "E0890_00_519_a_04", "queen changed"
    S.hook(sc, 18, "wc_queen", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("ancient_castle", "@closed") + give("ancient_castle", [("ScenarioFlag2", 176)]) + [
        S.op("Exit"),
        S.label("closed"),                    # gate closed: the tear, nothing more (come back later)
        S.op("Exit"),
    ])
    return sc


QUEEN, QUEEN_ART = 8, 47      # the queen's statue in her room (Map_30811_7 entity 8, mapobject 47)
STATUE_TINT = {"r": 0.6, "g": 0.6, "b": 0.65, "a": 1}


def ancient_castle_room():
    """The queen's room (sc_map_30811_7, map 519): on entering, the map script cues its own
    'stone' on the statue, one frame (Stone_00) of the queen's sprite sheet. A seed whose reward
    here is a character shows the statue as that character (tools/wc_npcs.py, as WC does), whose
    sheet has no Stone_00, and the field never faded in: the room stayed black (the user's Deck,
    2026-11-12, the statue as Gogo). In a WC game the vanilla stone is only cued while the statue
    is the queen's art (WC:is_asset); another sprite stands still in its own first frame, greyed
    (WC shows the character in the statue's grey palette)."""
    sc = S.load("sc_map_30811_7")
    ms = sc["Mnemonics"]
    assert ms[9]["mnemonic"] == "Call" and ms[9]["operands"]["iValues"][0] == 11 and \
        ms[12]["operands"]["iValues"][:2] == [0, QUEEN] and ms[16]["operands"]["sValues"][0] == "stone", "queen's room changed"
    assert [a["name"] for a in sc["Animations"]] == ["stone"], "queen's room animations changed"
    sc["Animations"].append({"name": "wc_stone", "frames": [{
        "sprite_name": "Default_00", "offsetx": 0, "offsety": 0, "alpha": 1, "rgb": dict(STATUE_TINT), "flip": False}],
        "play_speed": 0, "play_mode": 0, "is_reverse": False, "next_anim_name": ""})
    S.hook(sc, 9, "wc_statue", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=[f"WC:is_asset {QUEEN} {QUEEN_ART}"]),
        if_flag(WC_FLAGS, SCRATCH, 1, "@vanilla"),    # still the queen: her stone
        S.op("Call", i=["@wc_statue_pose"]),
        S.op("Exit"),
    ] + puppets("wc_statue_pose", (QUEEN,), lambda k: [S.op("CueAnim", s=["wc_stone"], kind=2)]))
    return sc


def gau_father_house_map():
    """Gau's father's house (Map_20090; WC event/gau_father_house.py, gate Shadow): the NPC
    (the PR's Shadow) is there in a WC game until the check is done, if its gate is met; the
    vanilla conditions (ScenarioFlag1 71 Shadow joined here, 123 Shadow left at Baren Falls)
    don't apply."""
    sc = S.load("sc_map_20090")
    ms = sc["Mnemonics"]
    assert ms[8]["mnemonic"] == "Branch" and ms[13]["label"] and ms[11]["operands"]["sValues"][0] == "ev_e_0097", "house map changed"
    S.hook(sc, 8, "wc_house", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["gau_father_house"], 1, 13),     # done: nobody there
    ] + gate("gau_father_house", 13) + reward_theme("gau_father_house", 12) + [   # Shadow's, or the reward's
        S.op("SetEntities", s=["ev_e_0097"]),
        S.op("Exit"),
    ])
    return sc


def gau_father_house():
    """Talking to him (sc_e_0097): the seed's reward, then he and Interceptor are gone (the
    vanilla join's fade and hide)."""
    sc = S.load("sc_e_0097")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Branch" and ms[110]["label"] == "1", "Shadow's scene changed"
    # as the vanilla join: fade out and the scene's puppets (he and Interceptor hidden) first; a
    # join as the script's first act hung the game (headless test, 2026-11-05)
    S.hook(sc, 1, "wc_house", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        S.op("Call", i=[110]),
        reset(WC_FLAGS, PICK_PARTY),
        S.op("SysCall", s=["WC:reward gau_father_house"]),
        S.op("FadeIn", i=[0, 0, 0, 255], r=[0.7]),
    ] + reward_line() + [
        flag(WC_FLAGS, CHECK_FLAGS["gau_father_house"]),
        flag("ScenarioFlag1", 71),
    ] + pick_party() + [
        S.op("Exit"),
    ])
    return sc


def kohlingen_map():
    """Kohlingen's inn (WoB, Map_20131_1 = PR map 98; WC event/kohlingen.py, gate Setzer): the
    NPC (the PR's Shadow, hired there for 3000 gil) is there in a WC game until the check is
    done, if its gate is met (vanilla: between two story points, until hired). The inn keeps the
    town's music (WC's SNES game, seed gaadl68ix7j4 in the SNES harness: Kids Run Through the
    City with the check open; vanilla played Shadow's theme while he sat there)."""
    sc = S.load("sc_map_20131_1")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Branch" and ms[7]["label"] and ms[5]["operands"]["sValues"][0] == "ev_e_0285", "Kohlingen inn changed"
    assert ms[8]["mnemonic"] == "PlayBGM" and ms[8]["operands"]["iValues"][0] == 21, "Kohlingen inn's music changed"
    S.hook(sc, 1, "wc_inn", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["kohlingen"], 1, 7),
    ] + gate("kohlingen", 7) + [
        S.op("PlayBGM", i=[21, 1]),
        S.op("SetEntities", s=["ev_e_0285"]),
        S.op("Exit"),
    ])
    return sc


def kohlingen_wor_map():
    """The PR split the SNES's shared Kohlingen inn into separate WoB and WoR maps. WC's
    Kohlingen check therefore belongs in both copies. In the WoR copy, replace vanilla Setzer's
    recruitment layer with the check layer (written as ev_e_0681 by build())."""
    sc = S.load("sc_map_20381_1")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Branch" and ms[2]["mnemonic"] == "SetEntities" \
        and ms[2]["operands"]["sValues"][0] == "ev_e_0681", "Kohlingen WoR inn changed"
    S.hook(sc, 1, "wc_inn", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["kohlingen"], 1, "@closed"),
    ] + gate("kohlingen", "@closed") + [
        S.op("PlayBGM", i=[21, 1]),
        S.op("SetEntities", s=["ev_e_0681"]),
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ])
    return sc


def kohlingen():
    """Talking to him (sc_e_0285): the seed's reward for free (WC), as the vanilla hire ends:
    fade, the scene's puppets, then the reward; ScenarioFlag1 147 = hired."""
    sc = S.load("sc_e_0285")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "PlayBGM" and ms[184]["label"] == "Puppet_0002", "Kohlingen scene changed"
    S.hook(sc, 1, "wc_inn", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        S.op("Call", i=[184]),
        reset(WC_FLAGS, PICK_PARTY),
        S.op("SysCall", s=["WC:reward kohlingen"]),
        S.op("FadeIn", i=[0, 0, 0, 255], r=[0.7]),
    ] + reward_line() + [
        flag(WC_FLAGS, CHECK_FLAGS["kohlingen"]),
        flag("ScenarioFlag1", 147),
    ] + pick_party() + [
        S.op("Exit"),
    ])
    return sc


def kohlingen_wor():
    """The PR's WoR copy already owns sc_e_0681, so use that local script for the same WC check.
    Magicite can replace an asset in a map package but cannot add sc_e_0285 to a package that did
    not originally contain it."""
    sc = S.load("sc_e_0681")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Call" and ms[39]["mnemonic"] == "SysCall" \
        and ms[39]["operands"]["sValues"][0].endswith("セッツァー"), "Kohlingen WoR scene changed"
    S.hook(sc, 1, "wc_inn", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        S.op("Call", i=["@hide_check"]),
        reset(WC_FLAGS, PICK_PARTY),
        S.op("SysCall", s=["WC:reward kohlingen"]),
        S.op("FadeIn", i=[0, 0, 0, 255], r=[0.7]),
    ] + reward_line() + [
        flag(WC_FLAGS, CHECK_FLAGS["kohlingen"]),
        flag("ScenarioFlag1", 147),
    ] + pick_party() + [
        S.op("Exit"),
        S.label("hide_check"),
        S.op("SetPuppet", i=[0, 9, "@hide_shadow"]),
        S.op("SetPuppet", i=[1, 1, "@hide_dog"]),
        S.op("ExecPuppet"),
        S.op("Return"),
        S.label("hide_shadow"),
        S.op("Hide"),
        S.op("Exit"),
        S.label("hide_dog"),
        S.op("Hide"),
        S.op("Exit"),
    ])
    return sc


def tritoch():
    """Tritoch (WC event/tritoch.py; the PR's Valigarmanda on Narshe's cliffs, Map_20040 = PR map
    20, in the WoR): after the battle (sc_e_0780_1), the seed's reward (esper or item) instead of
    Valigarmanda's magicite; the rest of the scene as vanilla. The cliffs show him in the WoR
    already (ScenarioFlag2 97 set there, 139 = done)."""
    sc = S.load("sc_e_0780_1")
    ms = sc["Mnemonics"]
    assert ms[16]["operands"]["sValues"][0] == "E0780_00_020_a_02" and ms[25]["mnemonic"] == "GetItem" \
        and ms[26]["mnemonic"] == "SetFlag", "Tritoch scene changed"
    S.hook(sc, 16, "wc_tritoch", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("tritoch") + S.copy_ops(sc, 17, 25) + S.copy_ops(sc, 26, 28))
    return sc


def tritoch_map():
    """Narshe's cliffs (sc_map_20040, map 20) hold both Tritoch (WoR) and the Lone Wolf chase (WoB:
    ev_e_0436-0438, WC event/lone_wolf.py). The map script asks "Tritoch done" (ScenarioFlag2 139)
    first and then places only the jump to Umaro's cave (ev_e_0781), in either world: vanilla never
    comes back to the WoB. WC does, so a beaten Tritoch closed the Lone Wolf check (the user's
    Deck, 2026-11-14: "killing tritech blocks me from doing the moogle lone wolf check"). In a WC
    game the question is the WoR's only (GOT_FALCON: set in the WoR, cleared in the WoB)."""
    sc = S.load("sc_map_20040")
    ms = sc["Mnemonics"]
    assert ms[17]["label"] and ms[18]["mnemonic"] == "Branch" and ms[18]["operands"]["iValues"][:3] == [139, 1, 51] \
        and ms[19]["label"] and ms[24]["operands"]["iValues"][:3] == [97, 1, 45] \
        and ms[52]["operands"]["sValues"][0] == "ev_e_0781", "Narshe cliffs changed"
    S.hook(sc, 18, "wc_wob_cliffs", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(*GOT_FALCON, 1, "@vanilla"),
        S.op("Jump", i=[19]),                                  # the WoB: on at 20, Tritoch's or not
    ])
    return sc


def zozo_map():
    """The top of Zozo (Map_30511_12 = PR map 395; WC event/zozo.py, gate Terra): in a WC game
    only Ramuh is there (WC clears ESPER_TERRA_ZOZO and gives no extra magicite), until the check
    is done, if the gate is met. Vanilla: esper-Terra on the bed, Ramuh after ScenarioFlag1 149,
    three magicite pickups (Siren, Kirin, Cait Sith: sc_e_0304-0306), the party around."""
    sc = S.load("sc_map_30511_12")
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "Branch" and ms[9]["operands"]["sValues"][0] == "ev_e_0303" and ms[47]["label"], "Zozo top changed"
    S.hook(sc, 2, "wc_zozo", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["zozo"], 1, 47),
    ] + gate("zozo", 47) + [
        S.op("SetEntities", s=["ev_e_0303"]),
        S.op("Call", i=[56]),                       # Ramuh's pose
        S.op("Exit"),
    ])
    return sc


def zozo():
    """Ramuh's scene (sc_e_0303): his talk as vanilla, then the seed's reward instead of his
    magicite (ScenarioFlag1 150 = taken); the room's script runs again (ChangeScript) and he's gone."""
    sc = S.load("sc_e_0303")
    ms = sc["Mnemonics"]
    assert ms[9]["operands"]["sValues"][0] == "E0303_00_395_a_03" and ms[10]["mnemonic"] == "GetItem" \
        and ms[12]["mnemonic"] == "ChangeScript", "Ramuh's scene changed"
    S.hook(sc, 9, "wc_zozo", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("zozo", [("ScenarioFlag1", 150)]) + S.copy_ops(sc, 12, 14))
    return sc


def talk_reward(name, at, module, done_flags, expect=None, hide=(), after_state=False, theme=None):
    """A recruit scene as a WC check: in a WC game, talking gives the seed's reward right away
    (WC strips these cutscenes) if the check's gate is met, and sets the scene's vanilla done
    flags so the room's map script leaves its NPC out from the next load on; gate closed:
    nothing happens (come back later). `at`: the scene's first instruction.
    Check done: nothing either. The NPC (or the trigger) is still in the room until it reloads,
    and most of these scenes' vanilla code is the recruit itself: talking to the Zone Eater's
    stand-in again after its Minerva Bustier ran Gogo's naming and join (the user's playtest,
    2026-11-12). after_state: the vanilla code branches on its own done flag (Mt. Zozo's door
    into Cyan's room) and runs once the check is done.
    hide: the stand-in's entity ids, hidden after the reward (and its party pick) as WC
    deletes the NPC (Gogo, Umaro)."""
    sc = S.load(name)
    ms = sc["Mnemonics"]
    if expect:
        assert ms[at]["mnemonic"] == expect, f"{name}[{at}] is {ms[at]['mnemonic']}, expected {expect}"
    gone = [S.op("Call", i=["@wc_hide_npc"])] if hide else []
    S.hook(sc, at, "wc_" + module, [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS[module], 1, "@vanilla" if after_state else "@closed"),
    ] + gate(module, "@closed") + give(module, done_flags, theme=theme) + gone + [
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ] + (puppets("wc_hide_npc", hide, lambda k: [S.op("Hide", kind=2)]) if hide else []))
    return sc


def skip(name, at, expect, why):
    """In a WC game, skip one vanilla instruction (an esper WC puts in its reward pool...)."""
    sc = S.load(name)
    ms = sc["Mnemonics"]
    got = ms[at]["mnemonic"] + " " + " ".join(x for x in ms[at]["operands"].get("sValues") or [] if x)
    assert got.startswith(expect), f"{name}[{at}] is {got}, expected {expect} ({why})"
    S.hook(sc, at, "wc_skip", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[at]),                     # goes on at at + 1
    ])
    return sc


def gate_at(sc, at, module, check=None, blocked=()):
    """In a WC game, the scene at `at` only runs once the check's gate is met (closed: Exit,
    nothing used up) and while the check isn't done. (`at` moves past labelled Nops: the first
    instruction that runs.) check: the done flag of a module's later reward (CHECK_FLAGS key):
    the module's own is its first reward's, so a second or third reward's scene keyed to it
    closed once the first was taken (the Magitek Factory's Number 024 and tubes, the Lone
    Wolf's hairpin)."""
    ms = sc["Mnemonics"]
    while ms[at]["mnemonic"] == "Nop":
        at += 1
    S.hook(sc, at, "wc_gate", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + [if_flag(*f, 1, "@closed") for f in blocked] + [
        if_flag(WC_FLAGS, CHECK_FLAGS[check or module], 1, "@closed"),
    ] + gate(module, "@closed") + [
        S.op("Jump", i=["@vanilla"]),
        S.label("closed"),
        S.op("Exit"),
    ])


def fade_in():
    return S.op("FadeIn", i=[0, 0, 0, 255], r=[0.7])


def fade_out():
    return S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7])


def reward_at(sc, at, module, then=None, n=0, check=None, dark=False, theme=None):
    """In a WC game, the vanilla instruction at `at` (the vanilla character's join, a done flag...)
    gives way to the seed's reward; then the vanilla code goes on at `then` (default at + 1:
    the instruction is replaced) or, with then="keep", the instruction runs too.
    dark: the screen is faded out at `at` (vanilla joins characters in the dark, between scenes):
    faded in for the reward's line and out again after, so vanilla goes on as it was. A line
    opened on black waits for a press nobody can tell it wants (the user's playtest,
    2026-11-06: the Imperial Camp; test_wc test_no_reward_line_on_a_black_screen)."""
    after = [S.op("Jump", i=["@vanilla"])] if then == "keep" else [S.op("Jump", i=[(then or at + 1) - 1])]
    reward = give(module, n=n, check=check, theme=theme)
    if dark:
        reward = [fade_in()] + reward + [fade_out()]
    S.hook(sc, at, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + reward + after)


def esper_mountain_start():
    """Esper Mountain (WC event/esper_mountain.py, gate Relm; map 425): the Ultros statue scene
    (sc_e_0547) only with the gate met. Keep the active party for the randomized encounter."""
    sc = S.load("sc_e_0547")
    gate_at(sc, 1, "esper_mountain")
    ms = sc["Mnemonics"]
    assert ms[19]["operands"]["sValues"][0] == "メンバー加入：リルム" and \
        ms[22]["operands"]["sValues"][0] == "控えに移動：リルム" and \
        ms[23]["mnemonic"] == "Encount", "Esper Mountain battle entry changed"
    # Vanilla joins Relm and moves her to reserve so she can enter during the fight.
    S.hook(sc, 19, "wc_keep_party", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[22]),             # on at 23: the encounter
    ])
    return sc


def esper_mountain():
    """After Ultros (sc_e_0547_1): WC replaces the whole Relm/Thamasa continuation with the
    seed's reward.  The SNES replacement owns BF/0D9-BF/167, sets the defeated flag, fades the
    field in, gives the reward and returns; none of the vanilla post-battle scene runs."""
    sc = S.load("sc_e_0547_1")
    ms = sc["Mnemonics"]
    assert ms[18]["operands"]["sValues"][0].endswith("リルム") and ms[17]["operands"]["iValues"][0] == 24, "Esper Mountain changed"
    # The statue scene before the fight (sc_e_0547) knocks Terra, Locke and Strago's actors
    # (entities -1, -2, -8: theirs whoever is in the party) to the ground; vanilla's tail hides
    # them and shows the party's leader again (Call 80's 3_02/3_03, Puppet_0004). Without it they
    # stayed lying there after the fight (GitHub issue 7). Hidden is not enough: they are resident
    # actors, which outlive the map, and the game can show them again where they were left (issue 7
    # reopened on 0.6.38: Terra and Locke standing in the next Esper Mountain rooms), so the plugin
    # parks them too (WC:park_actors, PrKit.Ff6.ResidentActors).
    # The room's own objects go too, as vanilla's first Call does (0_05, delete_trigger): Ultros
    # (entity 1, who dropped in during the statue scene) and the fight's trigger (entity 2).
    # Without them Ultros stood in the room until the next map load (issue 7, 0.6.50).
    assert [ms[i]["operands"]["iValues"][1] for i in (82, 83, 84, 117, 118)] == [-1, -2, -8, -1, -1001], \
        "Esper Mountain's actors changed"
    assert ms[30]["operands"]["iValues"][1] == 1 and ms[50]["mnemonic"] == "Hide" and \
        ms[129]["operands"]["iValues"][1] == 2 and ms[133]["mnemonic"] == "Hide", "Esper Mountain's Ultros/trigger changed"
    gone = (-1, -2, -8, 1, 2, -1001)
    S.hook(sc, 1, "wc_finish", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        flag("ScenarioFlag2", 24),
        S.op("Call", i=["@wc_actors_gone"]),
        S.op("SysCall", s=["WC:park_actors"]),
        fade_in(),
    ] + give("esper_mountain") + [
        S.op("Exit"),
    ] + puppets("wc_actors_gone", gone, lambda k: [S.op("Show" if gone[k] == -1001 else "Hide", kind=2)]))
    return sc


def figaro_castle_wor_start():
    """Figaro Castle in the WoR (WC event/figaro_castle_wor.py, gate Edgar; map 440): the engine
    room scene (sc_e_0672: Edgar joins, the Tentacles) only with the gate met."""
    sc = S.load("sc_e_0672")
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "Call" and ms[28]["operands"]["sValues"][0].endswith("エドガー") and \
        ms[33]["mnemonic"] == "EncountBoss" and ms[33]["operands"]["sValues"][0] == "sc_e_0672_1", "Figaro engine room changed"
    # WC (figaro_castle_wor.py engine_room_mod) cuts the lines, the party's split and Edgar's joining, and keeps the
    # rest without a word: the thieves look round, run off through the machines, and the one in Gerad's place (who looks
    # like the reward: wc_npcs.py; the user's Deck, 2026-11-12, had Edgar in disguise here) goes up with the leader behind
    # and turns to the fight. In the copy the leader stands where the SNES has them: at the door (no step aside), then two up.
    lines = [n for n in range(3, 29) if ms[n]["mnemonic"] == "Msg"]
    assert len(lines) == 8 and ms[3]["mnemonic"] == "BranchByCharacter" and ms[7]["operands"]["iValues"][0] == 66 and \
        [ms[n]["operands"]["iValues"][:2] for n in (73, 74, 77, 147, 148)] == [[1, 1], [0, 1], [1, 1], [3, 1], [0, 1]], \
        "the thieves' plan changed"
    base = S.recast_story(sc, if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), {-7: -1001},
                          [3, 4, 5, *lines, 28, 29, 73, 74, 77, 147], "wc_silent")
    sc["Mnemonics"][base + 148]["operands"]["iValues"][1] = 2
    gate_at(sc, 1, "figaro_castle_wor")
    return sc


FIGARO_ENGINE = (440, 1)   # the engine room from its entrance (Map_30621_6 point 1)


def figaro_castle_wor():
    """After the Tentacles (sc_e_0672_1): the seed's reward just before the vanilla done flag
    (ScenarioFlag2 79). In a WC game the scene before it (the thieves run in for the treasure,
    Edgar drops his disguise, ~440 instructions; WC: "scenes after tentacles" -> the reward)
    is cut: the reward, the done flag, then the room reloads in its after state (no thieves; the
    scene had hidden the party for good)."""
    sc = S.load("sc_e_0672_1")
    ms = sc["Mnemonics"]
    assert ms[65]["mnemonic"] == "SetFlag" and ms[65]["operands"]["iValues"][0] == 79, "Figaro WoR changed"
    assert ms[2]["mnemonic"] == "HidePlayer" and ms[10]["mnemonic"] == "FadeIn", "after the Tentacles changed"
    S.hook(sc, 2, "wc_no_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        fade_in(),
        # WC ("scenes after tentacles"): StartSong(0x0a), Edgar & Sabin's theme, whatever the
        # reward (the scene's opening Returners kept playing here)
        S.op("PlayBGM", i=[8, 1]),
    ] + give("figaro_castle_wor") + [
        flag("ScenarioFlag2", 79),
        fade_out(),
        S.op("ChangeMap", i=list(FIGARO_ENGINE)),
        S.op("Exit"),
    ])
    reward_at(sc, 65, "figaro_castle_wor", then="keep")
    return sc


def figaro_cave_siegfried():
    """The WoR Figaro cave's entrance (sc_map_30641_5 = SNES map 68; WC event/figaro_castle_wor.py).
    With -cg WC's start sets SIEGFRIED_FIGARO_CAVE_ENTRANCE: Siegfried stands in the cave's one-tile
    passage (14, 36) and only says "Pretty dangerous from here on. Wait here." (dialog 2379) until
    Edgar is recruited (the map's entrance event hides him then); the cave is the way to the castle,
    stuck underground. Without -cg he isn't there. The PR's Siegfried there (ev_e_0666, the same
    spot) is vanilla's scene: his line, he runs off, ScenarioFlag2 75, which WC's start sets (so he
    was never placed). In a WC game: his layer while the figaro_castle_wor gate is closed (always
    open without -cg), and talking to him gives WC's line, nothing else: he stays in the way.
    Returns [(script, vanilla file)]."""
    out = []
    sc = S.load("sc_map_30641_5")
    ms = sc["Mnemonics"]
    assert ms[3]["operands"]["iValues"][:3] == [74, 0, 6] and ms[5]["operands"]["sValues"][0] == "ev_e_0666" and \
        ms[6]["label"], "the WoR Figaro cave's entrance changed"
    S.hook(sc, 3, "wc_siegfried", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("figaro_castle_wor", "@closed") + [
        S.op("Jump", i=[6]),
        S.label("closed"),
        S.op("SetEntities", s=["ev_e_0666"]),
        S.op("Jump", i=[6]),
    ])
    out.append((sc, S.path("sc_map_30641_5")))
    sc = S.load("sc_e_0666")
    ms = sc["Mnemonics"]
    assert ms[2]["operands"]["sValues"][0] == "E0666_00_448_a_01" and ms[3]["mnemonic"] == "Call" and \
        ms[4]["operands"]["iValues"][0] == 75, "Siegfried's scene at the cave changed"
    S.hook(sc, 1, "wc_siegfried", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Msg", s=["WC_SIEGFRIED_WAIT"]),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0666")))
    return out


def collapsing_house_map():
    """Tzen in the WoR (WC event/collapsing_house.py, gate Sabin; Map_20330 = PR map 201): the
    collapsing house's start trigger (ev_e_0634, until ScenarioFlag2 53) only with the gate met.

    The first WC version of the shortened ending returned in the middle of PR's exterior event,
    leaving PARTY0 under event control.  A later version moved the party but still did not restore
    field input.  Completed saves from either version get one normal same-map transition here;
    that rebuilds the field controller and restores movement without repeating the reward."""
    sc = S.load("sc_map_20330")
    ms = sc["Mnemonics"]
    assert ms[22]["operands"]["iValues"][:3] == [53, 1, 24] and ms[23]["operands"]["sValues"][0] == "ev_e_0634", "Tzen WoR changed"
    S.hook(sc, 22, "wc_gate", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 56, 0, "@not_done"),
        if_flag(WC_FLAGS, COLLAPSING_HOUSE_REPAIRED, 1, "@vanilla"),
        flag(WC_FLAGS, COLLAPSING_HOUSE_REPAIRED),
        fade_out(),
        S.op("ChangeMap", i=[201, 1]),             # Tzen's ordinary south entrance
        S.op("Exit"),
        S.label("not_done"),
    ] + gate("collapsing_house", 24) + [            # closed: no start trigger (label 24 -> 25)
        S.op("Jump", i=["@vanilla"]),
    ])
    return sc


def collapsing_house():
    """After the escape (sc_e_0639): the seed's reward instead of Sabin's join, without the
    story dialogue that WC removes from C5/A16-C5/A7C.  WC owns the whole short ending: do not
    enter PR's exterior cutscene tail, which puppets PARTY0 and assigns town movement routes before
    its later cleanup.  Returning from our reward in the middle of that tail left the player in
    event movement (auto-running inside a small area); merely placing PARTY0 elsewhere did not
    release field input.  Finish with a normal transition back into Tzen instead.  Besides landing
    on a known walkable entrance, ChangeMap rebuilds the field controller and releases event input."""
    sc = S.load("sc_e_0639")
    ms = sc["Mnemonics"]
    assert ms[69]["operands"]["sValues"][0].endswith("マッシュ"), "Tzen WoR scene changed"
    assert ms[59]["mnemonic"] == "FadeOut" and ms[73]["mnemonic"] == "FadeIn", "Tzen WoR fades moved"
    for at in (6, 26, 29, 33, 39, 45, 48):
        assert ms[at]["mnemonic"] == "Msg", f"Tzen WoR line {at} changed"
        skip_at(sc, at, f"wc_skip_story_{at}")
    assert ms[1]["mnemonic"] == "SetEntities" and ms[2]["mnemonic"] == "FinishTimer" and ms[55]["label"],         "Tzen WoR's escape changed"
    assert ms[19]["mnemonic"] == "Shake" and ms[19]["operands"]["iValues"][0] == 0, "Tzen WoR's quake stop moved"
    # The countdown and quake stop, the town switches directly to its post-house layer for the
    # reward, then reloads at an ordinary entrance.  In particular, omit vanilla 62-68: its NPC
    # deletion/creation calls include PARTY0 and its three AssignMoveRoutes belong to the story
    # scene.  The reload is also the reliable replacement for SNES WC's FreeMovement instruction.
    S.hook(sc, 1, "wc_no_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("FinishTimer"),
        S.op("Shake", i=[0, 1, 0, 0]),
        flag("ScenarioFlag2", 56),
        flag("ScenarioFlag4", 187),
        S.op("SetEntities", s=["ev_e_0639"]),
        S.op("PlayBGM", i=[57, 1]),
        fade_in(),
    ] + give("collapsing_house") + [
        flag(WC_FLAGS, COLLAPSING_HOUSE_REPAIRED),
        fade_out(),
        S.op("ChangeMap", i=[201, 1]),
        S.op("Exit"),
    ])
    # Kept for vanilla saves; WC exits through wc_no_scene before this instruction.
    S.hook(sc, 69, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        fade_in(),
    ] + give("collapsing_house") + [
        S.op("Exit"),
    ])
    return sc


def narshe_wor():
    """Narshe's weapon shop in the WoR (WC event/narshe_wor.py, gate Locke; map 10): the old smith
    gives the seed's two rewards instead of the Ragnarok choice (ScenarioFlag2 161). (In WC he gives
    one, by choice, and a guard in the mines the other.)"""
    sc = S.load("sc_e_0873")
    assert sc["Mnemonics"][1]["mnemonic"] == "BranchByPlayerDirection", "Narshe smith changed"
    S.hook(sc, 1, "wc_narshe_wor", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["narshe_wor"], 1, "@vanilla"),
    ] + gate("narshe_wor", "@closed") + give("narshe_wor") + give("narshe_wor", [("ScenarioFlag2", 161)], n=1, check="narshe_wor_2") + [
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ])
    return sc


NARSHE_WOR_DOORS = ["sc_e_0867", "sc_e_0868", "sc_e_0869", "sc_e_0870", "sc_e_0871", "sc_e_0872"]


def narshe_wor_doors():
    """WoR Narshe's six locked doors (sc_e_0867-0872, map 3: the inn, the weapon shop, the relic
    shop, the store room, the elder's house, the item shop). Vanilla opens them only with Locke
    in the party (BranchByCharacter 2, else "It's locked."), Locke walking up to pick the lock.
    WC (event/narshe_wor.py locke_unlock_doors_mod, unlock_doors_condition_mod,
    add_gating_condition): with -cg, once Locke is recruited, in the party or not; without it,
    always; the party's leader picks the lock (field_entity.PARTY0). In a WC game the door asks
    WC:gate narshe_wor (Locke's gate: open without -cg) and the three routines that cue Locke
    (-2: open the door, walk in) cue the leader (-1001) instead."""
    out = []
    for name in NARSHE_WOR_DOORS:
        sc = S.load(name)
        ms = sc["Mnemonics"]
        assert ms[1]["mnemonic"] == "BranchByCharacter" and ms[1]["operands"]["iValues"][:4] == [2, 1, 0, 9] \
            and ms[10]["operands"]["sValues"][0] == "S9999_999_a_13" \
            and [ms[i]["operands"]["iValues"][0] for i in (2, 3, 4, 5, 7)] == [15, 40, 58, 89, 96] \
            and ms[6]["mnemonic"] == "SetFlag", f"Narshe WoR door {name} changed"
        leader = []
        for seg in (15, 40, 58):                # Puppet_0000-0002: SetPuppet per actor, ExecPuppet, Return
            end = next(n for n in range(seg, len(ms)) if ms[n]["mnemonic"] == "Return")
            head = S.copy_ops(sc, seg, end + 1)
            locke = [o for o in head if o["mnemonic"] == "SetPuppet" and o["operands"]["iValues"][1] == -2]
            assert len(locke) == 1, f"{name}: Locke's puppet at {seg} changed"
            locke[0]["operands"]["iValues"][1] = -1001
            leader.append([S.label(f"leader_{seg}", kind=2)] + head)
        S.hook(sc, 1, "wc_narshe_door", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        ] + gate("narshe_wor", "@locked") + [
            S.op("Call", i=["@leader_15"]),
            S.op("Call", i=["@leader_40"]),
            S.op("Call", i=["@leader_58"]),
        ] + S.copy_ops(sc, 5, 9) + [                # player_on, the door's flag, the last turn, Exit
            S.label("locked"),
            S.op("Jump", i=[9]),                    # "It's locked."
        ] + leader[0] + leader[1] + leader[2])
        out.append((sc, S.path(name)))
    return out


def doma_wor():
    """Doma Castle in the WoR (WC event/doma_wor.py, gate Cyan; map 300): when Cyan wakes from the
    dream (sc_e_0939_2) no join of his: the seed's first reward came with the sword (doma_dream). (The dream starts as WC's
    does, with any party once Cyan is recruited: doma_dream. Cyan stays in the party through it.)"""
    sc = S.load("sc_e_0939_2")
    ms = sc["Mnemonics"]
    assert ms[20]["operands"]["sValues"][0].endswith("カイエン") and ms[21]["mnemonic"] == "SysCall", "Doma WoR changed"
    assert [ms[i]["mnemonic"] for i in range(1, 5)] == ["Call", "ScreenEffect", "FadeIn", "ScreenEffect"] and \
        ms[19]["mnemonic"] == "Call", "Cyan's waking changed"
    # WC skips Cyan kneeling, the flashes and his walk (doma_wor.py "cyan walks down and soul
    # cleared", "peak swordsmanship"): the room fades in, the party gathers (19), the reward
    # The room's placing (1: Call 29) and the gathering (18: Call 77) puppet party slots 1-3 and
    # Cyan's own actor (-3) in one go: vanilla's Cyan is in the reserve by then. WC keeps the party,
    # and with Cyan in slots 1-3 the same actor got two puppets and the scene hung at its first step
    # (the user's seed uww3davn1ct5, Cyan in slot 3, 2026-12-17). WC's own placing and gathering:
    # slots 1-4 (the 4th where vanilla stands Cyan; vanilla never moved it), no -3.
    assert ms[1]["operands"]["iValues"][0] == 29 and [ms[i]["operands"]["iValues"][1] for i in range(30, 35)] == \
        [-1001, -1002, -1003, 0, -3] and [ms[i]["operands"]["iValues"][1] for i in range(78, 82)] == \
        [-1001, -1002, -1003, -3], "Cyan's waking puppets changed"
    places = [(-1001, 38), (-1002, 41), (-1003, 44), (0, 47), (-1004, 50)]      # Puppet_0000's SetPos each
    gathers = [(-1001, 85), (-1002, 89), (-1003, 93), (-1004, 97)]              # Puppet_0004's Lerp + Hide
    S.hook(sc, 1, "wc_no_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_wake_places"]),
    ] + S.copy_ops(sc, 2, 5) + [
        S.op("Call", i=["@wc_wake_gather"]),
        S.op("Jump", i=[18]),                     # on at 19 (WC's 19 hook first: Cyan's actor away)
    ] + puppets("wc_wake_places", [e for e, _ in places], lambda k: S.copy_ops(sc, places[k][1], places[k][1] + 1))
      + puppets("wc_wake_gather", [e for e, _ in gathers], lambda k: S.copy_ops(sc, gathers[k][1], gathers[k][1] + 2)))
    # Vanilla's gathering (18) hides the party and Cyan's own actor (-3, stood at (11, 11) by 1),
    # then Cyan joins (20). WC through 0.6.75 went on at 19 (Jump 18), past the gathering, and gives
    # the reward instead: with Cyan out of the party -3 is a resident actor of its own, left
    # standing at (11, 11) and kept there after leaving and coming back (the user, 2026-12-17:
    # "same bug with cyan after doma dream").
    # As after Esper Mountain's statue scene: hidden, parked (WC:park_actors), then vanilla's 19
    # shows the party's leader (-3 too when Cyan leads).
    assert ms[18]["operands"]["iValues"][0] == 77 and ms[19]["operands"]["iValues"][0] == 100 and \
        ms[81]["operands"]["iValues"][1] == -3, "Cyan's gathering changed"
    S.hook(sc, 19, "wc_cyan_gone", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_cyan_hide"]),
        S.op("SysCall", s=["WC:park_actors"]),
        S.op("Jump", i=["@vanilla"]),
    ] + puppets("wc_cyan_hide", (-3,), lambda k: [S.op("Hide", kind=2)]))
    # also skip 21, Cyan learning every Bushido: the game looks Cyan up and throws if he never joined
    S.hook(sc, 20, "wc_awake", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[21]),
    ])
    return sc


def tower_scenes():
    """The two towers' story scenes (WC event/floating_continent.py statues mods, kefka_tower.py).
    In a WC game:
      * the Floating Continent's statues (sc_e_0594, map 431): Gestahl, Kefka and the Warring
        Triad over three scripts (sc_e_0594 -> sc_e_0594_b in map 641 -> sc_e_0594_1, ~2,400
        instructions of puppets and lines) go straight to their last step (sc_e_0594_2, map 631:
        the collapse's flag, the escape countdown, fc_statues' changes);
      * Kefka's Tower's first landing: no flight round the tower (sc_e_0966_2) and no talk on the
        Falcon's deck about magic vanishing (sc_e_0966_3's first-time branch): straight to the
        three parties (kt_skip's menu), then vanilla's drop from the airship."""
    out = []
    sc = S.load("sc_e_0594")
    ms = sc["Mnemonics"]
    last = S.load("sc_e_0594_1")["Mnemonics"]
    assert ms[171]["operands"]["sValues"][0] == "sc_e_0594_b" and last[109]["operands"]["sValues"][0] == "sc_e_0594_2" and \
        last[109]["operands"]["iValues"][:2] == [631, 4] and last[104]["mnemonic"] == "FadeOut", "the statues changed"
    S.hook(sc, 1, "wc_no_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        copy.deepcopy(last[104]),
        copy.deepcopy(last[109]),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0594")))

    sc = S.load("sc_e_0966_1")
    ms = sc["Mnemonics"]
    assert ms[9]["operands"]["iValues"][:3] == [217, 1, 11] and ms[12]["operands"]["sValues"][0] == "sc_e_0966_3", \
        "Kefka's Tower landing changed"
    wc_jump(sc, 9, 11, "wc_no_scene")
    out.append((sc, S.path("sc_e_0966_1")))

    sc = S.load("sc_e_0966_3")
    ms = sc["Mnemonics"]
    assert ms[8]["operands"]["iValues"][:3] == [217, 1, 62] and ms[65]["operands"]["sValues"][0] == "sc_e_0966_3_1", \
        "Kefka's Tower deck changed"
    wc_jump(sc, 8, 61, "wc_no_scene")
    out.append((sc, S.path("sc_e_0966_3")))
    return out


def wor_scenes():
    """World of Ruin story scenes on the way to checks. In a WC game:
      * Figaro's cave (WC event/figaro_castle_wor.py figaro_cave_mod; WC's start sets
        THIEVES_FIGARO_CAVE_TURTLE and SIEGFRIED_FIGARO_CAVE_CHEST, which show both scenes): WC
        keeps the cave's two scenes and only removes their lines (SNES CA/7703 "now, where are
        we", CA/770F "here, boy", CA/7722 "presto", CA/77A3 Siegfried's "on the hum"). At the
        pond (sc_e_0667 in map 449, entered with ScenarioFlag2 75 set by WC's start) Gerad's
        thieves call the turtle and ride off (sc_e_0667_1, its five lines skipped; Gerad looks
        like the reward: tools/wc_npcs.py); at the cave's far end (sc_map_30641_7, ScenarioFlag2
        74) Siegfried runs off (sc_e_0670, his line skipped). Until 0.6.75 the port cut both
        scenes (the user: "no cutscene in figaro cave wor like there is in the snes");
      * Mobliz (sc_e_0707, map 213): no Katarin's-baby scene before Phunbaba (WC: "katarin
        pregnant scene", "jump straight to attacking phunbaba"): his trigger at once;
      * Gau's father's house in the WoR (sc_e_0959, map 314): with Sabin and Gau, no repairman
        scene (Gau dressed up, the dinner): the old man's lines only."""
    out = []
    f = [p for p in S.all_paths("sc_e_0667") if "Map_30641_2" in p]
    assert len(f) == 1, "Figaro cave's pond not found"
    sc = S.load_path(f[0])
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [75, 0, 5] and ms[3]["operands"]["sValues"][0] == "sc_e_0667_1" and \
        ms[2]["operands"]["iValues"][:3] == [76, 1, 5] and \
        ms[6]["operands"]["iValues"][:2] == [448, 1] and not ms[6]["operands"]["sValues"][0], "Figaro cave's pond changed"
    f = S.all_paths("sc_e_0667_1")
    assert len(f) == 1, "Figaro cave's pond scene not found"
    sc = S.load_path(f[0])
    ms = sc["Mnemonics"]
    lines = (6, 9, 11, 12, 13)
    assert [ms[i]["operands"]["sValues"][0] for i in lines] == [f"E0667_00_451_a_0{n}" for n in range(1, 6)] and \
        all(ms[i]["mnemonic"] == "Msg" for i in lines) and ms[17]["operands"]["iValues"][0] == 76, \
        "Figaro cave's pond scene changed"
    for at in lines:
        skip_at(sc, at, f"wc_no_line_{at}")
    out.append((sc, f[0]))

    sc = S.load("sc_map_30641_7")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [74, 0, 5] and ms[2]["operands"]["iValues"][:3] == [77, 1, 5] and \
        ms[3]["operands"]["sValues"][0] == "ev_e_0670" and ms[5]["label"], "Figaro cave's far end changed"
    sc = S.load("sc_e_0670")
    ms = sc["Mnemonics"]
    assert ms[4]["mnemonic"] == "Msg" and ms[4]["operands"]["sValues"][0] == "E0670_00_454_a_01" and \
        ms[6]["operands"]["iValues"][0] == 77 and ms[7]["mnemonic"] == "SysCall", "Siegfried's run changed"
    skip_at(sc, 4, "wc_no_line")
    skip_at(sc, 7, "wc_no_line_close")        # the timed close of that line's window
    out.append((sc, S.path("sc_e_0670")))

    sc = S.load("sc_e_0707")
    ms = sc["Mnemonics"]
    assert ms[49]["operands"]["iValues"][0] == 99 and ms[50]["operands"]["sValues"][0] == "ev_e_0709", "Mobliz WoR's arrival changed"
    S.hook(sc, 1, "wc_no_scene", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla")] + S.copy_ops(sc, 49, 52))
    out.append((sc, S.path("sc_e_0707")))

    sc = S.load("sc_e_0959")
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "BranchByCharacter" and ms[2]["operands"]["iValues"][3] == 22 and \
        ms[35]["operands"]["sValues"][0] == "sc_e_0959_1", "Gau's father WoR changed"
    wc_jump(sc, 2, 3, "wc_no_scene")       # as without Sabin: his lines
    # and as without Gau: vanilla shows Gau in the leader's place for his "Uwao...ooo..." and
    # puts the leader back; the line is skipped in a WC game, so all that showed was the leader
    # turning into Gau and back (the user's Deck, 2026-11-14, Shadow leading). WC's check is the
    # WoB house (map 73); this one is only the old man
    assert ms[5]["mnemonic"] == "BranchByCharacter" and ms[5]["operands"]["iValues"][:2] == [12, 1] and \
        ms[13]["operands"]["iValues"][0] == 59 and ms[19]["label"], "Gau's father WoR's Gau changed"
    wc_jump(sc, 5, 19, "wc_no_gau")
    out.append((sc, S.path("sc_e_0959")))
    return out


def doma_dream():
    """Cyan's dream (WC event/doma_wor.py): WC skips Elayne and Owain asking the party to save
    Cyan, and their farewell after Wrexsoul (with the sword, the flashes, Cyan kneeling). The
    PR's dream also has three flashbacks of Cyan's family (touch events: training, fishing, the
    "do you love me?" scene). In a WC game:
      * arriving in the dream's Doma (sc_e_0935_1, map 530): its save point and flags, no scene;
      * the flashbacks (sc_map_30850 doesn't place the first two; sc_e_0938's door is a door);
      * after Wrexsoul (sc_e_0939_1): WC cuts Cyan, his wife and his son out of the throne room. The leader stands there
        alone, two lights meet over the throne and the sword comes down; then the reward, and the castle where the party
        wakes (sc_e_0939_2), with vanilla's recovery. A character joins before it, with the party menu."""
    out = []
    sc = S.load("sc_e_0935_1")
    ms = sc["Mnemonics"]
    assert ms[6]["mnemonic"] == "FadeIn" and ms[8]["mnemonic"] == "SysCall" and ms[45]["mnemonic"] == "StopBGM" and \
        ms[52]["operands"]["sValues"][0] == "ev_e_0935_1" and ms[56]["operands"]["iValues"][0] == 195 and \
        ms[59]["mnemonic"] == "AutoSave" and ms[60]["mnemonic"] == "ShowMapTitle", "the dream's Doma changed"
    S.hook(sc, 1, "wc_no_scene", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla")]
           + S.copy_ops(sc, 8, 9)          # the dizziness the bridge started: over
           + S.copy_ops(sc, 45, 46)        # vanilla's scene ends with the music stopped
           + S.copy_ops(sc, 52, 53) + S.copy_ops(sc, 56, 59) + S.copy_ops(sc, 6, 7) + S.copy_ops(sc, 59, 62))
    out.append((sc, S.path("sc_e_0935_1")))

    sc = S.load("sc_map_30850")
    ms = sc["Mnemonics"]
    assert ms[4]["operands"]["sValues"][0] == "ev_e_0936" and ms[7]["operands"]["sValues"][0] == "ev_e_0937" and \
        ms[9]["label"], "the family flashbacks changed"
    wc_jump(sc, 3, 9, "wc_no_scene")
    out.append((sc, S.path("sc_map_30850")))

    sc = S.load("sc_e_0938")
    ms = sc["Mnemonics"]
    assert ms[2]["operands"]["iValues"][:3] == [198, 1, 5] and ms[3]["operands"]["sValues"][0] == "sc_e_0938_1" and \
        ms[6]["operands"]["iValues"][:2] == [536, 1], "the third flashback's door changed"
    wc_jump(sc, 2, 5, "wc_no_scene")
    out.append((sc, S.path("sc_e_0938")))

    # Doma's bedroom (sc_map_20451_4, map 300) offers the dream's bed (ev_e_0895) instead of the
    # inn's (ev_e_0894) only with Cyan in the party, exactly 4 members, Mt. Zozo's Cyan back
    # (ScenarioFlag2 109) and the dream not done (199). WC's bed (doma_wor.py sleep_mod) asks for
    # the WoR (this map), the check not done and Cyan recruited (its gate, with -cg): any party.
    # The user's Deck, 2026-11-12 (seed gaadl68ix7j4, Cyan a starting character): "i rested in
    # wor doma and didn't get the doma dream event".
    sc = S.load("sc_map_20451_4")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "BranchByCharacter" and ms[1]["operands"]["iValues"][3] == 8 and \
        ms[3]["operands"]["iValues"][0] == 109 and ms[4]["operands"]["iValues"][:3] == [199, 1, 8] and \
        ms[6]["operands"]["sValues"][0] == "ev_e_0895" and ms[9]["operands"]["sValues"][0] == "ev_e_0894", \
        "Doma's bedroom changed"
    S.hook(sc, 1, "wc_dream_bed", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 199, 1, 8),                  # the dream done: the inn's bed (on at 9)
        if_flag(WC_FLAGS, CHECK_FLAGS["doma_wor"], 1, 8),
    ] + gate("doma_wor", 8) + [
        S.op("Jump", i=[5]),                                  # the dream's bed (on at 6)
    ])
    out.append((sc, S.path("sc_map_20451_4")))

    # The dream's bed (sc_e_0895). Vanilla puts Cyan's own entity (-3) and slots 2-4 in the beds,
    # moves Cyan to the reserve (MoveReserveCayenne: throws when Cyan never joined) and splits the
    # party (SeparateCorpsAtDreamscape: the first two members left go into two slots, so fewer than
    # 3 besides Cyan leaves nobody); the two are found again in the Dreamscape (ScenarioFlag2 181,
    # 183; until both, ev_e_0900 bars the way to the Stooges). WC's bed keeps the party as it is:
    # the leader in Cyan's bed, no Dream Stooges introducing themselves, and neither vanilla's
    # removal of Cyan (3F 02 00, in the intro WC branches over) nor its "remove first 2 characters
    # in party" (WC: the followers hidden). In a WC game: slots 1-4 in the beds (the leader in
    # Cyan's), the rest, the dream's screen effect, both companions found, into the dream.
    sc = S.load("sc_e_0895")
    ms = sc["Mnemonics"]
    assert ms[11]["operands"]["iValues"][0] == 76 and ms[19]["mnemonic"] == "FadeIn" and \
        ms[54]["mnemonic"] == "ScreenEffect" and ms[56]["mnemonic"] == "FadeOut" and \
        ms[57]["operands"]["sValues"][0] == "控えに移動：カイエン" and \
        ms[58]["operands"]["sValues"][0] == "夢のダンジョン：分離" and \
        ms[59]["operands"]["sValues"][0] == "sc_e_0895_1", "Doma's bed changed"
    assert [ms[i]["operands"]["iValues"][1] for i in range(77, 81)] == [-3, -1002, -1003, -1004], "Doma's beds changed"
    beds = [(84, 88), (90, 94), (96, 100), (102, 106)]       # Cyan's (bottom left), then slots 2-4's
    S.hook(sc, 11, "wc_rest", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_beds"]),
    ] + S.copy_ops(sc, 12, 20) + S.copy_ops(sc, 54, 57) + [
        flag("ScenarioFlag2", 181),
        flag("ScenarioFlag2", 183),
    ] + S.copy_ops(sc, 59, 60) + [
        S.op("Exit"),
    ] + puppets("wc_beds", [-1001, -1002, -1003, -1004], lambda k: S.copy_ops(sc, *beds[k])))
    out.append((sc, S.path("sc_e_0895")))

    sc = S.load("sc_e_0939_1")
    ms = sc["Mnemonics"]
    assert ms[89]["mnemonic"] == "FadeOut" and ms[93]["operands"]["sValues"][0] == "sc_e_0939_2", "after Wrexsoul changed"
    assert [ms[n]["operands"]["iValues"][0] for n in (60, 66, 75, 77)] == [306, 331, 351, 360] and \
        [ms[n]["operands"]["iValues"][1] for n in (99, 104, 105, 106, 107, 310, 311, 332, 333)] == \
        [17, 9, 10, 1, 14, 18, 20, 20, 18] and ms[325]["mnemonic"] == "PlayAnim", "the sword's coming changed"
    light = lambda x: [S.op("SetPos", i=[x, 12], s=["kirakira_anime"], kind=2)] + S.copy_ops(sc, 325, 326)
    meet = S.copy_ops(sc, 337, 339)
    meet[0]["operands"]["iValues"][:2] = [25, 7]
    hide, stand = [S.op("Hide", kind=2)], [S.op("SetPos", i=[25, 16], s=["WalkB"], kind=2)]
    places = [(17, hide), (-1001, stand), (0, S.copy_ops(sc, 123, 124)), (9, S.copy_ops(sc, 126, 127)),
              (10, S.copy_ops(sc, 129, 130)), (1, hide), (14, S.copy_ops(sc, 135, 136))]
    S.hook(sc, 1, "wc_sword", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + if_person("doma_wor", "@wc_joins") + [
        S.op("Jump", i=["@wc_throne"]),
        S.label("wc_joins"),
    ] + give("doma_wor") + [
        S.label("wc_throne"),
        S.op("Call", i=["@wc_sword_places"]),
    ] + S.copy_ops(sc, 2, 4) + [
        S.op("Wait", r=[0.35]),
    ] + S.copy_ops(sc, 57, 60) + [
        S.op("Call", i=["@wc_lights"]),
    ] + S.copy_ops(sc, 61, 63) + S.copy_ops(sc, 64, 66) + [
        S.op("Call", i=["@wc_lights_meet"]),
    ] + S.copy_ops(sc, 67, 71) + [
        S.op("Wait", r=[0.7]),
    ] + S.copy_ops(sc, 75, 80) + [                  # the three lights come down, and the sword
        if_flag(WC_FLAGS, CHECK_FLAGS["doma_wor"], 1, "@wc_told"),
    ] + give("doma_wor") + [
        S.label("wc_told"),
    ] + S.copy_ops(sc, 86, 95)
      + puppets("wc_sword_places", [e for e, _ in places], lambda k: places[k][1])
      + puppets("wc_lights", (18, 20), lambda k: light((26, 24)[k]))
      + puppets("wc_lights_meet", (18, 20), lambda k: copy.deepcopy(meet)))
    out.append((sc, S.path("sc_e_0939_1")))
    return out


def doma_wor_throne():
    """Doma's throne (sc_e_0940, map 304): the seed's second reward instead of Alexander."""
    sc = S.load("sc_e_0940")
    ms = sc["Mnemonics"]
    assert ms[3]["operands"]["sValues"][0] == "E0940_00_304_a_01" and ms[4]["mnemonic"] == "GetItem", "Doma throne changed"
    reward_at(sc, 3, "doma_wor", then=5, n=1, check="doma_wor_throne")
    return sc


def mobliz_wor_start():
    """Mobliz in the WoR (WC event/mobliz_wor.py, gate Terra; map 207): the last Phunbaba scene
    (sc_e_0709_2) only with the gate met. Its music: WC (phunbaba_mod) replaces Katarin's scene
    with The Unforgiven (StartSong 0x32) before the fight, where the PR's scene stops the music
    (after the battle the field went on in silence)."""
    sc = S.load("sc_e_0709_2")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "StopBGM" and ms[2]["mnemonic"] == "PlayEnvSe", "Mobliz's last scene's start changed"
    gate_at(sc, 1, "mobliz_wor")
    S.hook(sc, 2, "wc_bgm", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("PlayBGM", i=[15, 1]),
    ])
    # Between the fights WC cuts Terra's part (NOPs at CC/4C88 "TERRA!!", CC/4C97 "turn terra into
    # esper", and CC/4CCA-4CEC: Terra's join, Optimize, Morph): a character reward joins the
    # party before the second fight if Phunbaba 3's breath left room (character_mod's
    # add_character), an esper or item reward nobody. The PR's scene walks Terra up (7), says her
    # name (8), turns her into an esper (9-18), joins, optimizes, heals and morphs her (19-24);
    # all of it goes, so the second fight is the party Phunbaba 3 left (WC re-skins the walking
    # figure as the reward; the PR's is Terra's own actor, so none walks up here)
    assert ms[7]["mnemonic"] == "Call" and ms[7]["operands"]["iValues"][0] == 38 and \
        ms[19]["operands"]["sValues"][0] == "メンバー加入：ティナ" and \
        ms[20]["operands"]["sValues"][0] == "最強装備：ティナ" and \
        ms[24]["mnemonic"] == "AddCondition" and ms[24]["operands"]["iValues"][0] == 684 and \
        ms[25]["mnemonic"] == "EncountBoss" and ms[25]["operands"]["iValues"][0] == 424, "Mobliz's Terra scene changed"
    S.hook(sc, 7, "wc_no_terra", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:join_before mobliz_wor 0"]),
        S.op("Jump", i=[24]),                  # on at 25: Phunbaba 4
    ])
    return sc


def mobliz_wor():
    """After the last Phunbaba (sc_e_0709_3): the seed's reward before the vanilla done flag
    (ScenarioFlag2 100)."""
    sc = S.load("sc_e_0709_3")
    ms = sc["Mnemonics"]
    assert ms[85]["mnemonic"] == "SetFlag" and ms[85]["operands"]["iValues"][0] == 100, "Mobliz WoR changed"
    assert ms[5]["operands"]["iValues"][0] == 88 and ms[83]["operands"]["iValues"][0] == 636 and \
        ms[84]["mnemonic"] == "FadeIn", "Mobliz's last scene changed"
    # WC (event/mobliz_wor.py "phunbaba 4 battle, esper terra and children scene") skips Terra's
    # scene with the children after the fight: the scene's end positions, then the reward
    S.hook(sc, 5, "wc_no_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=[636]),
        S.op("Jump", i=[83]),                  # on at 84: fade in, the reward (85)
    ])
    # the reward, then WC's party pick: RecruitAndSelectParty for a character, and for an esper or
    # item REFRESH_CHARACTERS_AND_SELECT_PARTY unless -srp3 (Phunbaba 3's breath sent up to two
    # to the airship; with -srp3 another boss fought there instead)
    S.hook(sc, 85, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:has -srp3"]),
    ] + give("mobliz_wor", pick="unless_scratch") + [
        S.op("Jump", i=["@vanilla"]),
    ])
    return sc


def mobliz_fenrir():
    """Mobliz's basement (sc_e_0651, map 212): no Fenrir in a WC game (WC starts with GOT_FENRIR:
    the esper is in its reward pool); the vanilla taken flag (ScenarioFlag2 64) as vanilla."""
    sc = S.load("sc_e_0651")
    ms = sc["Mnemonics"]
    assert ms[6]["mnemonic"] == "GetItem" and ms[6]["operands"]["iValues"][0] == 78 and ms[2]["mnemonic"] == "Msg", "Fenrir changed"
    S.hook(sc, 2, "wc_skip", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[6]),                       # on at 7: the taken flag
    ])
    return sc


def doom_gaze_start():
    """Doom Gaze (WC event/doom_gaze.py, gate Setzer): the battle in the WoR sky (sc_e_0964) only
    with the gate met."""
    sc = S.load("sc_e_0964")
    gate_at(sc, 1, "doom_gaze")
    return sc


def doom_gaze_met():
    """After the sky's own fight (sc_e_0964_1): beaten whatever Doom Gaze's kept HP is with -dgne (falcon_helm)."""
    sc = S.load("sc_e_0964_1")
    assert sc["Mnemonics"][1]["mnemonic"] == "Branch" and sc["Mnemonics"][2]["mnemonic"] == "SysCall", "after the sky's fight changed"
    S.hook(sc, 1, "wc_beaten", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:has -dgne"]),
        if_flag(WC_FLAGS, SCRATCH, 0, "@vanilla"),
        S.op("Jump", i=[1]),
    ])
    return sc


def doom_gaze():
    """After it, on the Falcon (sc_e_0964_2, map 268): the seed's reward instead of Bahamut."""
    sc = S.load("sc_e_0964_2")
    ms = sc["Mnemonics"]
    assert ms[15]["operands"]["sValues"][0] == "E0965_00_268_a_02" and ms[17]["mnemonic"] == "GetItem", "Doom Gaze changed"
    # the vanilla done flag (ScenarioFlag2 216: no more Doom Gaze in the sky) sits between the
    # line and the magicite: the reward block sets it, then on at 18
    S.hook(sc, 15, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("doom_gaze", [("ScenarioFlag2", 216)]) + [S.op("Jump", i=[17])])
    return sc


def magitek_tubes():
    """The Magitek Research Facility's tube switch (sc_e_0402, map 403).

    SNES WC's esper_tubes_mod gives no reward here, and skips the story of the tubes: the leader steps back two cells, the
    lift brings Cid up, he says "Quick! Over here!" (the one line left) and goes back to it. The party walks there, rides down
    (sc_e_0403) and talks to him (sc_e_0404) for the mine cart: magitek_escape() below. Cid's way in and out are vanilla's
    own (ops 219-223, 227-228 and 1113-1116), as is what the room is left with (123, 130-136).
    The factory's third reward is later, at the former Setzer meetup after the mine cart."""
    sc = S.load("sc_e_0402")
    ms = sc["Mnemonics"]
    assert [ms[i]["mnemonic"] for i in range(124, 130)] == ["GetItem"] * 6 and ms[123]["operands"]["iValues"][0] == 192 and \
        ms[130]["operands"]["sValues"][0] == "ev_e_0403" and ms[132]["operands"]["sValues"][0].endswith("セリス") and \
        [ms[i]["mnemonic"] for i in range(133, 136)] == ["RemoveCondition", "RecoveryHP", "RecoveryMP"] and \
        ms[203]["operands"]["iValues"][:3] == [2, 6, 218] and ms[1109]["operands"]["iValues"][:3] == [0, 6, 1112] and \
        ms[1]["operands"]["iValues"][0] == 142 and ms[131]["operands"]["iValues"][0] == 1118, "factory tubes changed"
    S.hook(sc, 1, "wc_tubes", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("magitek_factory", "@closed") + [
    ] + S.copy_ops(sc, 1, 4) + [                                     # the switch goes over
        S.op("StopBGM", r=[0.7]),
        S.op("SetPuppet", i=[0, -1001, "@leader"], kind=2),
        S.op("SetPuppet", i=[1, 6, "@cid"], kind=2),
        S.op("SetPuppet", i=[2, 4, "@lift"], kind=2),
        S.op("ExecPuppet"),
    ] + S.copy_ops(sc, 120, 121) + S.copy_ops(sc, 1109, 1111) + [    # Quick! Over here!
        flag("ScenarioFlag1", 192),
    ] + S.copy_ops(sc, 130, 132) + S.copy_ops(sc, 133, 136) + [
        S.op("Exit"),
        S.label("leader", kind=2),
        S.op("Move", i=[2, 2, 1], kind=2),
        S.op("LookAt", i=[1], kind=2),
        S.op("Exit", kind=2),
        S.label("cid", kind=2),
    ] + S.copy_ops(sc, 219, 223) + [
        S.op("Move", i=[3, 8, 6], kind=2),
        S.op("LookAt", i=[3], kind=2),
        S.op("Exit", kind=2),
        S.label("lift", kind=2),
    ] + S.copy_ops(sc, 227, 230) + [
        S.label("closed"),
        S.op("Exit"),
    ])
    return sc


VECTOR_MAP, VECTOR_POINT = 143, 9       # Vector, where the mine cart comes out (sc_e_0404_7)
VECTOR_WORLD = (WOB_MAP, 27, 121, 189)  # the WoB outside Vector: point 27 at (121, 189)
REWARD_PERSON = 56                      # ev_e_0405's Setzer in the room, who looks like the reward (wc_npcs.py); vanilla's
                                        # scene walks the character himself (-10) up instead, who would always be Setzer
CRANES = 441                            # the Cranes' party (sc_e_0405_4's EncountBoss)


def magitek_escape():
    """The Magitek Factory's way out (WC event/magitek_factory.py minecart_mod, crane_battle_mod,
    after_cranes_mod): WC skips the elevator ride with Cid, Cid's scene and the escape's story,
    keeps the mine cart ride (its fights and Number 128) and the Cranes, then puts the party
    on the airship outside Vector (WoB 120, 188). In vanilla the cart ends in Vector where Setzer
    joins (sc_e_0405), the Cranes attack the Blackjack, and the story goes on to Zozo (Maduin's
    flashback); the escape flag (ScenarioFlag1 194, set by Cid's scene) also brings that back on
    every later visit. In a WC game:
      * the elevator (sc_e_0403, map 403) takes the party straight down to Cid (map 404; the
        elevator's done flag, ScenarioFlag1 193);
      * talking to Cid (sc_e_0404) starts the mine cart at once, without the escape flag;
      * the ride is WC's shorter one, three fights before Number 128 instead of five;
      * the cart's arrival in Vector plays as it is (sc_e_0404_8) and leaves the party free there;
      * the way out of Vector (sc_e_0405, its three tiles) brings the reward's person instead of
        Setzer, the reward and the Cranes, and after them the party is in the air over Vector on the
        Blackjack (moved there, as WC does). The fight's follow-up is the arrival's
        script, which is in Vector's map package (a battle's follow-up loads from the map it
        starts on, vanilla's sc_e_0405_5 is the deck's) and runs only once before the reward: the
        check's done flag tells the two apart."""
    out = []
    sc = S.load("sc_e_0403")
    ms = sc["Mnemonics"]
    assert ms[7]["operands"]["iValues"][:2] == [625, 1] and ms[7]["operands"]["sValues"][0] == "sc_e_0403_1", "factory elevator changed"
    S.hook(sc, 1, "wc_elevator", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        flag("ScenarioFlag1", 193),
        S.op("ChangeMap", i=[404, 1]),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0403")))

    sc = S.load("sc_e_0404")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Jump" and ms[22]["operands"]["iValues"][0] == 194 and \
        ms[23]["operands"]["iValues"][0] == 177 and ms[24]["operands"]["sValues"][0] == "sc_e_0404_1", "Cid's scene changed"
    S.hook(sc, 1, "wc_cid", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        fade_out(),
    ] + S.copy_ops(sc, 23, 25) + [
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0404")))

    # the ride: WC's is shorter, three fights before Number 128 instead of five. The second fight is followed by the
    # fifth stretch (its own scripts are in map 586's package: sc_e_0404_4 is the one that goes there).
    sc = S.load("sc_e_0404_2")
    ms = sc["Mnemonics"]
    assert ms[44]["mnemonic"] == "Encount" and ms[44]["operands"]["sValues"][0] == "sc_e_0404_3", "the cart's second fight changed"
    fight = copy.deepcopy(ms[44])
    fight["operands"]["sValues"][0] = "sc_e_0404_4"
    S.hook(sc, 44, "wc_short_ride", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), fight, S.op("Exit")])
    out.append((sc, S.path("sc_e_0404_2")))

    fifth = S.load("sc_e_0404_5")
    assert fifth["Mnemonics"][3]["mnemonic"] == "ChangeMap" and \
        fifth["Mnemonics"][3]["operands"]["sValues"][0] == "sc_e_0404_5", "the cart's fifth stretch changed"
    sc = S.load("sc_e_0404_4")
    S.hook(sc, 1, "wc_short_ride", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), *S.copy_ops(fifth, 2, 4), S.op("Exit")])
    out.append((sc, S.path("sc_e_0404_4")))

    boss = S.load("sc_e_0405_4")["Mnemonics"][236]
    assert boss["mnemonic"] == "EncountBoss" and boss["operands"]["iValues"][0] == CRANES and \
        boss["operands"]["sValues"][0] == "sc_e_0405_5", "the Cranes changed"
    cranes = copy.deepcopy(boss)
    cranes["operands"]["sValues"][0] = "sc_e_0404_8"
    sc = S.load("sc_e_0405")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "RemoveTelepoCache" and ms[3]["operands"]["iValues"][0] == 20 and \
        ms[14]["operands"]["sValues"][0].endswith("セッツァー"), "Setzer's meet-up changed"
    assert ms[21]["operands"]["iValues"][:2] == [0, -10] and ms[26]["label"] == "1_00" and ms[31]["label"] == "1_01" and \
        ms[37]["label"] == "1_02", "Setzer's walk changed"
    S.hook(sc, 1, "wc_cranes", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["magitek_factory_3"], 1, "@fight"),
        S.op("Call", i=["@wc_meet"]),       # the person comes up to the party
    ] + give("magitek_factory", n=2, check="magitek_factory_3") + [
        S.label("fight"),
        cranes,
        S.op("Exit"),
    ] + puppets("wc_meet", (REWARD_PERSON, -1001, 0),
                lambda k: S.copy_ops(sc, *((27, 30), (32, 36), (38, 39))[k])))
    out.append((sc, S.path("sc_e_0405")))

    after = S.load("sc_e_0405_5")["Mnemonics"][4]     # vanilla's way out after the Cranes
    assert after["operands"]["iValues"][:2] == list(VECTOR_WORLD[:2]), "after the Cranes changed"
    sc = S.load("sc_e_0404_8")
    ms = sc["Mnemonics"]
    assert ms[2]["operands"]["sValues"][0] == "ev_e_0405" and ms[7]["mnemonic"] == "FadeIn", "Vector arrival changed"
    world, _, x, y = VECTOR_WORLD
    S.hook(sc, 1, "wc_after_cranes", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["magitek_factory_3"], 0, "@vanilla"),     # the cart's arrival
        # the Blackjack to Vector and, as on the SNES, the party in flight (the wheel's own arrival)
        S.op("SetVehicle", i=[BLACKJACK, world, x, y, 1, 3]),
        flag("TreasureFlag4", 135),
        S.op("SysCall", s=[GPS_TO_PLAYER]),
        S.op("ChangeMap", i=[world, 1, 0, 0, 1, 0], s=["sc_e_BJoutboard_1"]),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0404_8")))
    return out


def arrive_on_entry(sc, x, y, label="wc_arrive"):
    """SNES WC ends some checks with a LoadMap onto a cell where the PR map has no arrival point.
    The check's end sets ARRIVE and changes map to an existing point; the map's own script `sc`
    (hooked at 1), in a WC game with ARRIVE set, clears it and puts the party's leader on (x, y)
    facing down, then runs as on any entry (its entities, music). A point added to the map instead
    would be lost on chest maps (a seed rewrites their entity_default from the game's), and an
    arrival script skips the map script (the camp came back without its chest)."""
    S.hook(sc, 1, label, [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, ARRIVE, 0, "@vanilla"),
        reset(WC_FLAGS, ARRIVE),
        S.op("Call", i=[f"@{label}_place"]),
        S.op("Jump", i=["@vanilla"]),
    ] + puppets(f"{label}_place", (-1001,),
                lambda k: [S.op("SetPos", i=[x, y], s=["Default"], kind=2), S.op("LookAt", i=[2], kind=2)]))


def thamasa_wor_map():
    """Strago's house, WoR (sc_map_20461_6, map 311 = SNES 0x15d, same cells): the Veldt cave's
    end puts the party at SNES WC's (61, 13) (veldt_cave)."""
    sc = S.load("sc_map_20461_6")
    assert sc["Mnemonics"][1]["mnemonic"] == "Branch", "Strago's house map changed"
    arrive_on_entry(sc, 61, 13)
    return sc


def narshe_mines_map():
    """The Narshe mines (sc_map_30011_2, map 318 = SNES 0x33, same cells): Moogle Defense's end
    puts the party at SNES WC's (14, 11), by the way north (moogle_defense)."""
    sc = S.load("sc_map_30011_2")
    assert sc["Mnemonics"][1]["mnemonic"] == "Branch", "Narshe mines map changed"
    arrive_on_entry(sc, 14, 11)
    return sc


def skip_at(sc, at, label="wc_skip"):
    """In a WC game, the vanilla instruction at `at` doesn't run (on at at + 1)."""
    S.hook(sc, at, label, [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[at]),
    ])


def lone_wolf():
    """Helping the hanging NPC on Narshe's cliffs gives WC's first Lone Wolf reward."""
    sc = S.load("sc_e_0438")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "SysCall" and ms[6]["operands"]["iValues"][0] == 57 \
        and ms[41]["operands"]["iValues"][0] == 189 and ms[43]["mnemonic"] == "Wait" \
        and ms[49]["mnemonic"] == "Calc" and ms[50]["operands"]["iValues"][0] == 244 \
        and ms[244]["label"] == "delete_trigger" and ms[248]["operands"]["iValues"][:2] == [3, 34], \
        "Mog's rescue scene changed"
    saved_moogle = ("ScenarioFlag1", 215)
    clear_cliff = S.copy_ops(sc, 49, 51)
    rescue = S.copy_ops(sc, 6, 7) + S.copy_ops(sc, 41, 42) + S.copy_ops(sc, 43, 44)
    # Clear the cliff before handing off to the reward dialog or party selection.
    S.hook(sc, 1, "wc_lone_wolf", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag1", 216, 1, "@closed"),  # chose Lone Wolf
        if_flag(WC_FLAGS, CHECK_FLAGS["lone_wolf"], 1, "@recover"),
    ] + gate("lone_wolf", "@closed") + rescue + clear_cliff + give("lone_wolf", [saved_moogle], theme=48) + [
        S.op("Exit"),
        S.label("recover"),
        # An older build could leave the triggers live after marking the reward collected.
        flag(*saved_moogle),
    ] + clear_cliff + [
        S.label("closed"),
        S.op("Exit"),
    ])
    return sc


def lone_wolf_confront():
    """The Lone Wolf holding Mog at the cliff's edge (sc_e_0437): his "You'll never get this Gold
    Hairpin!" names the seed's second reward (WC randomizes it; the user, 2026-12-17: "he says
    gold hairpin and i'm not convinced that's the case"), and Mog's "Kupo!" goes, as SNES WC
    drops it (lone_wolf.py dialog_mod)."""
    sc = S.load("sc_e_0437")
    ms = sc["Mnemonics"]
    assert ms[3]["operands"]["sValues"][0] == "E0437_00_020_a_02" \
        and ms[10]["operands"]["sValues"][0] == "E0437_00_020_a_04", "Lone Wolf at the cliff changed"
    skip_at(sc, 3)
    S.hook(sc, 10, "wc_lone_wolf_taunt", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:lone_wolf_taunt E0437_00_020_a_04"]),
        S.op("Jump", i=["@vanilla"]),
    ])
    return sc


def lone_wolf_chase():
    """The chase's start: the step trigger at the cliffs' entrance (ev_e_0436, cell (32, 20); sc_e_0436:
    Lone Wolf seen and running off, then ScenarioFlag1 213). WC gates the chase itself on Mog
    (lone_wolf.py chase_mod, CD/3D4: ReturnIfAny Mog not recruited): no Mog, no thief. Gated only at
    sc_e_0438, the chase played and then talking at the cliff did nothing (a player's MC seed,
    2026-12-02: "wasted a lot of time figuring out how to trigger it")."""
    sc = S.load("sc_e_0436")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Call" and ms[4]["mnemonic"] == "SetFlag" \
        and ms[4]["operands"]["iValues"][0] == 213, "Lone Wolf chase changed"
    gate_at(sc, 1, "lone_wolf")
    return sc


def lone_wolf_hairpin():
    """The Lone Wolf's loot (sc_e_0439): the seed's second reward instead of the Gold Hairpin."""
    sc = S.load("sc_e_0439")
    ms = sc["Mnemonics"]
    assert ms[3]["operands"]["sValues"][0] == "E0439_00_020_a_03" and ms[10]["mnemonic"] == "GetItem" \
        and ms[5]["operands"]["sValues"][0] == "E0439_00_020_a_02", "hairpin changed"
    gate_at(sc, 1, "lone_wolf", check="lone_wolf_2", blocked=[("ScenarioFlag1", 215)])
    # "Snatched the treasure from Lone Wolf!" stays as it is: the taunt that names the Gold
    # Hairpin is sc_e_0437's (lone_wolf_confront). This line once got the taunt's text instead.
    reward_at(sc, 3, "lone_wolf", n=1, check="lone_wolf_2")
    skip_at(sc, 5)   # Mog's "Kupo..." as he falls (SNES WC: "lone wolf kupo before mog falls")
    skip_at(sc, 10)
    return sc


def lone_wolf_cave():
    """The WoR Moogle Cave holds whichever Lone Wolf reward was not chosen on the cliff."""
    sc = S.load("sc_e_0778")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "StopEnvSe" and ms[45]["operands"]["iValues"][0] == 137, \
        "Moogle Cave reward scene changed"
    S.hook(sc, 1, "wc_lone_wolf_cave", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag1", 215, 1, "@reward2"),  # saved the cliff moogle
        if_flag("ScenarioFlag1", 216, 1, "@reward1"),  # saved Lone Wolf
        S.op("Exit"),                                    # cliff choice not made yet
        S.label("reward1"),
        if_flag(WC_FLAGS, CHECK_FLAGS["lone_wolf"], 1, "@closed"),
    ] + give("lone_wolf", n=0, check="lone_wolf") + [
        flag("ScenarioFlag2", 137),
        S.op("Exit"),
        S.label("reward2"),
        if_flag(WC_FLAGS, CHECK_FLAGS["lone_wolf_2"], 1, "@closed"),
    ] + give("lone_wolf", n=1, check="lone_wolf_2") + [
        flag("ScenarioFlag2", 137),
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ])
    return sc


def daryl_tomb_entrance():
    """Daryl's Tomb entrance (WC event/daryl_tomb.py, gate Setzer; map 455).  The PR map uses
    ScenarioFlag2 83 (the vanilla Kohlingen/Setzer story state) to decide whether the entrance
    trigger exists.  WC recruits Setzer without setting that story flag, so a valid gated party
    saw only the sealed wall.  In WC, expose the trigger from the character gate instead, and use
    the current party leader for the opening gesture (SNES WC's PARTY0) rather than requiring
    Setzer to be in the active party.

    ScenarioFlag2 84 is the PR's "tomb entrance open" state.  Preserve vanilla outside WC, and
    repair that flag from WC's completed-check flag for progressed saves."""
    out = []

    sc = S.load("sc_map_30650")
    ms = sc["Mnemonics"]
    assert ms[3]["mnemonic"] == "Branch" and ms[3]["operands"]["iValues"][:3] == [84, 1, 8] \
        and ms[5]["operands"]["iValues"][:3] == [83, 0, 11] \
        and ms[6]["operands"]["sValues"][0] == "ev_e_0682", "Daryl's Tomb entrance map changed"
    S.hook(sc, 3, "wc_daryl_entrance", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 84, 1, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["daryl_tomb"], 1, "@done"),
    ] + gate("daryl_tomb", "@closed") + [
        S.op("SetEntities", s=["ev_e_0682"]),
        S.op("Exit"),
        S.label("done"),
        flag("ScenarioFlag2", 84),
        S.op("SetEntities", s=["ev_e_0682_1"]),
        S.op("Call", i=[13]),
        S.op("Exit"),
        S.label("closed"),
        S.op("SetEntities", s=["ev_e_0001"]),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_map_30650")))

    sc = S.load("sc_e_0682")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "PlayBGM" and ms[5]["operands"]["sValues"][0] == "E0682_00_455_a_01" \
        and ms[24]["operands"]["sValues"][0] == "ev_e_0682_1" \
        and ms[25]["operands"]["iValues"][0] == 84, "Daryl's Tomb opening scene changed"
    S.hook(sc, 1, "wc_daryl_entrance", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("daryl_tomb", "@closed") + [
        S.op("PlayBGM", i=[16, 1]),
        S.op("Call", i=["@wc_step_out"]),          # the three others, round the leader, as on both consoles
        S.op("Wait", r=[0.35]),
        S.op("Call", i=["@wc_leader_opens"]),
        S.op("Wait", r=[0.7]),
    ] + S.copy_ops(sc, 10, 14) + [
        S.op("Wait", r=[0.7]),
        S.op("Call", i=["@wc_step_in"]),
        S.op("SetEntities", s=["ev_e_0682_1"]),
        flag("ScenarioFlag2", 84),
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ] + puppets("wc_leader_opens", (-1001,), lambda k: [
        S.op("PlayAnim", i=[0, 1], s=["HandUpB"], kind=2),
    ]) + puppets("wc_step_out", (-1002, -1003, -1004), lambda k: [
        S.op("SetPos", i=[0, 0, 0, 1], s=["Default"], kind=2),
        S.op("Move", i=[(1, 3, 2)[k], 1, -1], kind=2),
        S.op("LookAt", i=[0], kind=2),
    ]) + puppets("wc_step_in", (-1002, -1003, -1004), lambda k: [
        S.op("Move", i=[(3, 1, 0)[k], 1, 6], kind=2),
        S.op("Hide", kind=2),
    ]))
    out.append((sc, S.path("sc_e_0682")))
    return out


def daryl_tomb():
    """Daryl's tomb's end (WC event/daryl_tomb.py, gate Setzer; map 577): the seed's reward instead
    of Setzer's join.  SNES WC returns to the opened tomb staircase and makes that staircase a
    normal WoR exit; it does not run the vanilla Falcon-acquisition scene."""
    sc = S.load("sc_e_0703")
    assert sc["Mnemonics"][8]["operands"]["sValues"][0].endswith("セッツァー"), "Daryl's tomb changed"
    assert sc["Mnemonics"][1]["mnemonic"] == "RemoveTelepoCache", "Daryl's tomb's warp reset moved"
    # vanilla clears the Warp record before flying off in the Falcon; WC stays in the tomb, so it
    # keeps the record (cleared, a Warp Stone there went to a black screen). skip_at first: the
    # gate's hook then carries the skip's jump as its vanilla instruction
    skip_at(sc, 1)
    gate_at(sc, 1, "daryl_tomb")
    S.hook(sc, 8, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        fade_in(),                         # the vanilla join point follows FadeOut
    ] + give("daryl_tomb") + [
        S.op("Exit"),                     # no sc_e_0703_1 Falcon scene
    ])
    return sc


def baren_falls_jump():
    """Baren Falls' ledge (sc_e_0215, map 372; WC event/baren_falls.py, gate Sabin): the jump only
    with the gate met, and no free Cyan / Shadow joining on the way down."""
    sc = S.load("sc_e_0215")
    ms = sc["Mnemonics"]
    assert ms[5]["operands"]["sValues"][0].endswith("カイエン") and ms[7]["operands"]["sValues"][0].endswith("シャドウ"), "falls changed"
    gate_at(sc, 1, "baren_falls")
    skip_at(sc, 5)
    skip_at(sc, 7)
    return sc


def baren_falls():
    """The riverside after the falls (sc_e_0218_2, map 376): the seed's reward instead of naming
    Gau, his join and his running off."""
    sc = S.load("sc_e_0218_2")
    ms = sc["Mnemonics"]
    assert ms[24]["operands"]["sValues"][0].startswith("名前入力") and ms[35]["operands"]["sValues"][0].endswith("ガウ") \
        and ms[39]["operands"]["sValues"][0].startswith("メンバー離脱"), "riverside changed"
    assert ms[10]["operands"]["iValues"][0] == 171 and ms[12]["mnemonic"] == "Call", "riverside's Gau scene changed"
    assert ms[8]["mnemonic"] == "PlayBGM" and ms[8]["operands"]["iValues"][0] == 19, "riverside's music changed"
    # WC ("Play Song Gau"): Gau's theme, or the reward character's
    S.hook(sc, 8, "wc_theme", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla")] + reward_theme("baren_falls", 19) +
           [S.op("Jump", i=[8])])
    skip_at(sc, 24)
    # WC ("baren falls gau moving/naming", "gau runs off") has no Gau scene: past the river's
    # flags (9, 10), the reward.  WC's after_battle_mod / already_complete_mod also bring the
    # airship to the landing on every jump. PR places the player at (192, 105) on exit,
    # and the player must stand on the airship tile to board (GitHub issue 3).
    S.hook(sc, 12, "wc_no_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SetVehicle", i=[BLACKJACK, WOB_MAP, BAREN_LANDING[0], BAREN_LANDING[1], 1, 3]),
        flag("TreasureFlag4", 135),               # released / boardable
        S.op("Jump", i=[34]),
    ])
    reward_at(sc, 35, "baren_falls", then=40)
    return sc


def south_figaro():
    """South Figaro's basement (WC event/south_figaro.py, gate Celes; map 50): talking to Celes
    gives the seed's reward at once. WC asks nothing and plays no scene (the vanilla question
    "(Remove her bindings.)", Locke and Celes' talk and walk, the heal: all skipped; the user's
    playtest, 2026-11-06): the reward, she's gone (op 41), freed (42), the sleeping guard's
    after-line (45)."""
    sc = S.load("sc_e_0079")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Select" and ms[40]["operands"]["sValues"][0].endswith("セリス") \
        and ms[43]["mnemonic"] == "RecoveryHP" and ms[45]["mnemonic"] == "Calc", "South Figaro changed"
    S.hook(sc, 1, "wc_gate", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("south_figaro", "@closed") + [
        S.op("Jump", i=[40 - 1]),
        S.label("closed"),
        S.op("Exit"),
    ])
    reward_at(sc, 40, "south_figaro")
    S.hook(sc, 43, "wc_no_heal", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[45 - 1]),
    ])
    return sc


# The WoR throne room (PR map 260). The SNES has one throne room (map 58) for both worlds, so
# WC's throne check stays open in the WoR; the PR split the room in two, and its WoR copy has no
# Edgar layer or script of its own. build() adds both (wc_npcs.wor_throne_layer).
WOR_THRONE_ROOM = ("map_20371", "Map_20371", "Map_20371_13")


def wor_throne_rel(name):
    group, folder, room = WOR_THRONE_ROOM
    return f"{group}/Assets/GameAssets/Serial/Res/Map/{folder}/{room}/{name}"


def figaro_castle_wob():
    """Figaro Castle's throne (WC event/figaro_castle_wob.py, gate Edgar; map 34, and in the WoR
    map 260): the seed's reward on talking to the throne NPC, with no Edgar story scene.  The
    reward NPC is entity 18; entity 20 is the unrelated soldier below the throne.  The same script
    serves the WoR throne room's copy of the layer."""
    sc = figaro_throne_reward()
    return [(sc, S.path("sc_e_0029")),
            (copy.deepcopy(sc), os.path.join(P.VANILLA, *wor_throne_rel("sc_e_0029.json").split("/")))]


def figaro_throne_reward():
    sc = S.load("sc_e_0029")
    assert sc["Mnemonics"][12]["operands"]["sValues"][0].endswith("エドガー"), "Figaro WoB changed"
    S.hook(sc, 1, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["figaro_castle_wob"], 1, "@closed"),
    ] + gate("figaro_castle_wob", "@closed") + [
        flag("ScenarioFlag1", 17),         # named Edgar: the throne actor stays gone on reload
        S.op("Call", i=["@hide_throne"]),
    ] + give("figaro_castle_wob") + [
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ] + puppets("hide_throne", (18,), lambda k: [S.op("Hide", kind=2)]))
    return sc


def figaro_shop(name):
    """WC uses Figaro's post-Kefka WoB inventories from the start.  Those are the copies whose
    products the seed randomizes; the PR's initial copies deliberately remain vanilla."""
    sc = S.load(name)
    ms = sc["Mnemonics"]
    assert all(ms[at]["operands"]["iValues"][:3] == [138, 1, target]
               for at, target in ((4, 7), (32, 35), (61, 64))), f"{name} changed"
    for at, target in ((4, 7), (32, 35), (61, 64)):
        S.hook(sc, at, "wc_shop", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            S.op("Jump", i=[target]),
        ])
    return sc


def figaro_shops():
    # the World of Balance castle (map 20051) and the World of Ruin one (map 20371): without the WoR pair a WC game
    # that never set ScenarioFlag1 138 (Kefka at Narshe) bought from the vanilla initial shops there (a player, 2026-12-09)
    return [(figaro_shop(name), S.path(name)) for name in ("sc_npc_20051_11_1", "sc_npc_20051_12_1",
                                                          "sc_npc_20371_11_1", "sc_npc_20371_12_1")]



def mt_kolts_start():
    """Mt. Kolts (WC event/mt_kolts.py, gate Sabin; map 343): Vargas only with the gate met.

    WC removes the pre-Vargas party scene.  Besides its dialogue, PR turns the current party into
    fixed-position scene puppets there; entering that scene and then taking WC's short reward path
    leaves those sprites parked off-map.  Start the encounter directly with the real party."""
    sc = S.load("sc_e_0055")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "BranchByPlayerDirection" and ms[23]["mnemonic"] == "EncountBoss" \
        and ms[23]["operands"]["sValues"][0] == "sc_e_0055_1", "Mt. Kolts opening changed"
    S.hook(sc, 1, "wc_mt_kolts", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("mt_kolts", "@closed") + [
        copy.deepcopy(ms[23]),
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ])
    return sc


def mt_kolts_map():
    """Reload map 343 once for completed saves made by the old shortened Vargas ending.

    Its leftover scene puppets are runtime map entities, so an ordinary map transition destroys
    them and reconstructs the party followers.  Point 2 is the normal lower entrance beside the
    check.  The repair flag is set before the transition to make the reload non-recursive."""
    sc = S.load("sc_map_30360")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Call" and ms[2]["operands"]["iValues"][:3] == [40, 1, 6] \
        and ms[7]["operands"]["iValues"][:3] == [41, 1, 10], "Mt. Kolts map changed"
    S.hook(sc, 1, "wc_mt_kolts_repair", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag1", 41, 0, "@vanilla"),
        if_flag(WC_FLAGS, MT_KOLTS_REPAIRED, 1, "@vanilla"),
        flag(WC_FLAGS, MT_KOLTS_REPAIRED),
        fade_out(),
        S.op("ChangeMap", i=[343, 2]),
        S.op("Exit"),
    ])
    return sc


def mt_kolts():
    """After Vargas (sc_e_0055_1): restore the battle data, then finish the check directly.
    WC's esper/item path has no reunion scene; taking the same compact path for every PR reward
    also avoids running a Sabin-specific scene with an arbitrary recruited character."""
    sc = S.load("sc_e_0055_1")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "SysCall" and ms[44]["operands"]["sValues"][0].endswith("マッシュ"), "Mt. Kolts changed"
    # the battle party's restore pairs with the save in the fight's Sabin event (sc_b_0055 Event00),
    # which a WC game doesn't play (boss_battle_events): nothing to restore
    assert ms[1]["operands"]["sValues"][0] == "バトルデータ復元：sc_b_0055", "Mt. Kolts' restore changed"
    skip_at(sc, 1, "wc_no_restore")
    S.hook(sc, 2, "wc_finish", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        flag("ScenarioFlag1", 41),
        fade_in(),
    ] + give("mt_kolts") + [
        flag(WC_FLAGS, MT_KOLTS_REPAIRED),
        fade_out(),
        S.op("ChangeMap", i=[343, 2]),
        S.op("Exit"),
    ])
    return sc


def magitek_024_start():
    """The Magitek Factory's Number 024 (sc_e_0401, map 402): the fight only with the gate met."""
    sc = S.load("sc_e_0401")
    gate_at(sc, 1, "magitek_factory", check="magitek_factory_2")
    return sc


def magitek_024():
    """After Number 024 (sc_e_0401_1): the factory's second reward, before the done flag (ScenarioFlag1 191)."""
    sc = S.load("sc_e_0401_1")
    ms = sc["Mnemonics"]
    assert ms[3]["mnemonic"] == "SetFlag" and ms[3]["operands"]["iValues"][0] == 191, "Number 024 changed"
    reward_at(sc, 3, "magitek_factory", then="keep", n=1, check="magitek_factory_2")
    return sc


def doma_stooges():
    """Cyan's dream (Dreamscape, map 521): after the Three Stooges (sc_e_0901_1) Doma's third reward,
    before the done flag (ScenarioFlag2 184)."""
    sc = S.load("sc_e_0901_1")
    ms = sc["Mnemonics"]
    assert ms[4]["mnemonic"] == "SetFlag" and ms[4]["operands"]["iValues"][0] == 184, "Stooges changed"
    reward_at(sc, 4, "doma_wor", then="keep", n=2, check="doma_wor_3")
    return sc


def doma_stooges_lines():
    """The Dream Stooges' lines (the user's Deck, 2026-11-12: "i'm gettting dialogue on the three
    stooges during doma dream"). The PR gives them no speaker, so the plugin's story rule read
    them as narration. WC event/doma_wor.py stooges_mod removes "back off" (finding each of the
    first two: sc_e_0896, sc_e_0898), "we're the 3 stooges" and "let's rumble" (all three, before
    the fight: sc_e_0901). In a WC game none shows; their hops, flashes and the fight stay."""
    out = []
    for name, ats, keys in (("sc_e_0896", (2,), ["E0896_00_520_a_01"]),
                            ("sc_e_0898", (2,), ["E0896_00_520_a_01"]),
                            ("sc_e_0901", (7, 10), ["E0895_00_300_a_04", "E0901_00_529_a_01"])):
        sc = S.load(name)
        ms = sc["Mnemonics"]
        assert [ms[i]["operands"]["sValues"][0] for i in ats] == keys and all(ms[i]["mnemonic"] == "Msg" for i in ats), \
            f"{name}: the Stooges' lines moved"
        for at in ats:
            skip_at(sc, at, f"wc_no_line_{at}")
        out.append((sc, S.path(name)))
    return out


JOIN, GAU = "メンバー加入：", "ガウ"   # "member joins: ", Gau


def veldt():
    """The Veldt (WC event/veldt.py, gate Gau): Gau's dried-meat scene (sc_e_0239_b, in two maps)
    gives the seed's reward instead of Gau's join (ScenarioFlag1 126 as vanilla)."""
    out = []
    for f in S.all_paths("sc_e_0239_b"):
        sc = S.load_path(f)
        ms = sc["Mnemonics"]
        joins = [n for n, m in enumerate(ms) if m["mnemonic"] == "SysCall"
                 and (m["operands"].get("sValues") or [""])[0] == JOIN + GAU]
        if not joins:
            continue                # Map_40009's copy is a variant without the join
        assert len(joins) == 1, f"{f}: Gau's join at {joins}"
        gate_at(sc, 1, "veldt")
        reward_at(sc, joins[0], "veldt")
        reward = next(s["EntryPoint"] for s in sc["Segments"] if s["Label"] == "wc_reward")
        # The PR follows the dried-meat battle with Gau's full 46-line recruitment scene.
        # WC has no story scene here: mark the vanilla event complete, show the reward, and
        # continue to its ordinary return-map instruction. Keep the vanilla path outside WC.
        S.hook(sc, 2, "wc_skip_story", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            flag("ScenarioFlag1", 126),
            fade_in(),
            S.op("Jump", i=[reward]),
        ])
        # The vanilla return launches sc_e_0239 on the world map. That is a second Gau
        # tutorial and it explicitly calls LoseVehicle(Blackjack). Return to the same map
        # point without a continuation script so WC keeps its parked airship.
        S.hook(sc, 107, "wc_return", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            S.op("ChangeMap", i=[1, 16]),
        ])
        out.append((sc, f))
    assert out, "no copy of Gau's scene has his join"
    return out


def veldt_world():
    """The world map's Gau script (sc_e_0239, map 1), which the dried meat's first-join branch
    reserves (Current.ReserveScriptGauFirstJoin). Vanilla parks the Blackjack at (1, 1), boards
    and leaves it, and moves the party to the scene map 574 (sc_e_0239_b), which ends at the
    Crescent Mountain cave (world map point 16). WC gives the reward in the battle and the
    party stays where it fought; the plugin turns that reservation away in a WC game
    (WcEvents.GauFirstJoin_Prefix). If it still runs there (a reservation from before that fix,
    a save made mid-way): the reward on the spot if the check is open, never the parking, the
    boarding or the scene map (the user's seed, 2026-11-11: two fades, vanilla Gau, the cave)."""
    sc = S.load("sc_e_0239")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Branch" and ms[2]["mnemonic"] == "SetVehicle" and ms[5]["mnemonic"] == "ChangeMap" \
        and ms[5]["operands"]["sValues"][0] == "sc_e_0239_b", "the world map's Gau script changed"
    S.hook(sc, 1, "wc_stay", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["veldt"], 1, "@done"),
        fade_in(),
    ] + give("veldt", flags=[("ScenarioFlag1", 126)]) + [
        S.label("done"),
        S.op("Exit"),
    ])
    return sc


def veldt_battle():
    """The Veldt's battle controller: WC skips the vanilla Leap tutorial and, once dried
    meat succeeds, the three Gau dialogue lines. The BattleJoin call remains because it queues
    the post-battle field script; that script now grants the reward immediately (veldt above)."""
    f = os.path.join(P.VANILLA, "battle_script", "Assets", "GameAssets", "Serial", "Res",
                     "Battle", "BattleScript", "sc_b_0239.json")
    sc = S.load_path(f)
    ms = sc["Mnemonics"]
    assert ms[4]["mnemonic"] == "Branch" and ms[5]["mnemonic"] == "SysCall", "Veldt tutorial changed"
    assert ms[61]["mnemonic"] == "BattleInteractive" and ms[67]["mnemonic"] == "SysCall", "Veldt dried-meat event changed"
    # Jump [5] resumes at 6 (Loop), omitting sc_b_0036's tutorial launch.
    S.hook(sc, 4, "wc_skip_tutorial", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[5]),
    ])
    # Jump [66] resumes at 67: queue the post-battle event, without Gau's dialogue.
    S.hook(sc, 61, "wc_skip_dried_meat_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[66]),
    ])
    # The reward itself is the plugin's, in the dried meat's two SysCalls (event 00 "バトル加入：ガウ",
    # event 01 "ガウ初回予約": WcEvents); its line goes in the battle's own message window right
    # after, before the battle ends: Msg [2, 0], the battle's notice ("Dispelled the curse on the
    # shield!", MSG_SYSTEM_041), as WC shows "Received the Magicite" in the battle (the user,
    # 2026-11-11: not the plugin's overlay box). No fanfare: the game's battle notices have none.
    assert ms[67]["operands"]["sValues"][0] == "バトル加入：ガウ"         and ms[75]["operands"]["sValues"][0] == "ガウ初回予約"         and ms[68]["mnemonic"] == "BattlePause" and ms[76]["mnemonic"] == "BattleForceExitOnSave", "Veldt Gau joins changed"
    for at, name in ((68, "wc_reward_line_00"), (76, "wc_reward_line_01")):
        S.hook(sc, at, name, [
            if_flag(WC_FLAGS, REWARD_LINE, 0, "@vanilla"),
            reset(WC_FLAGS, REWARD_LINE),
            S.op("Msg", i=[2, 0], s=["WC_REWARD"]),
        ])
    return [(sc, f)]


def ultima_intros():
    """The two Ultimas' opening lines (the user, 2026-11-11: "ultima buster shouldn't have in battle
    introductory text"). WC removes them from the SNES AI (data/enemy_script_dialogs.py, always:
    AtmaWeapon's "My name is Atma..." 0x85, Atma's "I'm Atma..." 0x8b); the PR moved them into the
    fights' battle scripts, shown with the battle paused: Ultima Weapon (SNES AtmaWeapon, sc_b_0592,
    4 lines of 3 s) and Ultima Buster (SNES Atma in Kefka's Tower, sc_b_0977, 7 lines of 3 s).
    A WC game jumps over the lines; the pause, its end and Ultima Buster's light stay."""
    out = []
    for name, first, last, after in (("sc_b_0592", 17, 20, "SysCall"), ("sc_b_0977", 19, 25, "PlayBattleEffect")):
        f = os.path.join(P.VANILLA, "battle_script", "Assets", "GameAssets", "Serial", "Res",
                         "Battle", "BattleScript", name + ".json")
        sc = S.load_path(f)
        ms = sc["Mnemonics"]
        assert all(ms[i]["mnemonic"] == "Msg" for i in range(first, last + 1)) and ms[last + 1]["mnemonic"] == after,             f"{name}'s intro changed"
        # Jump [last] resumes at last + 1: the lines skipped
        S.hook(sc, first, "wc_no_intro", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            S.op("Jump", i=[last]),
        ])
        out.append((sc, f))
    return out


def nelapa_battle():
    """Nelapa's PR battle controller (sc_b_2019) calls its bespoke Doom/laugh
    setup from the main battle loop.  That syscall is tied to the original
    Floating Continent party; when boss shuffle puts a copied Nelapa party on
    another check's background, it never reaches its done state and monopolizes
    the fight by running the opening again and again.

    In WC mode Nelapa runs the SNES script through the enemy-AI plugin.  That
    script targets each party slot with Doom once, sets its private switch, and
    then advances to ordinary turns.  Skip only the PR duplicate here; retain
    the controller's countdown checks and normal battle synchronization.
    """
    f = os.path.join(P.VANILLA, "battle_script", "Assets", "GameAssets", "Serial", "Res",
                     "Battle", "BattleScript", "sc_b_2019.json")
    sc = S.load_path(f)
    ms = sc["Mnemonics"]
    assert ms[8]["mnemonic"] == "SysCall" and ms[8]["operands"]["sValues"][0] == "ネラパ死の宣告" \
        and ms[9]["mnemonic"] == "SysCall", "Nelapa's battle loop changed"
    # Jump [8] resumes at the original instruction 9, immediately after the
    # bespoke opening syscall.  Vanilla mode still executes it unchanged.
    S.hook(sc, 8, "wc_snes_doom_once", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[8]),
    ])
    return [(sc, f)]


def wrexsoul_battle():
    """Wrexsoul's PR battle controller (sc_b_0939) owns a forced opening Fury/Zinger action.

    WC's -wnz option removes both the first Zinger and its dialogue from Wrexsoul's SNES AI.
    Leaving PR's duplicate Event00 in place asks the hybrid WC AI monster to perform that removed
    action and the controller waits forever: the enemies are visible and every player ATB gauge is
    full, but no command window opens.  Its later Soul Saver check has the same dependency: after
    battle control is released it hides the enemies while waiting for possession state that -wnz
    can never create.  For a WC seed with -wnz, release the battle pause/UI lock directly and use
    the normal AI/synchronization loop, omitting both possession-only calls.  Other seeds and
    vanilla keep the original controller.
    """
    f = os.path.join(P.VANILLA, "battle_script", "Assets", "GameAssets", "Serial", "Res",
                     "Battle", "BattleScript", "sc_b_0939.json")
    sc = S.load_path(f)
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "WaitToBattleStart" and ms[2]["mnemonic"] == "BattleInteractive" \
        and ms[3]["mnemonic"] == "BattlePause" and ms[4]["mnemonic"] == "Call", \
        "Wrexsoul's opening changed"
    assert ms[20]["operands"]["sValues"][0] == "HideBattleUI" and ms[21]["mnemonic"] == "Msg" \
        and ms[22]["operands"]["sValues"][0] == "ShowBattleUI" \
        and ms[26]["operands"]["sValues"][0] == "敵バトル行動：ヒューリー", \
        "Wrexsoul's Fury event changed"
    S.hook(sc, 4, "wc_no_zinger", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:has -wnz"]),
        if_flag(WC_FLAGS, SCRATCH, 0, "@vanilla"),
        S.op("BattleInteractive", i=[1]),
        S.op("BattlePause", i=[0]),
        S.op("Jump", i=[5]),                    # resume at ExecBattleAI, original instruction 6
    ])
    assert ms[9]["mnemonic"] == "Call" and ms[9]["operands"]["iValues"][0] == 15 \
        and ms[10]["mnemonic"] == "SyncBattleAI", "Wrexsoul's Soul Saver loop changed"
    S.hook(sc, 9, "wc_no_zinger_soul_saver", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:has -wnz"]),
        if_flag(WC_FLAGS, SCRATCH, 0, "@vanilla"),
        S.op("Jump", i=[9]),                    # resume at SyncBattleAI, original instruction 10
    ])
    return [(sc, f)]


def boss_dies(sc, at, unit):
    """A boss whose own battle script ends the fight (BattleForceExit, BattleForceExitOnSave at `at`) leaves no spoils: the
    PR pays a fight only when its monsters die. On the SNES the same bosses die after their scene (F5 in their AI), and WC
    gives them experience, magic points and a prize, so its players are paid (2027-01-01, beside the SNES: Ultros in the
    Flame Eater's place, 8100 each). In a WC game the script lets the fight go on with the boss dead and is over: won."""
    S.boss_falls(sc, at, unit, if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), "wc_boss_dies")


def ultros_battles():
    """Ultros' fights' battle-script scenes (the user's Deck, 2026-11-12: "i was also getting
    dialogue during an ultros battle"; the boss shuffle had put Ultros 1, with his Lete River
    battle script, in the Dream Stooges' place). WC removes Ultros' battle chatter in all four
    fights (data/enemy_script_dialogs.py cleanup_mod) and the scenes around them; the PR moved
    those scenes into the fights' battle scripts, where the plugin's story rule doesn't reach:
      * sc_b_0065 (Ultros 1, the Lete River): when he dives (Event00) the party's whole raft talk
        plays with battle animations (Sabin's jump into the river: WC's lete_river.py removes the
        scene after Ultros). A WC game: the dive, no "*sploosh!*" / "*glub glub...*", the music
        stopped and the fight's statuses cleared as vanilla, then the fight ends;
      * sc_b_0547 (Ultros 3, Esper Mountain): Event00 is Relm arriving and joining the fight
        (SysCall バトル参戦：リルム) with the sketch scene: WC blanks that battle event
        (esper_mountain.py "esper mountain ultros battle relm appears"): nothing, the event marked
        done; Event_01's defeat lines ("How can this be?...", WC removes 0x50) don't show.
    The PR AI's own chatter for Ultros 2 and 3 (sc_ai_12D/12E) is the plugin's: AI scripts can't
    read story flags (WcEvents.WcRemovedBattleLines)."""
    out = []
    base = os.path.join(P.VANILLA, "battle_script", "Assets", "GameAssets", "Serial", "Res", "Battle", "BattleScript")
    f = os.path.join(base, "sc_b_0065.json")
    sc = S.load_path(f)
    ms = sc["Mnemonics"]
    assert ms[13]["label"] == "Event00" and [ms[i]["operands"]["sValues"][0] for i in (24, 25)] == \
        ["E0065_01_347_b_15", "E0065_01_347_b_16"] and ms[27]["mnemonic"] == "StopBGM" and ms[30]["mnemonic"] == "PlayBGM" \
        and ms[91]["mnemonic"] == "Wait" and ms[92]["mnemonic"] == "BattleForceExit", "Lete River Ultros' battle script changed"
    S.hook(sc, 24, "wc_no_ultros_lines", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), S.op("Jump", i=[26])])
    S.hook(sc, 30, "wc_no_raft_talk", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), S.op("Jump", i=[90])])
    boss_dies(sc, 92, 5)
    out.append((sc, f))

    f = os.path.join(base, "sc_b_0547.json")
    sc = S.load_path(f)
    ms = sc["Mnemonics"]
    assert ms[17]["label"] == "Event00" and ms[27]["operands"]["sValues"][0] == "バトル参戦：リルム" \
        and ms[88]["mnemonic"] == "Calc" and ms[88]["operands"]["iValues"][:2] == [2, 1] and ms[89]["mnemonic"] == "Return" \
        and ms[90]["label"] == "Event_01" and [ms[i]["operands"]["sValues"][0] for i in (94, 95, 96)] == \
        ["E0547_01_425_b_29", "E0547_01_425_b_30", "E0547_01_425_b_31"], "Esper Mountain Ultros' battle script changed"
    S.hook(sc, 18, "wc_no_relm", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), S.op("Jump", i=[87])])
    S.hook(sc, 94, "wc_no_ultros_lines", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), S.op("Jump", i=[96])])
    boss_dies(sc, 101, 5)
    out.append((sc, f))
    return out


def boss_battle_events():
    """Other bosses' battle-script scenes WC removes (the audit after Ultros, 2026-11-12: every PR
    battle script and monster AI that shows lines, against WC's source). WC blanks these SNES battle
    events (their event modules' Reserve(0x10xxxx, ...)); the PR plays them in the fights' battle
    scripts, which the plugin's story rule doesn't reach. In a WC game:
      * Vargas (sc_b_0055; mt_kolts.py "vargas battle sabin appears", "sabin death sentence",
        "sabin pummeled vargas"): Event00 (Sabin joins the fight, the party is blown away, Vargas'
        Death Sentence on him) and Event01 (the Blitz lesson) only mark themselves done; a Pummel
        still ends the fight as the PR's (Event02) but says nothing. Without them Vargas is fought
        down as any boss (his PR AI's normal death, IsCheckHp 0 -> 普通に倒す); the field after the
        fight skips the battle party's restore (mt_kolts), which only Event00 saved;
      * Tunnel Armor (sc_b_0086; south_figaro_cave_wob.py "tunnel armor battle dialog"): Celes and
        Locke's talk about Runic; the ATB reset stays;
      * the Whelk (sc_b_0011; whelk.py "wedge/vicks whelk battle animation"): Biggs and Wedge's lines
        and poses;
      * Kefka at Narshe (sc_b_0460_1; WC's SNES fight has no talk, kefka_narshe_dialog_mod removes
        his flee line): the opening talk (Event00) and "Oh! / Th-the door is opening!" (Event02);
        the Terra-esper ending (Event01, sc_b_0460_2) comes from the field scene WC's Narshe Battle
        skips (narshe_battle);
      * Kefka's last form (sc_b_2022; kefka_tower.py "kefka tower kefka battle intro", animations
        kept): "Life... Dreams... Hope..." and its two lines."""
    out = []
    base = os.path.join(P.VANILLA, "battle_script", "Assets", "GameAssets", "Serial", "Res", "Battle", "BattleScript")

    def script(name):
        f = os.path.join(base, name + ".json")
        return S.load_path(f), f

    def skip(sc, at, to, label):
        """In a WC game the code at `at` goes on at `to` + 1."""
        S.hook(sc, at, label, [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), S.op("Jump", i=[to])])

    sc, f = script("sc_b_0055")
    ms = sc["Mnemonics"]
    assert ms[26]["label"] == "Event00" and ms[33]["operands"]["sValues"][0] == "バトル参戦：マッシュ" \
        and ms[106]["operands"]["iValues"][:2] == [1, 1] and ms[107]["mnemonic"] == "Return" \
        and ms[108]["label"] == "Event01" and ms[131]["operands"]["iValues"][:2] == [1, 2] and ms[132]["mnemonic"] == "Return" \
        and ms[133]["label"] == "Event02" and [ms[i]["mnemonic"] for i in (138, 139, 140, 142, 145)] == \
        ["Msg", "PlayBattleEffect", "Msg", "BattleCondition", "BattleForceExitOnSave"], "Vargas' battle script changed"
    skip(sc, 27, 105, "wc_no_sabin")              # on at 106: the event done (1)
    skip(sc, 109, 130, "wc_no_blitz_lesson")      # on at 131: done (2)
    skip(sc, 138, 140, "wc_no_pummel_lines")      # on at 141: Vargas falls, the fight ends
    boss_dies(sc, 145, 9)
    out.append((sc, f))

    sc, f = script("sc_b_0086")
    ms = sc["Mnemonics"]
    assert ms[15]["label"] == "Event00" and all(ms[i]["mnemonic"] == "Msg" for i in range(18, 23)) \
        and ms[24]["operands"]["sValues"][0].startswith("ATB"), "Tunnel Armor's battle script changed"
    skip(sc, 18, 22, "wc_no_runic_talk")
    out.append((sc, f))

    sc, f = script("sc_b_0011")
    ms = sc["Mnemonics"]
    assert ms[15]["label"] == "Event00" and ms[18]["mnemonic"] == "SysCall" and ms[42]["operands"]["sValues"][0] == "E0011_01_323_b_06" \
        and ms[43]["mnemonic"] == "SysCall", "the Whelk's battle script changed"
    skip(sc, 18, 42, "wc_no_biggs_wedge")         # on at 43: the side's depth back, the UI
    out.append((sc, f))

    sc, f = script("sc_b_0460_1")
    ms = sc["Mnemonics"]
    assert ms[18]["label"] == "Event00" and ms[24]["operands"]["sValues"][0] == "E0460_01_606_b_01" \
        and ms[42]["mnemonic"] == "SysCall" and ms[105]["label"] == "Event02" \
        and [ms[i]["operands"]["sValues"][0] for i in (111, 112)] == ["E0460_01_606_b_09", "E0460_01_606_b_10"], \
        "Narshe Kefka's battle script changed"
    skip(sc, 20, 41, "wc_no_kefka_talk")          # on at 42: the look after the event, the UI back
    skip(sc, 111, 112, "wc_no_kefka_flee_lines")
    out.append((sc, f))

    sc, f = script("sc_b_2022")
    ms = sc["Mnemonics"]
    assert [ms[i]["operands"]["sValues"][0] for i in (93, 94, 95)] == ["E1004_00_571_b_01", "E1004_00_571_b_02", "E1004_00_571_b_03"], \
        "the last battle's script changed"
    skip(sc, 93, 95, "wc_no_kefka_intro")
    out.append((sc, f))
    return out


MAGIMASTER_DEFEATED = ("ScenarioFlag2", 168)   # sc_e_0881_1 (WC: DEFEATED_MAGIMASTER)
STRAGO_TOWER_DONE = ("ScenarioFlag2", 136)     # sc_e_0776's tail: the tower's foot scene is over
FANATICS_TOWER_FOOT = "map_30700/Assets/GameAssets/Serial/Res/Map/Map_30700/Map_30700"
FANATICS_TOWER_EXIT_CELLS = range(9, 20)       # the floor row above the exits (the ring has 13-15)


def fanatics_tower_map():
    """The Cultists' Tower's foot (sc_map_30700): vanilla places the Relm/Strago triggers
    (ev_e_0776) while Relm is in the party and Strago isn't recruited. WC (event/fanatics_tower.py
    relm_event_mod) has no Relm condition: the follower check opens once the MagiMaster is beaten."""
    sc = S.load("sc_map_30700")
    ms = sc["Mnemonics"]
    assert ms[5]["mnemonic"] == "BranchByCharacter" and ms[5]["operands"]["iValues"][:4] == [9, 1, 0, 8] \
        and ms[6]["operands"]["iValues"][:3] == [136, 1, 8] and ms[7]["operands"]["sValues"][0] == "ev_e_0776" \
        and ms[8]["mnemonic"] == "Nop", "Cultists' Tower foot changed"
    S.hook(sc, 5, "wc_follower_triggers", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(*MAGIMASTER_DEFEATED, 0, 8),
        if_flag(*STRAGO_TOWER_DONE, 1, 8),
        S.op("Jump", i=[6]),                 # on at 7: SetEntities ev_e_0776
    ])
    return sc


def fanatics_tower_trigger_files(out_root):
    """WC moves the tower foot's triggers to where the party comes down so it can't walk around
    them after the MagiMaster. The PR's ring surrounds the world-map entrance and the floor is wider
    than it, so copy the ring's bottom row across the whole row above the exits: nobody leaves
    without crossing it. (Vanilla: the party arrives inside the ring, so it fires first as before.)"""
    rel = f"{FANATICS_TOWER_FOOT}/ev_e_0776.json"
    doc = S.load_path(os.path.join(P.VANILLA, *rel.split("/")))
    ground = [g for g in doc["layers"] if g.get("name") == "GroundObject"]
    assert len(ground) == 1, "the tower foot's trigger layer changed"
    ring = ground[0]["objects"]
    bottom = sorted((o for o in ring if o["y"] == max(r["y"] for r in ring)), key=lambda o: o["x"])
    assert len(ring) == 8 and [o["x"] // 16 for o in bottom] == [13, 14, 15], "the tower foot's ring changed"
    here = os.path.join(P.VANILLA, *FANATICS_TOWER_FOOT.split("/"))
    ids, entities = set(), set()
    for f in os.listdir(here):
        if f.endswith(".json") and (f.startswith("ev_") or f == "entity_default.json"):
            for g in json.load(open(os.path.join(here, f), encoding="utf-8")).get("layers", []):
                for o in g.get("objects") or []:
                    ids.add(o["id"])
                    entities.add({p["name"]: p["value"] for p in o.get("properties", [])}.get("entity_id"))
    next_id, next_entity = max(ids) + 1, max(e for e in entities if e is not None) + 1
    for x in FANATICS_TOWER_EXIT_CELLS:
        if x in (13, 14, 15):
            continue
        tile = copy.deepcopy(bottom[0])
        tile.update(id=next_id, x=16 * x)
        for p in tile["properties"]:
            if p["name"] == "entity_id":
                p["value"] = next_entity
        ring.append(tile)
        next_id, next_entity = next_id + 1, next_entity + 1
    dest = os.path.join(out_root, *rel.split("/"))
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    with open(dest, "w", encoding="utf-8") as f:
        json.dump(doc, f, ensure_ascii=False, separators=(",", ":"))
    return [rel]


def fanatics_tower():
    """The Cultists' Tower's foot (gate Strago; map 476): give the seed's follower reward
    with the field visible, then hide the follower and run the common recovery tail."""
    sc = S.load("sc_e_0776")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Call" and ms[1]["operands"]["iValues"][0] == 80 and \
        ms[2]["mnemonic"] == "BranchByPlayerDirection" and ms[73]["mnemonic"] == "PlayBGM" and \
        ms[78]["mnemonic"] == "SetFlag" and ms[78]["operands"]["iValues"][0] == STRAGO_TOWER_DONE[1], \
        "Cultists' Tower changed"
    # The opening Call hides only the ring's 8 tiles: once the scene is over, the added exit-row
    # tiles (fanatics_tower_trigger_files) do nothing, in either game.
    S.hook(sc, 1, "wc_once", [
        if_flag(*STRAGO_TOWER_DONE, 0, "@vanilla"),
        S.op("Exit"),
    ])
    gate_at(sc, 1, "fanatics_tower")
    # The initial call disables the triggers. From there, keep the party on the field so the
    # reward and picker can run before the post-scene recovery, even if the player swaps leaders.
    S.hook(sc, 2, "wc_follower", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("fanatics_tower", theme=50) + [
        S.op("Call", i=["@wc_follower_gone"]),
        S.op("Jump", i=[72]),             # on at 73: field music, recovery and story flag
    ] + puppets("wc_follower_gone", (33, 15), lambda slot: [S.op(("Hide", "Show")[slot], kind=2)]))
    return sc


def fanatics_tower_dragon():
    """The Holy (White) Dragon at the tower's top (sc_e_0879_1, map 483): no Holy Lance in a WC
    game (WC: it's the dragon's drop instead); the dragon's flag (ScenarioFlag2 166) and the
    countdown (sc_e_0975, where the 8 dragons' rewards are) as vanilla."""
    sc = S.load("sc_e_0879_1")
    ms = sc["Mnemonics"]
    assert ms[3]["operands"]["sValues"][0] == "E0879_00_483_a_01" and ms[5]["mnemonic"] == "GetItem" \
        and ms[4]["operands"]["iValues"][0] == 166, "tower top changed"
    S.hook(sc, 3, "wc_no_lance", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        flag("ScenarioFlag2", 166),
        S.op("Jump", i=[5]),
    ])
    return sc


def magimaster():
    """After the MagiMaster (sc_e_0881_1, map 486): WC's Fanatic's Tower Leader check is done
    (its item is the top chest's, through the chest port)."""
    sc = S.load("sc_e_0881_1")
    ms = sc["Mnemonics"]
    assert ms[3]["mnemonic"] == "SetFlag" and ms[3]["operands"]["iValues"][0] == 168, "MagiMaster changed"
    S.hook(sc, 3, "wc_done", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        flag(WC_FLAGS, CHECK_FLAGS["fanatics_tower_2"]),
    ])
    return sc


def kefka_tower_atma():
    """Kefka's Tower (WC event/kefka_tower.py): after the Ultima Buster (WC's Atma; sc_e_0977_1,
    map 554), once the save point shows, the seed's item."""
    sc = S.load("sc_e_0977_1")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][0] == 223 and ms[9]["mnemonic"] == "SetEntities" and ms[10]["mnemonic"] == "Exit",         "Ultima Buster changed"
    reward_at(sc, 10, "kefka_tower", then="keep")
    return sc


def wc_jump(sc, at, target, label="wc_jump"):
    """In a WC game, the code at `at` goes to `target` instead (on at target + 1)."""
    S.hook(sc, at, label, [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[target]),
    ])


def fc_arrive():
    """The Floating Continent (WC event/floating_continent.py, gate Shadow; map 431): Shadow's
    scene on arrival (sc_e_0566) gives the seed's first reward instead of Shadow's join."""
    sc = S.load("sc_e_0566")
    assert sc["Mnemonics"][13]["operands"]["sValues"][0].endswith("シャドウ"), "FC arrival changed"
    reward_at(sc, 13, "floating_continent", then=17)
    return sc


def fc_airship_return():
    """(Return to the airship.) on the continent (sc_e_0567): no Shadow leaving (WC: none joined)."""
    sc = S.load("sc_e_0567")
    assert sc["Mnemonics"][9]["mnemonic"] == "BranchByCharacter", "FC return changed"
    wc_jump(sc, 9, 32)
    return sc


def fc_beast():
    """After the Ultima Weapon (sc_e_0592_1): the seed's second reward instead of Shadow leaving."""
    sc = S.load("sc_e_0592_1")
    ms = sc["Mnemonics"]
    assert ms[13]["operands"]["iValues"][0] == 35 and ms[14]["mnemonic"] == "BranchByCharacter" and ms[15]["mnemonic"] == "Exit", \
        "Ultima Weapon changed"
    reward_at(sc, 14, "floating_continent", then=15, n=1, check="floating_continent_2")
    return sc


def no_timer(sc, at):
    """WC's -etn (event timers none): the countdown at `at` (SetTimer) doesn't start. (-etr, random
    timers, is the plugin's: WcEvents.Timer_Prefix sets each countdown from the seed.)"""
    m = sc["Mnemonics"][at]
    assert m["mnemonic"] == "SetTimer" and m["operands"]["iValues"][0] == 0, f"{sc.get('Name')}[{at}] isn't a countdown"
    S.hook(sc, at, "wc_no_timer", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:hasflag -etn"]),
        if_flag(WC_FLAGS, SCRATCH, 0, "@vanilla"),
        S.op("Jump", i=[at]),
    ])


def fc_statues():
    """After the statues (sc_e_0594_2): no free Celes join; -etn: no 6:00 escape countdown."""
    sc = S.load("sc_e_0594_2")
    assert sc["Mnemonics"][15]["operands"]["sValues"][0].endswith("セリス"), "FC statues changed"
    wc_jump(sc, 14, 19)
    no_timer(sc, 4)
    return sc


def event_timers():
    """WC's -etn for the opera's 5:00 (sc_e_0330_4; the retry sc_e_0343_2 in opera_search) and the collapsing
    house's 6:00 (sc_e_0636)."""
    out = []
    for name, at in (("sc_e_0330_4", 17), ("sc_e_0636", 24)):
        sc = S.load(name)
        no_timer(sc, at)
        if name == "sc_e_0636":
            # WC: "enter collapsing house dialog" goes, with Celes stepping out of the party to speak it if she's there
            assert sc["Mnemonics"][1]["operands"]["iValues"][:4] == [7, 1, 0, 14] and \
                sc["Mnemonics"][22]["operands"]["iValues"][0] == 54, "the collapsing house changed"
            wc_jump(sc, 1, 21)
        out.append((sc, S.path(name)))
    return out


def fc_escape():
    """Back on the Blackjack after the escape (sc_e_0607_1, map 119): the seed's third reward,
    then the deck as it was: no world collapse (WC drops it), and no quake (the escape's maps,
    sc_e_0603_1-0606_1, start it to re-run on every map; vanilla stops it only on the world map
    after the collapse, sc_e_0607_7: the user's Deck, 2026-11-12, "the whole game rumbles now")."""
    sc = S.load("sc_e_0607_1")
    ms = sc["Mnemonics"]
    assert ms[14]["mnemonic"] == "ChangeMap" and ms[14]["operands"]["sValues"][0] == "sc_e_0607_2", "FC escape changed"
    assert ms[2]["operands"]["sValues"][0] == "背景変更：飛空艇（通常）" and ms[8]["operands"]["sValues"][0] == "背景変更：北の崖FO" \
        and ms[13]["mnemonic"] == "StopEnvSe", "FC escape background changed"
    stop = S.load("sc_e_0607_7")["Mnemonics"][1]
    assert stop["mnemonic"] == "Shake" and stop["operands"]["iValues"][0] == 0, "FC collapse's quake stop moved"
    # the scene has turned the deck's background to the cliff's fade-out (ms[8]): back to the
    # airship's normal one (as ms[2] set it), the scene's sound stopped (as ms[13]) and the quake
    # (vanilla's own stop: Shake 0 also ends the shake that re-runs on each map) before the deck
    # reloads through the boarding arrival, as the WC start arrives
    S.hook(sc, 11, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("floating_continent", n=2, check="floating_continent_3") + [
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        S.op("StopEnvSe", r=[0.7]),
        dict(copy.deepcopy(stop), label=""),
        S.op("SysCall", s=["背景変更：飛空艇（通常）"]),
        S.op("ChangeMap", i=[119, 1, 0, 0, 1, 0], s=["sc_e_BJinboard_1"]),
        S.op("Exit"),
    ])
    return sc


def veldt_cave_start():
    """The Veldt cave in the WoR (WC event/veldt_cave_wor.py, gate Shadow; sc_e_0744, map 492):
    with the gate closed, just the passage (no Interceptor/Behemoth King scene)."""
    sc = S.load("sc_e_0744")
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "Branch" and ms[13]["label"] and ms[14]["mnemonic"] == "ChangeMap", "Veldt cave changed"
    assert ms[5]["mnemonic"] == ms[10]["mnemonic"] == "RemoveTelepoCache", "Veldt cave's warp reset moved"
    # vanilla clears the Warp record before the Shadow/Relm scene (it then flies to Thamasa); WC
    # leaves the party in the cave after the reward, so it keeps the record (the user's game,
    # 2026-11-14: a Warp Stone after the Shadow check went to a black screen)
    skip_at(sc, 5)
    skip_at(sc, 10)
    S.hook(sc, 2, "wc_gate", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("veldt_cave_wor", "@closed") + [
        S.op("Jump", i=["@vanilla"]),
        S.label("closed"),
        S.op("Jump", i=[13]),
    ])
    return sc


VELDT_FALCON = (251, 231)          # SNES WC's airship tile outside Thamasa (WoR point 16; vanilla's flight: 250, 231)


def veldt_cave(name):
    """After the Behemoth King (both versions, map 491): the seed's reward instead of the flight
    to Thamasa; both versions marked done (ScenarioFlag2 116/117). Then, as SNES WC's
    move_to_thamasa, the Falcon outside Thamasa and the party in Strago's house (SNES 0x15d at
    61,13: thamasa_wor_map). Through 0.6.44 the party stayed in the cave (issue 10)."""
    sc = S.load(name)
    ms = sc["Mnemonics"]
    assert ms[5]["operands"]["sValues"][0] == "E0744_02_492_a_01" and ms[7]["mnemonic"] == "ChangeMap", f"{name} changed"
    S.hook(sc, 5, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("veldt_cave_wor", [("ScenarioFlag2", 116), ("ScenarioFlag2", 117)]) + [
        # the leader stands up from the scene's Dying pose (ms[4]) as vanilla's own LookDown does; it
        # carries over the map change (a map script's PlayAnim waits, and the map never fades in)
        S.op("Call", i=["@wc_stand"]),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        # on SNES WC's tile, parked to be walked up to as vanilla's own Thamasa landing does
        # (sc_e_0950_6: layer 1, facing 3). Vanilla's flight (sc_e_0744_3 [45]) uses layer 0, but
        # its scene carries on to another map: a layer-0 Falcon left for the party could be seen
        # and not boarded (the user's seed uww3davn1ct5, 2026-12-17), as the Blackjack at Nikeah
        S.op("SetVehicle", i=[FALCON, WOR_MAP, VELDT_FALCON[0], VELDT_FALCON[1], 1, 3]),
        flag(WC_FLAGS, ARRIVE),
        S.op("ChangeMap", i=[311, 1, 0, 0, 0, 0]),
        S.op("Exit"),
    ] + puppets("wc_stand", (-1001,), lambda k: [S.op("PlayAnim", i=[0, 1], s=["LookDown"], kind=2)]))
    return sc


def veldt_cave_shadow():
    return veldt_cave("sc_e_0744_2")


def veldt_cave_relm():
    return veldt_cave("sc_e_0745_2")


def lete_river_start():
    """The Lete River's raft (WC event/lete_river.py, gate Terra; sc_e_0063, map 345).

    SNES WC removes the whole first-ride heal/tutorial block, not just its dialogue.  The PR
    equivalent fades out, hides a story-party mob and runs first-ride raft choreography before
    changing to the river script.  Its nominal repeat-ride path still runs a two-puppet fall
    animation on the approach map; WC's arbitrary party/story state can leave either path waiting
    forever.  Once Terra's gate is met, enter the actual river script directly.  That script's own
    initial-position routine places PARTY0, the camera and the raft before fading in, and WC does
    not set the vanilla "started raft ride" story bit."""
    sc = S.load("sc_e_0063")
    ms = sc["Mnemonics"]
    assert ms[11]["mnemonic"] == "Branch" and ms[11]["operands"]["iValues"][:3] == [48, 1, 27] \
        and ms[18]["mnemonic"] == "HideMob" and ms[25]["operands"]["sValues"][0] == "sc_e_0063_3" \
        and ms[28]["mnemonic"] == "Call" and ms[28]["operands"]["iValues"][0] == 52 \
        and ms[29]["operands"]["sValues"][0] == "sc_e_0063_3", "Lete River raft entrance changed"
    S.hook(sc, 1, "wc_lete_river", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("lete_river", "@closed") + [
        fade_out(),
        S.op("ChangeScript", s=["sc_e_0063_3"]),
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ])
    return sc


def lete_river():
    """After Ultros on the raft (sc_e_0065_1, map 347): the seed's reward, then off the river to
    the world map as a second ride goes (sc_e_0143_1 [31-32]), no scenario select.  SNES WC's
    exit also brings the airship to the landing tile.  PR's ordinary ChangeMap does not, which
    strands a WC party from the Blackjack.  PR point 35 is (161, 37), not the SNES map's (93, 41)."""
    sc = S.load("sc_e_0065_1")
    ms = sc["Mnemonics"]
    assert ms[16]["mnemonic"] == "FadeOut" and ms[22]["operands"]["sValues"][0] == "sc_e_0065_2", "Lete River changed"
    out = S.copy_ops(S.load("sc_e_0143_1"), 31, 33)
    assert [o["mnemonic"] for o in out] == ["FadeOut", "ChangeMap"], "raft exit changed"
    # no Sabin in the water, drifting away (he falls in in the old story, in the party or not): the party on the raft
    assert ms[4]["mnemonic"] == "BranchByLeader" and ms[41]["operands"]["iValues"][:3] == [1, -1001, 47] and \
        ms[6]["mnemonic"] == "FadeIn", "Lete River's end changed"
    S.hook(sc, 4, "wc_no_sabin", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@aboard"]),
        S.op("Jump", i=[5]),                      # the fade in...
        S.label("aboard"), S.op("SetPuppet", i=[0, -1001, 47]), S.op("ExecPuppet"), S.op("Return"),
    ])
    wc_jump(sc, 7, 15, "wc_no_drift")             # ...and the reward
    S.hook(sc, 16, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("lete_river") + [
        S.op("SetVehicle", i=[BLACKJACK, WOB_MAP, LETE_WASHUP[0], LETE_WASHUP[1], 1, 3]),
        flag("TreasureFlag4", 135),               # released / boardable
        flag(WC_FLAGS, LETE_AIRSHIP_REPAIRED),    # nothing left to repair (wob_world_map)
    ] + out + [S.op("Exit")])
    return sc


def wob_world_map():
    """Music: the PR's WoB world map plays Narshe's theme until ScenarioFlag3 68, which only the
    scene of Terra and Locke reaching Figaro Castle sets (sc_e_0024), a scene WC's start skips;
    SNES WC's world map plays Terra's theme. START_FLAGS sets 68 for new games; this hook sets it
    on every WC world-map load too, for games started before (a streamer's report, 2026-12-17).

    Repair the old Lethe River exit once, after the WoB map has loaded.  Builds before
    2026-11-16 completed the check without moving the Blackjack; the first attempted fix used
    the SNES coordinate on PR's differently indexed world map.  A completed old save therefore
    gets the Blackjack at PR point 35's real tile.  The private repair flag prevents later world
    map visits from moving an airship the player has since flown elsewhere.  Until 2026-12-26 that
    flag was NARSHE_KNOWN, which every later world-map load had set: a save that has it is left alone.

    The map menu's Figaro Castle: castle_map_points."""
    sc = S.load("sc_map_10010")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "ResetFlag" and ms[1]["operands"]["iValues"][0] == 171 \
        and ms[3]["mnemonic"] == "Branch", "WoB world-map start changed"
    assert ms[18]["mnemonic"] == "Branch" and ms[18]["operands"]["iValues"][:3] == [68, 1, 29] \
        and ms[18]["operands"]["sValues"][0] == "ScenarioFlag3" and ms[19]["operands"]["iValues"][0] == 3, \
        "WoB world map's Narshe-theme gate changed"
    S.hook(sc, 1, "wc_lete_airship_repair", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        flag("ScenarioFlag3", 68),                # Terra's theme, not Narshe's (the music below)
    ] + castle_map_points(moved=("ScenarioFlag1", 142)) + [
        if_flag(WC_FLAGS, CHECK_FLAGS["lete_river"], 0, "@vanilla"),
        if_flag(WC_FLAGS, LETE_AIRSHIP_REPAIRED, 1, "@vanilla"),
        if_flag(*NARSHE_KNOWN, 1, "@vanilla"),
        S.op("SetVehicle", i=[BLACKJACK, WOB_MAP, LETE_WASHUP[0], LETE_WASHUP[1], 1, 3]),
        flag("TreasureFlag4", 135),
        flag(WC_FLAGS, LETE_AIRSHIP_REPAIRED),
        S.op("Jump", i=["@vanilla"]),
    ])
    return sc


def imperial_observation_post_map():
    """Imperial Observation Post (WC event/imperial_base.py; sc_map_20240, map 162).
    WC starts after the espers' attack, so the post's soldiers are gone. Its armory remains locked
    until Terra's character gate is met, matching WC's cleared treasure-room-door NPC bit.
    With character gating, its entrance event only blocks passage until Terra has been recruited;
    Terra need not be in the active party. PR's vanilla map instead begins with ten soldiers and
    later branches on Terra's current party presence, so replace that state selection entirely."""
    sc = S.load("sc_map_20240")
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "Branch" and ms[2]["operands"]["iValues"][:2] == [207, 1], \
        "Imperial Observation Post state gate changed"
    assert ms[3]["mnemonic"] == "SetEntities" and ms[3]["operands"]["sValues"][0] == "ev_e_0350", \
        "Imperial Observation Post soldiers changed"
    S.hook(sc, 2, "wc_imperial_base", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("sealed_gate", "@closed") + [
        flag("ScenarioFlag2", 4),                    # Terra recruited: open the armory
        S.op("Exit"),                                # Terra recruited: the post is clear
        S.label("closed"),
        reset("ScenarioFlag2", 4),                   # no Terra: keep the armory locked
        S.op("SetEntities", s=["ev_e_0440"]),       # Terra not recruited: turn back at the gate
        S.op("Exit"),
    ])
    return sc


def sealed_gate_start():
    """The Sealed Gate (WC event/sealed_gate.py, gate Terra; sc_e_0460, map 411): the scene only
    with the gate met, and Terra isn't moved to the reserve (she may not be in the party)."""
    sc = S.load("sc_e_0460")
    ms = sc["Mnemonics"]
    assert ms[5]["operands"]["sValues"][0].endswith("ティナ"), "Sealed Gate changed"
    assert ms[6]["mnemonic"] == "ChangeMap" and ms[6]["operands"]["sValues"][0] == "sc_e_0460_1", "Sealed Gate scene changed"
    gate_at(sc, 1, "sealed_gate")
    skip_at(sc, 5)
    # WC's gate scene is short (event/sealed_gate.py gate_scene_mod: lightning, the reward walks up,
    # back to the cave): no Kefka, no event battle. The PR's sc_e_0460_1 is Kefka's scene and its
    # battle (the party has to fight it out); a WC game goes straight to the gate opening
    # (sc_e_0460_3: the espers burst out, the seed's reward, back to the cave)
    iv = ms[6]["operands"]["iValues"]
    S.hook(sc, 6, "wc_gate_opens", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("ChangeMap", i=iv[:6], s=["sc_e_0460_3"]),
        S.op("Exit"),
    ])
    return sc


def sealed_gate():
    """The gate's end (sc_e_0460_3, map 606): the seed's reward instead of Terra rejoining."""
    sc = S.load("sc_e_0460_3")
    assert sc["Mnemonics"][32]["operands"]["sValues"][0].endswith("ティナ"), "Sealed Gate end changed"
    assert sc["Mnemonics"][29]["mnemonic"] == "FadeOut", "Sealed Gate fade moved"
    assert sc["Mnemonics"][3]["mnemonic"] == "Calc" and sc["Mnemonics"][4]["mnemonic"] == "StopBGM", "Sealed Gate start moved"
    # no espers bursting out (WC's gate_scene_mod is a few seconds): the reward on black, then the cave
    S.hook(sc, 1, "wc_no_scene", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla")] + S.copy_ops(sc, 3, 5) + [
        S.op("Jump", i=[31])])
    reward_at(sc, 32, "sealed_gate", dark=True)
    return sc


def sealed_gate_after():
    """Back in the cave (sc_e_0460_4): not ScenarioFlag1 225 (it starts the Imperial Base's
    espers-attack story, WC's bit 0x79 problem)."""
    sc = S.load("sc_e_0460_4")
    assert sc["Mnemonics"][1]["operands"]["iValues"][0] == 225, "Sealed Gate after changed"
    skip_at(sc, 1)
    return sc


def sealed_gate_map():
    """The gate's map (sc_map_30531_7): once the WC check is done, the after state (the gate
    tile blocked, the shortcut stairs open) as vanilla's 225 gives it."""
    sc = S.load("sc_map_30531_7")
    ms = sc["Mnemonics"]
    assert ms[2]["operands"]["iValues"][:3] == [225, 1, 5], "Sealed Gate map changed"
    S.hook(sc, 2, "wc_done", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["sealed_gate"], 1, 5),
        S.op("Jump", i=["@vanilla"]),
    ])
    return sc


def serpent_trench_start():
    """Crescent Mountain's helmet (WC event/serpent_trench.py, gate Gau; sc_e_0246, map 378).

    WC removes the vanilla party split, Gau/Sabin/Cyan dialogue, reactions and automatic map
    transition.  Finding the helmet only pauses briefly, marks it found, removes its live event
    entities and returns control in the cave.
    """
    sc = S.load("sc_e_0246")
    ms = sc["Mnemonics"]
    assert ms[8]["mnemonic"] == "Msg" and ms[35]["operands"]["iValues"][0] == 133 \
        and ms[37]["mnemonic"] == "ChangeMap", "Crescent Mountain helmet scene changed"
    S.hook(sc, 1, "wc_helmet", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["serpent_trench"], 1, "@closed"),
    ] + gate("serpent_trench", "@closed") + [
        S.op("Wait", r=[0.5]),
        flag("ScenarioFlag1", 133),              # FOUND_DIVING_HELMET
        S.op("Call", i=["@hide_serpent_helmet"]),
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ] + puppets("hide_serpent_helmet", (9, 10, 14, 15, 16), lambda k: [S.op("Hide", kind=2)]))
    return sc


def serpent_trench_cave():
    """The cave's map (sc_map_30491_1): WC drops its four other scenes (ev_e_0242-0245)."""
    sc = S.load("sc_map_30491_1")
    ms = sc["Mnemonics"]
    assert ms[20]["label"] == "ev_e_0246" and ms[8]["mnemonic"] == "Branch", "Crescent cave changed"
    wc_jump(sc, 8, 20)
    return sc


def serpent_trench_cliff():
    """Crescent Mountain's exterior (sc_map_30490, map 377): the PR normally creates its
    reusable "Jump in?" trigger (ev_e_0270) only after a vanilla scenario-progress flag. WC
    never sets that story flag; its equivalent condition is having found the diving helmet.
    Keep the player-controlled prompt and route directly into sc_e_0246_2, with no story scene.
    """
    sc = S.load("sc_map_30490")
    ms = sc["Mnemonics"]
    assert ms[2]["operands"]["iValues"][:3] == [138, 0, 6] and ms[5]["operands"]["sValues"][0] == "ev_e_0270", \
        "Crescent Mountain exterior changed"
    S.hook(sc, 2, "wc_serpent_jump", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag1", 133, 0, "@closed"),       # FOUND_DIVING_HELMET
        S.op("SetEntities", s=["ev_e_0270"]),
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ])
    return sc


def serpent_trench():
    """Arriving at Nikeah (sc_e_1502_3, map 96): the seed's reward before the autosave (once:
    the dive works again later), the Blackjack moved to Nikeah.  Like PR's native Blackjack
    placement from its interior deck, explicitly use world-object layer 1 and direction 3.
    PR maps layer operand 1 to BottomLayer/native depth 349, matching the world-map player."""
    sc = S.load("sc_e_1502_3")
    ms = sc["Mnemonics"]
    assert ms[8]["mnemonic"] == "AutoSave", "Nikeah arrival changed"
    S.hook(sc, 8, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["serpent_trench"], 1, "@vanilla"),
    ] + gate("serpent_trench", "@vanilla") + give("serpent_trench") + [
        # The Nikeah exit puts the party at 116,61. Airships are boarded from their
        # own tile on the world map, so place the Blackjack under the arriving party.
        S.op("SetVehicle", i=[4, 1, 116, 61, 1, 3]),
        flag("TreasureFlag4", 135),       # keep the Blackjack released / boardable
        S.op("Jump", i=["@vanilla"]),
    ])
    return sc


def nikeah_ferry():
    """Nikeah's docks (sc_map_20121_4): the plain ferry (ev_e_0271), not the one that ends
    Sabin's scenario."""
    sc = S.load("sc_map_20121_4")
    ms = sc["Mnemonics"]
    assert ms[5]["operands"]["iValues"][:3] == [138, 1, 8], "Nikeah docks changed"
    wc_jump(sc, 5, 8)
    return sc


def phantom_train_start():
    """The Phantom Forest's way to the train (WC event/phantom_train.py, gate Sabin; sc_e_0214_0,
    map 353): with the gate closed, out to the world map as after the train."""
    sc = S.load("sc_e_0214_0")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [123, 1, 5] and ms[7]["mnemonic"] == "ChangeMap", "Phantom Forest changed"
    S.hook(sc, 1, "wc_gate", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("phantom_train", "@closed") + [
        S.op("Jump", i=["@vanilla"]),
        S.label("closed"),
        S.op("Jump", i=[5]),
    ])
    return sc


def phantom_train():
    """After the Phantom Train (sc_e_0214_1, map 356): the seed's reward, the train done as the
    station scene leaves it (ScenarioFlag1 123, ScenarioFlag4 168 / not 167), then the forest's
    world-map exit (sc_e_0214_0 [6-7]): no station, no Cyan's family, no Baren Falls jump."""
    sc = S.load("sc_e_0214_1")
    ms = sc["Mnemonics"]
    assert ms[3]["operands"]["sValues"][0] == "E0214_01_356_a_01" and ms[9]["operands"]["sValues"][0] == "sc_e_0214_2", \
        "Phantom Train end changed"
    out = S.copy_ops(S.load("sc_e_0214_0"), 6, 8)
    assert [o["mnemonic"] for o in out] == ["RemoveTelepoCache", "ChangeMap"], "forest exit changed"
    S.hook(sc, 3, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("phantom_train", [("ScenarioFlag1", 123), ("ScenarioFlag4", 168)]) + [
        reset("ScenarioFlag4", 167),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
    ] + out + [S.op("Exit")])
    return sc


# WC's ghost merchant in the Phantom Forest (event/phantom_train.py ghost_shop_forest_mod): a new
# NPC running the train's ghost shop (CB/AD44), on GHOST_SHOP_PHANTOM_FOREST, which WC's start
# clears and its end of the train sets. The three rooms and tile offsets are from snes_pr_maps.json.
# The baseline supplies the old spring-room spot for seeds generated before placement was recorded.
GHOST_SHOP_ROOMS = {0x84: ("Map_30421_1", 0), 0x85: ("Map_30421_2", 1), 0x86: ("Map_30421_3", 5)}
GHOST_SHOP_FALLBACK = ("Map_30421_2", 14, 10)
GHOST_SHOP_ENTITY, GHOST_SHOP_AREA_ENTITY = 30, 31   # field entity ids no layer of the map uses
GHOST_SHOP_ASSET = 139
GHOST_SHOP_SCRIPT, GHOST_SHOP_SCRIPT_ID = "sc_e_1112", 1254   # the train's ghost shop (Map_30441_4's shopkeeper)
GHOST_SHOP_TRAIN = "map_30441/Assets/GameAssets/Serial/Res/Map/Map_30441/Map_30441_4"


def phantom_forest_map():
    """Hide the merchant until the Phantom Train check clears, and skip the WC spring scene."""
    out = []
    for room, _ in GHOST_SHOP_ROOMS.values():
        name = f"sc_{room.lower()}"
        sc = S.load(name)
        spring = room == GHOST_SHOP_FALLBACK[0]
        if spring:
            ms = sc["Mnemonics"]
            assert ms[1]["operands"]["iValues"][:3] == [106, 1, 3] and ms[2]["operands"]["sValues"][0] == "ev_e_0158" and ms[3]["label"] and ms[4]["mnemonic"] == "Exit", "the Phantom Forest's spring room changed"
        S.hook(sc, 1, "wc_forest", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@hide_ghost"),
            if_flag(WC_FLAGS, CHECK_FLAGS["phantom_train"], 1, "@continue"),
            S.label("hide_ghost"),
            S.op("SysCall", s=[f"WC:is_asset {GHOST_SHOP_ENTITY} {GHOST_SHOP_ASSET}"]),
            if_flag(WC_FLAGS, SCRATCH, 0, "@continue"),
            S.op("Call", i=["@wc_hide_ghost"]),
            S.label("continue"),
        ] + ([if_flag(WC_FLAGS, WC_GAME, 1, 3)] if spring else []) + [
            S.op("Jump", i=["@vanilla"]),
        ] + puppets("wc_hide_ghost", (GHOST_SHOP_ENTITY,), lambda k: [S.op("Hide", kind=2)]))
        out.append((sc, S.path(name)))
    return out


def ghost_shop_rel(room, name):
    """A file of the forest merchant's room, relative to a Magicite folder ("/"-separated)."""
    return f"map_30421/Assets/GameAssets/Serial/Res/Map/Map_30421/{room}/{name}"


def ghost_shop_entity_files():
    return [ghost_shop_rel(room, "entity_default.json") for room, _ in GHOST_SHOP_ROOMS.values()]


def place_ghost_shop(out_root, placement):
    """Put a copy of the train's shopkeeper and its MoveArea in the selected forest room."""
    room, x, y = placement
    train = json.load(open(os.path.join(P.VANILLA, *GHOST_SHOP_TRAIN.split("/"), "entity_default.json"), encoding="utf-8"))
    ghost = [o for g in train["layers"] for o in g.get("objects") or []
             if any(p["name"] == "script_id" and p["value"] == GHOST_SHOP_SCRIPT_ID for p in o.get("properties", []))]
    area = [o for g in train["layers"] for o in g.get("objects") or [] if o.get("name") == "MoveArea"]
    assert len(ghost) == 1 and len(area) == 1, "the train's ghost shopkeeper changed"
    ghost, area = copy.deepcopy(ghost[0]), copy.deepcopy(area[0])
    gp, ap = ({p["name"]: p for p in o["properties"]} for o in (ghost, area))
    assert gp["move_type"]["value"] == 2 and gp["link_object_id"]["value"] == ap["object_id"]["value"], "the ghost's walk changed"
    here = os.path.join(P.VANILLA, ghost_shop_rel(room, ""))
    used, ids, areas = set(), set(), set()
    for f in os.listdir(here):
        if f.endswith(".json") and (f.startswith("ev_") or f == "entity_default.json"):
            for g in json.load(open(os.path.join(here, f), encoding="utf-8")).get("layers", []):
                for o in g.get("objects") or []:
                    ids.add(o.get("id"))
                    props = {p["name"]: p["value"] for p in o.get("properties", [])}
                    used.add(props.get("entity_id"))
                    if props.get("object_type") == 13:
                        areas.add(props.get("object_id"))
    assert not used & {GHOST_SHOP_ENTITY, GHOST_SHOP_AREA_ENTITY} and not areas and not ids & {1000, 1001},         "the forest room's entity ids changed"
    ghost.update(id=1000, name=f"{GHOST_SHOP_SCRIPT}: WC's ghost merchant", x=16 * x, y=16 * (y + 1))   # bottom-anchored
    gp["entity_id"]["value"] = GHOST_SHOP_ENTITY
    gp["link_object_id"]["value"] = 1
    ax, ay, aw, ah = (12, 9, 8, 3) if placement == GHOST_SHOP_FALLBACK else (x - 1, y - 1, 3, 3)
    area.update(id=1001, x=16 * ax, y=16 * ay, width=16 * aw, height=16 * ah)                       # top-left
    ap["entity_id"]["value"] = GHOST_SHOP_AREA_ENTITY
    ap["object_id"]["value"] = 1
    rel = ghost_shop_rel(room, "entity_default.json")
    dest = os.path.join(out_root, rel)
    src = dest if os.path.exists(dest) else os.path.join(P.VANILLA, rel)
    doc = S.load_path(src)
    ground = [g for g in doc["layers"] if g.get("name") == "GroundObject"]
    assert len(ground) == 1, "the forest room's entity_default changed"
    ground[0]["objects"] += [ghost, area]
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    with open(dest, "w", encoding="utf-8") as f:
        json.dump(doc, f, ensure_ascii=False, separators=(",", ":"))
    return rel


def ghost_shop_seed(npc_dump, out_root):
    """Write the live seed overlays and return the captured SNES and mapped PR cells."""
    import shutil
    (npc,) = [r for r in S.load_path(npc_dump)["added"]
              if r["module"] == "phantom_train" and r["event_address"] == 0x1AD44]
    room, dx = GHOST_SHOP_ROOMS[npc["map"]]
    x, y = npc["x"] + dx, npc["y"]
    place_ghost_shop(out_root, (room, x, y))
    if room != GHOST_SHOP_FALLBACK[0]:
        # An overlay of the stock spring room removes the baseline's legacy placement.
        rel = ghost_shop_rel(GHOST_SHOP_FALLBACK[0], "entity_default.json")
        dest = os.path.join(out_root, rel)
        if not os.path.exists(dest):
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            shutil.copyfile(os.path.join(P.VANILLA, rel), dest)
    return {"snes_map": npc["map"], "snes_cell": [npc["x"], npc["y"]], "pr_room": room, "pr_cell": [x, y]}


def ghost_shop_files(out_root):
    """Register the shared shop script in each forest room and install the baseline fallback."""
    import shutil
    out = [place_ghost_shop(out_root, GHOST_SHOP_FALLBACK)]
    for room, _ in GHOST_SHOP_ROOMS.values():
        rel = ghost_shop_rel(room, GHOST_SHOP_SCRIPT + ".json")
        dest = os.path.join(out_root, rel)
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        shutil.copyfile(S.path(GHOST_SHOP_SCRIPT), dest)
        S.list_in_map(out_root, "map_30421", "Map_30421", room, [GHOST_SHOP_SCRIPT])
        out.append(rel)
    out.append("map_30421/Assets/GameAssets/Serial/Res/Map/Map_30421/package.json")
    return out


def south_figaro_cave_map():
    """South Figaro's cave (WC event/south_figaro_cave_wob.py, gate Locke; sc_map_30031_1, map
    329): the Tunnel Armor waits there while the gate is met and the check isn't done (vanilla:
    only between Celes' rescue and the end of Locke's scenario)."""
    sc = S.load("sc_map_30031_1")
    ms = sc["Mnemonics"]
    assert ms[19]["operands"]["sValues"][0] == "ev_e_0086" and ms[20]["label"], "South Figaro cave changed"
    assert ms[1]["mnemonic"] == "Call" and not ms[1]["label"], "South Figaro cave's start changed"
    # WC's entrance_exit_mod: leaving this room (SNES map 0x46) for the ledge moves the airship
    # to the castle side; the ledge (sc_map_30030) does it when this flag says we came from here
    S.hook(sc, 1, "wc_cave_inside", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        flag(WC_FLAGS, FIGARO_CAVE_INSIDE),
    ])
    S.hook(sc, 9, "wc_armor", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["south_figaro_cave_wob"], 1, "@vanilla"),
    ] + gate("south_figaro_cave_wob", "@vanilla") + [
        S.op("SetEntities", s=["ev_e_0086"]),
        S.op("Jump", i=[20]),
    ])
    return sc


def south_figaro_cave_start():
    sc = S.load("sc_e_0086")
    gate_at(sc, 1, "south_figaro_cave_wob")
    return sc


def south_figaro_cave():
    """After the Tunnel Armor (sc_e_0086_1): the seed's reward instead of ScenarioFlag1 64 (the
    end of Locke's scenario: it would empty occupied South Figaro, the south_figaro check) and
    the scenario select; the party stays in the cave."""
    sc = S.load("sc_e_0086_1")
    ms = sc["Mnemonics"]
    assert ms[4]["operands"]["iValues"][0] == 64 and ms[10]["mnemonic"] == "Exit", "Tunnel Armor changed"
    reward_at(sc, 4, "south_figaro_cave_wob", then=10)
    return sc


def south_figaro_cave_ledge():
    """The ledge outside South Figaro cave's castle end (sc_map_30030, map 328 = SNES map 0x47).
    SNES WC (south_figaro_cave_wob.py entrance_exit_mod) moves the airship to the castle side
    whenever the party leaves the cave this way, check done or not: the cave is the only walk
    between the two sides of the mountains. The PR's exit is a plain GotoMap, so the ledge does
    it on arrival when the cave's castle-side room set FIGARO_CAVE_INSIDE (coming from the world
    map leaves the airship where it is). The Blackjack goes on the tile the ledge's exit leaves
    the party on (WoB point 3)."""
    sc = S.load("sc_map_30030")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Branch" and not ms[1]["label"] and ms[27]["operands"]["sValues"][0] == "ev_e_0066", \
        "South Figaro cave's ledge changed"
    S.hook(sc, 1, "wc_cave_airship", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, FIGARO_CAVE_INSIDE, 0, "@vanilla"),
        reset(WC_FLAGS, FIGARO_CAVE_INSIDE),
        S.op("SetVehicle", i=[BLACKJACK, WOB_MAP, *FIGARO_CAVE_CASTLE_SIDE, 1, 3]),
        flag("TreasureFlag4", 135),               # released / boardable
    ])
    return sc


def south_figaro_cave_town_exit():
    """South Figaro cave's town-side exit (sc_e_0036_0, map 333 = SNES map 0x45's world exit):
    SNES WC moves the airship to the town side on the way out, check done or not. The Blackjack
    goes on WoB point 4, where this exit leaves the party."""
    sc = S.load("sc_e_0036_0")
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "ChangeMap" and ms[2]["operands"]["iValues"][:2] == [WOB_MAP, 4], \
        "South Figaro cave's town exit changed"
    S.hook(sc, 1, "wc_cave_airship", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        reset(WC_FLAGS, FIGARO_CAVE_INSIDE),
        S.op("SetVehicle", i=[BLACKJACK, WOB_MAP, *FIGARO_CAVE_TOWN_SIDE, 1, 3]),
        flag("TreasureFlag4", 135),
    ])
    return sc


def doma_siege_start():
    """Doma in the WoB (WC event/doma_wob.py, gate Cyan; sc_map_20100, map 75): arriving with
    the gate met and the check not done starts the siege (sc_e_0099_3, where WC starts it),
    entered as vanilla enters it (sc_e_0099_2): out of the screen, then map 75 point 2 with the
    scene as its arrival script. The scene runs this map script itself (ChangeScript [1]) before
    it fades in, so it can't be started from inside it: the ChangeScript tried on 2026-11-10 (to
    hide the entrance's brief flash) left the scene running for good, the screen frozen on its
    last frame (the user's Deck, 2026-11-11). The cut to black is instant, so the entrance
    doesn't show."""
    sc = S.load("sc_map_20100")
    ms = sc["Mnemonics"]
    assert ms[9]["operands"]["iValues"][:3] == [72, 0, 74] and ms[11]["operands"]["sValues"][0] == "ev_e_0100", "Doma changed"
    S.hook(sc, 9, "wc_siege", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["doma_wob"], 1, "@vanilla"),
        if_flag("ScenarioFlag1", 72, 1, "@vanilla"),           # the siege is on
        if_flag("ScenarioFlag2", 41, 1, "@vanilla"),           # the WoR
    ] + gate("doma_wob", "@vanilla") + [
        flag("ScenarioFlag1", 72),                             # (sc_e_0099_3 sets it too; no reload loop)
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.0]),
        S.op("ChangeMap", i=[75, 2, 0, 0, 1, 0], s=["sc_e_0099_3"]),
        S.op("Exit"),
    ])
    return sc


def doma_siege():
    """After the siege's Captain (sc_e_0110_1, map 75): the seed's reward, Doma back to normal
    (ScenarioFlag1 72 off), its front gate: no Cyan-only healing, forced party, camp return
    (sc_e_0110_2 sets 81: Doma poisoned)."""
    sc = S.load("sc_e_0110_1")
    ms = sc["Mnemonics"]
    assert ms[35]["mnemonic"] == "StopBGM" and ms[47]["operands"]["sValues"][0] == "sc_e_0110_2", "Doma siege end changed"
    assert ms[28]["mnemonic"] == "FadeIn" and ms[29]["mnemonic"] == "Call", "Doma siege's victory changed"
    # no victory scene with Cyan and the soldiers (WC: its lines cut): the field fades in, the reward
    S.hook(sc, 29, "wc_no_scene", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), S.op("Jump", i=[34])])
    S.hook(sc, 35, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("doma_wob") + [
        reset("ScenarioFlag1", 72),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        S.op("ChangeMap", i=[75, 1]),
        S.op("Exit"),
    ])
    return sc


def phoenix_cave_map():
    """Phoenix Cave's end room (WC event/phoenix_cave.py, gate Locke; sc_map_30781_2, map 499):
    Locke's scene only with the gate met."""
    sc = S.load("sc_map_30781_2")
    ms = sc["Mnemonics"]
    assert ms[39]["operands"]["sValues"][0] == "ev_e_0828" and ms[40]["mnemonic"] == "Jump", "Phoenix Cave changed"
    S.hook(sc, 39, "wc_gate", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("phoenix_cave", "@closed") + [
        S.op("Jump", i=["@vanilla"]),
        S.label("closed"),
        S.op("Jump", i=[39]),
    ])
    return sc


def phoenix_cave_entry():
    """Enter Phoenix Cave without PR's two-pass Falcon/drop cinematic.

    SNES WC keeps the two-party selection and the parties' actual drops into the cave, but removes
    the story landing.  PR begins with a fade-out and same-Falcon-map reload controlled by an
    AreaLocalVariable before it finally changes to the cave.  Avoid that fragile deck lifecycle:
    form the parties on the visible Falcon deck and transition directly to the normal crane map.
    On the cave map, however, retain PR's position/drop calls because they establish both parties'
    playable tiles as well as animating them.
    """
    deck_path = S.path("sc_e_0792_1")
    deck = S.load_path(deck_path)
    ms = deck["Mnemonics"]
    assert ms[1]["mnemonic"] == "Branch" and ms[14]["mnemonic"] == "OrganizePartySlot" \
        and ms[17]["operands"]["sValues"][0] == "パーティ編成：２パーティ" \
        and ms[21]["mnemonic"] == "ChangeMap" and ms[35]["operands"]["sValues"][0] == "sc_e_0792_2", \
        "Phoenix Cave landing changed"
    S.hook(deck, 1, "wc_phoenix_enter", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("PlayEnvSe", i=[956, 1, 1]),
        S.op("ChangeView", i=[0]),
        fade_in(),
    # Do not copy vanilla's OrganizePartySlot at 14: it forces Celes (character 7) into
    # slot 1.  WC may not have recruited her yet; the native two-party organizer then
    # closes without resuming the event, leaving field control locked on the Falcon deck.
    # The current WC party is already in slot 1, so retain it as the organizer's starting
    # party and copy only the heal, status clear, and two-party menu.
    ] + S.copy_ops(deck, 15, 18) + [
        fade_out(),
        # Keep party slot 1 active.  PR's cinematic switches to slot 2 solely to animate the
        # second leader falling; an empty/temporary slot there is one route to a black field.
        S.op("ChangeMap", i=[497, 1, 0, 0, 0, 0], s=["sc_e_0792_2"]),
        S.op("Exit"),
    ])

    arrive_path = S.path("sc_e_0792_2")
    arrive = S.load_path(arrive_path)
    am = arrive["Mnemonics"]
    assert am[1]["mnemonic"] == "ChangeScript" and am[1]["operands"]["sValues"][0] == "sc_map_30780" \
        and am[5]["mnemonic"] == "FadeIn" and am[12]["operands"]["sValues"][0] == "パーティ配置：フェニックスの洞窟" \
        and am[18]["mnemonic"] == "ShowMapTitle", "Phoenix Cave arrival changed"
    # The map initializer at 1 must still create the crane/exit entities.  Keep the vanilla
    # position and drop calls (3..9), skip only its story line at 10, then keep the party placement
    # and cleanup (11..19).  Skipping the calls strands slot 1 on the upper drop tile even though
    # slot 2 is placed correctly (the user's Deck screenshot, 2026-11-16).
    S.hook(arrive, 2, "wc_phoenix_arrive", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("StopBGM", i=[0]),
    ] + S.copy_ops(arrive, 3, 10) + S.copy_ops(arrive, 11, 20))
    return [(deck, deck_path), (arrive, arrive_path)]


def phoenix_cave():
    """Locke's chest (sc_e_0828): the seed's reward instead of the Kohlingen flashback (Locke,
    the Phoenix magicite and the end room's items there); done as vanilla marks it (ScenarioFlag2
    152, ScenarioFlag4 136), then the Falcon's deck with the two parties merged (sc_e_0831 without
    its Setzer lead)."""
    sc = S.load("sc_e_0828")
    ms = sc["Mnemonics"]
    assert ms[30]["mnemonic"] == "StopBGM" and ms[32]["operands"]["sValues"][0] == "sc_e_0828_1", "Phoenix Cave scene changed"
    assert ms[2]["mnemonic"] == "Call" and ms[9]["mnemonic"] == "Msg", "Locke's reunion changed"
    gate_at(sc, 1, "phoenix_cave")
    # WC (event/phoenix_cave.py) has no reunion: past the gate, straight to the reward
    S.hook(sc, 2, "wc_no_scene", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), S.op("Jump", i=[29])])
    S.hook(sc, 30, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("phoenix_cave", [("ScenarioFlag2", 152), ("ScenarioFlag4", 136)]) + [
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        reset("ScenarioFlag3", 45),
        S.op("ChangePartySlot", i=[1, 1]),
        S.op("ChangeMap", i=[268, 2]),
        S.op("Exit"),
    ])
    return sc


def narshe_battle_map():
    """Narshe's snowfield in the WoB (WC event/narshe_battle.py, no gate; sc_map_20030, map 19):
    Banon waits there in a WC game until the battle is fought (vanilla: only between the
    scenarios' end, ScenarioFlag1 136, and the battle, 137).
    In the WoR the same map holds the snowfield's save point and the Ice Dragon (WC's Narshe Dragon
    check), which vanilla reaches only past the WoB's Narshe flags (ScenarioFlag1 136-138) that a
    WC game never sets: no dragon and no save point there (the user's Deck, 2026-11-12: "i didn't
    see the ice dragon in narshe"). A WC game in the WoR goes straight to that block (229: after
    the Falcon, ScenarioFlag2 97, the save point; the dragon until its flag, ScenarioFlag2 138)."""
    sc = S.load("sc_map_20030")
    ms = sc["Mnemonics"]
    assert ms[24]["operands"]["iValues"][:3] == [136, 0, 235] and ms[26]["operands"]["sValues"][0] == "ev_e_0250", \
        "Narshe snowfield changed"
    assert ms[229]["mnemonic"] == "Nop" and ms[229]["label"] and ms[230]["operands"]["iValues"][:3] == [97, 0, 235] \
        and ms[231]["operands"]["sValues"][0] == "ev_e_0703" and ms[233]["operands"]["iValues"][:3] == [138, 1, 235] \
        and ms[234]["operands"]["sValues"][0] == "ev_e_0779", "Narshe snowfield's WoR block changed"
    S.hook(sc, 24, "wc_banon", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 41, 1, "@wor"),
        if_flag(WC_FLAGS, CHECK_FLAGS["narshe_battle"], 1, "@vanilla"),
        S.op("Jump", i=[24]),                                  # on at 25: Banon's set unless 137
        S.label("wor"),
        S.op("Jump", i=[229]),                                 # on at 230: save point, Ice Dragon
    ])
    # ev_e_0250 also holds the scenario lineup: six invisible swap spots with collision across
    # the plaza's south side (entities 50-55, (18-23, 12)) and the characters the script then
    # stands on them (57-63, by MapLocalVariable). WC has no lineup (narshe_battle.py clears
    # CHAR_LINEUP_BATTLE_NARSHE_WOB): the row blocked both ways in, from the south (23, 13) and
    # the east (24-29, 12) (the user's Deck, 2026-11-14: "all the characters are lined up and i
    # can't actually move past them"). A WC game: Banon and the save point only.
    # Banon (entity 23) stands at (20, 7) (SetPos cells: the object's y / 16 - 1), the one tile
    # in front of the one-tile path north to the cliffs ((20, 1-6); (19, 6) and (21, 6) are
    # walls), so before Kefka at Narshe nobody reached the Lone Wolf check (a player's MC seed,
    # 2026-12-02: "you cant get by the guy for k@n to do it first"). WC moves him to x 21
    # (narshe_battle.py banon_npc_mod: "do not block path with banon before battle"): (21, 7)
    # here, beside the path's mouth.
    assert ms[27]["label"] and ms[28]["mnemonic"] == "Branch" and ms[235]["label"] and ms[236]["mnemonic"] == "Exit", \
        "Narshe lineup placement changed"
    S.hook(sc, 28, "wc_no_lineup", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_hide_lineup"]),
        S.op("Jump", i=[235]),                                 # on at 236: done
    ] + puppets("wc_hide_lineup", NARSHE_LINEUP + (NARSHE_BANON,),
                lambda k: [S.op("SetPos", i=list(NARSHE_BANON_CELL), kind=2)] if k == len(NARSHE_LINEUP)
                else [S.op("Hide", kind=2)]))
    return sc


# the snowfield's lineup (ev_e_0250): the swap spots, then the characters standing on them
NARSHE_LINEUP = (50, 51, 52, 53, 54, 55, 57, 58, 59, 60, 61, 62, 63)
NARSHE_BANON, NARSHE_BANON_CELL = 23, (21, 7)   # Banon before the battle, off the way north


def narshe_lineup(name):
    """The scenario lineup beside Banon (Terra, Locke, ... sc_e_0250-0255) swaps the party's
    leader to that character: nothing in a WC game."""
    sc = S.load(name)
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "Branch", f"{name} changed"
    S.hook(sc, 2, "wc_none", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Exit"),
    ])
    return sc


def narshe_lineups():
    return [(narshe_lineup(n), S.path(n)) for n in ("sc_e_0250", "sc_e_0251", "sc_e_0252", "sc_e_0253",
                                                     "sc_e_0254", "sc_e_0255")]


def narshe_battle_start():
    """Kefka at Narshe's start (WC event/narshe_battle.py start_battle_mod, characters_required 2):
    Banon's "Are you ready?" (sc_e_0256) asks only once two characters are recruited, else WC's
    "Hurry! Find another ally!"; the formation (sc_e_0256_1) makes TWO parties, as WC's
    REFRESH_CHARACTERS_AND_SELECT_TWO_PARTIES does, not the PR's three (a player's MC seed,
    2026-12-02: "k@n is THREE parties? which meant only solo characters if you only have the
    starting 3"), with no battle tutorial. Returns [(script, vanilla file)]."""
    out = []
    sc = S.load("sc_e_0256")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["sValues"][0] == "E0256_00_019_a_01" and ms[6]["mnemonic"] == "ChangeMap", "Banon's ready changed"
    S.hook(sc, 1, "wc_allies", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:recruits 2"]),
        if_flag(WC_FLAGS, SCRATCH, 1, "@vanilla"),
        S.op("Msg", s=["WC_NARSHE_ALLY"]),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0256")))
    sc = S.load("sc_e_0256_1")
    ms = sc["Mnemonics"]
    assert ms[5]["operands"]["sValues"][0] == "E0256_01_999_a_01" and ms[12]["label"] == "合流" \
        and ms[11]["operands"]["sValues"][0] == "E0256_01_999_a_03" and ms[22]["mnemonic"] == "SysCall" \
        and ms[22]["operands"]["sValues"][0] == THREE_PARTIES, "Narshe battle formation changed"
    # No "Protect the esper from Kefka! Would you like an explanation?" and no explanation: SNES WC
    # NOPs the battle's tutorial (narshe_battle.py: "narshe wob battle tutorial"; the user,
    # 2026-12-17: "remove the mog explanations from narshe battle"). On at 12 (合流).
    wc_jump(sc, 5, 11, "wc_no_tutorial")
    S.hook(sc, 22, "wc_two_parties", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=[TWO_PARTIES]),
        S.op("Jump", i=[22]),
    ])
    out.append((sc, S.path("sc_e_0256_1")))
    return out


TWO_PARTIES, THREE_PARTIES = "パーティ編成：２パーティ", "パーティ編成：３パーティ"


def narshe_battle():
    """After Kefka at Narshe (sc_e_0259_1, map 19): the seed's reward instead of "Where's the
    esper?"; no forced Locke/Cyan/Edgar parties, no Terra leaving; then one party as the story
    picks it (sc_e_0259_5 [57-63]) and Arvis' house, without Terra's esper scene."""
    sc = S.load("sc_e_0259_1")
    ms = sc["Mnemonics"]
    assert ms[12]["operands"]["sValues"][0] == "E0256_04_019_a_02" and ms[22]["operands"]["sValues"][0].endswith("ティナ") \
        and ms[29]["operands"]["sValues"][0] == "sc_e_0259_2", "Narshe battle end changed"
    reward_at(sc, 12, "narshe_battle", then=14)
    wc_jump(sc, 19, 22)
    one_party = S.copy_ops(S.load("sc_e_0259_5"), 57, 65)
    assert [o["mnemonic"] for o in one_party][3] == "SysCall" and one_party[-1]["mnemonic"] == "ChangeMap", "one-party block changed"
    S.hook(sc, 29, "wc_end", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:one_party"]),   # parties 2-3 no longer stand on the snowfield
    ] + one_party + [S.op("Exit")])
    return sc


def opera_start(name):
    """The opera's disruption (WC event/opera_house_wob.py start_event_mod, gate Celes): with the gate
    met the impresario says nothing and the opera doesn't play (init sets SAW_OPERA_DUEL_SCENE): the
    look at Ultros in the rafters and back, which is PR's retry (sc_e_0343_1, _2), without its lines."""
    sc = S.load(name)
    ms = sc["Mnemonics"]
    if name == "sc_e_0330":
        assert ms[1]["mnemonic"] == "Msg" and ms[3]["mnemonic"] == "StopBGM" \
            and ms[8]["operands"]["sValues"][0] == "sc_e_0330_1", "the disruption's start changed"
        wc_jump(sc, 1, 1, "wc_no_line")
        S.hook(sc, 3, "wc_song", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
                                  S.op("PlayBGM", i=[40, 1]), S.op("Jump", i=[3])])
        S.hook(sc, 8, "wc_rafters", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
                                     S.op("ChangeMap", i=[117, 1], s=["sc_e_0343_1"]), S.op("Exit")])
    else:
        assert ms[2]["mnemonic"] == "Msg", "the retry's start changed"
        wc_jump(sc, 2, 2, "wc_no_line")
    gate_at(sc, 1, "opera_house_wob")
    return sc


def opera_rafters():
    """The look at Ultros and his weight (sc_e_0343_1): no "4 tons" line, no free joins."""
    sc = opera_no_join("sc_e_0343_1", 29)
    assert sc["Mnemonics"][19]["operands"]["sValues"][0] == "E0330_00_114_a_14", "the rafters changed"
    skip_at(sc, 19)
    return sc


def opera_search():
    """Back at the seats (sc_e_0343_2; WC "after showing impresario ultros's note"): the leader alone,
    no Locke and two more walking into the party, no lines."""
    sc = S.load("sc_e_0343_2")
    ms = sc["Mnemonics"]
    assert ms[20]["label"] == "position" and ms[24]["operands"]["iValues"][:2] == [3, -1001] \
        and ms[43]["label"] == "move_player" and ms[47]["operands"]["iValues"][1] == 0 \
        and ms[17]["mnemonic"] == "PlayBGM" and ms[98]["mnemonic"] == "LookAt", "the search's start changed"
    no_timer(sc, 18)
    S.hook(sc, 21, "wc_leader", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SetPuppet", i=[0, -1001, "@up"]), S.op("SetPuppet", i=[1, 0, 40]), S.op("ExecPuppet"), S.op("Return"),
        S.label("up"), S.op("Show"), S.op("SetPos", i=[17, 45], s=["WalkB"]), S.op("Exit"),
    ])
    wc_jump(sc, 44, 46, "wc_camera")
    S.hook(sc, 12, "wc_down", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@turn"]), S.op("Jump", i=[17]),
        S.label("turn"), S.op("SetPuppet", i=[0, -1001, "@down"]), S.op("ExecPuppet"), S.op("Return"),
        S.label("down"), S.op("SetPos", i=[17, 45], s=["Default"]), S.op("LookAt", i=[2]),
        S.op("Wait", r=[0.5]), S.op("Exit"),
    ])
    return sc


def opera_no_join(name, *at):
    """No free Locke/Celes joins on the way (the rafters, the failure paths)."""
    sc = S.load(name)
    ms = sc["Mnemonics"]
    for i in at:
        assert ms[i]["operands"]["sValues"][0].startswith("メンバー加入"), f"{name}[{i}] changed"
        skip_at(sc, i)
    return sc


def leader_as(name, *people, cut=()):
    """The scene with the party's leader in the place of the story's `people` (the SNES scene moves party
    member 1, the remaster Locke himself, there or not), without the instructions `cut`."""
    sc = S.load(name)
    for n in cut:
        assert sc["Mnemonics"][n]["mnemonic"] == "Msg", f"{name}[{n}] is no line"
    S.recast_story(sc, if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), {-p: -1001 for p in people}, cut, "wc_leader")
    return sc


def opera_line(name, n, key):
    """A line of the opera house that WC drops (dialog_mod)."""
    sc = S.load(name)
    assert sc["Mnemonics"][n]["operands"]["sValues"][0] == key, f"{name}[{n}] changed"
    skip_at(sc, n)
    return sc


def opera_house():
    """After Ultros on the stage (sc_e_0344_2, map 118), as WC's after_battle_mod leaves it: the leader (where the
    remaster has Locke) laughs, the lights go down, the seed's person swings in (the stage's Setzer, who looks like the
    reward: wc_npcs.py), takes Celes and leaves the impresario running about; no lines, the reward character's theme, and
    the leader off the stage from the person's entrance on. Then the reward while the stage still shows, the opera's after
    state (ScenarioFlag1 177) and the flying Blackjack: no curtain, no Setzer's cabin, no Celes joining (sc_e_0344_3-5).
    SNES WC sets AIRSHIP_FLYING before it loads the airship interior. PR has no equivalent story flag: loading the deck
    directly leaves its bird-view/parent-map state stale, so taking the wheel can render the party separately over the
    ocean. Enter through the world map's native Blackjack outboard script instead; its OnTheVehicle and bird-view setup are
    PR's equivalent of AIRSHIP_FLYING."""
    sc = leader_as("sc_e_0344_2", 2, cut=(13, 21, 30, 31, 35, 39))
    ms = sc["Mnemonics"]
    at = next(n for n, m in enumerate(ms) if m["label"] == "wc_leader") + 1      # the copy the WC game plays
    assert ms[40]["mnemonic"] == "Wait" and ms[43]["operands"]["sValues"][0] == "sc_e_0344_3", "opera end changed"
    assert ms[5]["mnemonic"] == "Call" and ms[7]["mnemonic"] == "FadeIn" and ms[16]["operands"]["iValues"][0] == 42, \
        "opera's victory scene changed"
    who = lambda n: ms[n]["operands"]["iValues"][1]
    assert [who(n) for n in (186, 190, 236, 309, 310)] == [-2, -1003, -2, -2, 5] and ms[233]["mnemonic"] == "Hide", \
        "the swing's people changed"
    ms[at + 186]["operands"]["iValues"][2] = at + 232           # the leader goes with the others...
    for n in (236, 309, 310):                                   # ...and isn't seen again
        ms[at + n] = S.op("Nop")
    # poses every possible person has (a merchant or an imp has fewer than Setzer)
    for n, pose, other in ((248, "Ding", "Dying"), (259, "回す", "HandUp"), (260, "回す", "HandUp"), (296, "挑発", "Win")):
        assert ms[at + n]["operands"]["sValues"][0] == pose, f"the swing's pose at {n} changed"
        ms[at + n]["operands"]["sValues"][0] = other
    # The PR post-battle script first asks the just-finished battle for its result.  WC does not
    # use the defeat branch (it would rejoin Locke/Celes and replay the opera), and keeping that
    # query alive after WC's shortened handoff can throw ErrorFactorBase when the field resumes.
    # Enter WC's victory path directly, as the SNES event does after Ultros is won.
    wc_jump(sc, at + 2, at + 4)
    # WC ("Play Song Setzer" as Setzer comes in): Setzer's theme, or the reward character's
    S.hook(sc, at + 16, "wc_theme", reward_theme("opera_house_wob", 42, 0) + [S.op("Jump", i=[at + 16])])
    reward_at(sc, at + 40, "opera_house_wob", then="keep")
    S.hook(sc, at + 43, "wc_deck", [
        flag("ScenarioFlag1", 177),
        S.op("ChangeMap", i=[WOB_MAP, 1, 0, 0, 1, 0], s=["sc_e_BJoutboard_1"]),
        S.op("Exit"),
    ])
    return sc


def opera_scripts():
    return [(opera_start("sc_e_0330"), S.path("sc_e_0330")), (opera_start("sc_e_0343"), S.path("sc_e_0343")),
            (opera_no_join("sc_e_0330_3", 29), S.path("sc_e_0330_3")),
            (opera_line("sc_e_0344", 4, "E0344_00_117_a_01"), S.path("sc_e_0344")),
            # the fall on the stage: the leader, where the remaster has Locke, and no lines
            (leader_as("sc_e_0344_1", 2, cut=(31, 37, 40, 44, 48, 53)), S.path("sc_e_0344_1")),
            (opera_line("sc_e_0331", 8, "E0331_00_115_a_01"), S.path("sc_e_0331")),
            (opera_rafters(), S.path("sc_e_0343_1")), (opera_search(), S.path("sc_e_0343_2")),
            (opera_no_join("sc_e_0341_1", 21, 22), S.path("sc_e_0341_1")),
            (opera_house(), S.path("sc_e_0344_2"))]


CAMP_AT_CYAN = 5          # map-local (0-7; 8 throws): the party went to Cyan's duels this visit
CYAN_DUELS = (8, 25)      # where WC's "Cyan rushes in" puts it (b1348: LoadMap 0x77 at (8, 25))
CAMP_WALK = "ev_e_0114"   # the layer with the trigger at (36, 23), WC's (b1032), vanilla's Leo's talk
CAMP_WALK_NPCS = (26, 27, 28)   # its Leo and two soldiers (WC clears them: imperial_camp.py npc bits)
CAMP_CHEST = "ev_e_0111_1"  # the Star Pendant tent's chest (vanilla: after a scene WC skips)


def puppets(name, entities, body):
    """A routine moving entities as vanilla does (SetPuppet per entity, ExecPuppet): each runs
    body(k) (ops) then Exit. Call "@name"."""
    out = [S.label(name, kind=2)]
    out += [S.op("SetPuppet", i=[k, e, f"@{name}_{k}"], kind=2) for k, e in enumerate(entities)]
    out += [S.op("ExecPuppet", kind=2), S.op("Return", kind=2)]
    for k in range(len(entities)):
        out += [S.label(f"{name}_{k}", kind=2)] + body(k) + [S.op("Exit", kind=2)]
    return out


def imperial_camp_map():
    """The Imperial Camp (WC event/imperial_camp.py, gate Sabin; sc_map_30410, map 350). WC skips
    Leo, both Kefka fights, the poisoning and Doma's fall: in a WC game, with the gate met, the
    camp is in its after-Doma state (ScenarioFlag1 90) where Cyan fights the soldiers; with it
    closed, no scene at all. Never the vanilla first visit (ev_e_0099: into the Doma siege).
    With the check not done, WC's walk: in WC the trigger at (36, 23), down the camp's middle,
    runs Kefka's dash and "Cyan rushes in", which puts the party by Cyan's duels; the PR camp in
    that state had no trigger there, so the party walked all the way across to them (the user's
    playtest, 2026-11-06). The PR's own trigger on that tile (CAMP_WALK, Leo's talk) is set, its
    Leo and soldiers hidden; its script takes the party to the duels (imperial_camp_walk).
    In every WC state its 4th chest (CAMP_CHEST) is there, as WC sets the chest's bit at its
    start; vanilla shows it only after a scene WC skips. With the check done, the camp as it
    stands: its music, chests and exits, no scene (the reward no longer takes the camp off the
    world map: WC's trigger lets the party back in, imperial_camp)."""
    sc = S.load("sc_map_30410")
    ms = sc["Mnemonics"]
    assert ms[11]["operands"]["iValues"][:3] == [81, 1, 15] and ms[16]["operands"]["iValues"][:3] == [90, 1, 57] \
        and ms[55]["label"] and ms[56]["mnemonic"] == "Exit" and ms[30]["operands"]["sValues"][0] == CAMP_CHEST \
        and ms[12]["mnemonic"] == "PlayBGM", "Imperial Camp map changed"
    S.hook(sc, 11, "wc_camp", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SetEntities", s=[CAMP_CHEST]),
        if_flag(WC_FLAGS, CHECK_FLAGS["imperial_camp"], 1, "@done"),
    ] + gate("imperial_camp", "@closed") + [
        S.op("SetEntities", s=[CAMP_WALK]),
        S.op("Call", i=["@hide_leo"]),
        flag("ScenarioFlag1", 90),
        S.op("Jump", i=[15]),
        S.label("done"),
        S.op("PlayBGM", i=ms[12]["operands"]["iValues"][:2]),   # the camp's own music
        S.op("Exit"),
        S.label("closed"),
        S.op("PlayBGM", i=ms[12]["operands"]["iValues"][:2]),   # (it kept the world map's)
        S.op("Jump", i=[55]),
    ] + puppets("hide_leo", CAMP_WALK_NPCS, lambda k: [S.op("Hide", kind=2)]))
    # Music: WC's camp plays its own (Troops March On; SNES map 0x75 in the SNES harness) until
    # "Cyan rushes in" (WC: StartSong 0x32, The Unforgiven: imperial_camp_walk). The after-Doma
    # state (90) played The Unforgiven on arrival.
    assert ms[59]["mnemonic"] == "PlayBGM" and ms[59]["operands"]["iValues"][0] == 15, "Imperial Camp's music changed"
    S.hook(sc, 59, "wc_bgm", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("PlayBGM", i=ms[12]["operands"]["iValues"][:2]),
        S.op("Jump", i=[59]),
    ])
    arrive_on_entry(sc, 8, 21)   # the check's end (imperial_camp): SNES WC's cell, facing down
    return sc


def imperial_camp_walk():
    """The trigger at (36, 23) (sc_e_0114, vanilla's Leo's talk; set in a WC game by
    imperial_camp_map): the party to Cyan's duels, CYAN_DUELS, where WC's "Cyan rushes in" puts it
    (WC's Kefka dash before it is skipped: no battle in it, Kefka just runs). Once per visit
    (map-local CAMP_AT_CYAN)."""
    sc = S.load("sc_e_0114")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "SetEntities" and ms[1]["operands"]["sValues"][0] == CAMP_WALK \
        and ms[3]["operands"]["sValues"][0] == "E0114_00_350_a_01", "Leo's talk changed"
    x, y = CYAN_DUELS
    S.hook(sc, 1, "wc_to_cyan", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("MapLocalVariable", CAMP_AT_CYAN, 1, "@done"),
        S.op("Calc", i=[CAMP_AT_CYAN, 1], s=["MapLocalVariable", "←", "imm"]),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.35]),
        S.op("PlayBGM", i=[15, 1]),            # WC's "Cyan rushes in": StartSong 0x32, The Unforgiven
        S.op("Call", i=["@to_cyan"]),
        S.op("FadeIn", i=[0, 0, 0, 255], r=[0.35]),
        S.label("done"),
        S.op("Exit"),
    # the player and its follower, as vanilla's arrivals place them (sc_e_0133_1), facing Cyan
    ] + puppets("to_cyan", (-1001, 0), lambda k: [S.op("SetPos", i=[x, y], s=["WalkL"] if k == 0 else [], kind=2)]
                + ([S.op("LookAt", i=[3], kind=2)] if k == 0 else [])))
    return sc


def camp_no_join(name, *at):
    """Cyan's fights: no Cyan joining, no condition on him, no move to the reserve; and the leader himself beside Cyan
    (the remaster hides the leader and puts Sabin in his place, in the party or not; SNES WC: "change sabin to current
    party leader")."""
    sc = leader_as(name, 6) if name != "sc_e_0128" else S.load(name)
    ms = sc["Mnemonics"]
    copied = next((n + 1 for n, m in enumerate(ms) if m["label"] == "wc_leader"), 0)
    for i in at:
        m = ms[i]
        assert m["mnemonic"] == "AddCondition" or "カイエン" in m["operands"]["sValues"][0], f"{name}[{i}] changed"
        skip_at(sc, copied + i)
    if not copied:          # the last fight: a Sabin of the room's own (298)
        assert ms[2]["mnemonic"] == "BranchByLeader" and ms[2]["operands"]["iValues"][:2] == [6, 12] and \
            ms[21]["operands"]["iValues"][1] == 298, "Cyan's last fight changed"
        wc_jump(sc, 2, 12)
    return sc


def imperial_camp():
    """After Cyan's third fight (sc_e_0128_1, map 350): the seed's reward instead of the Magitek
    escape; the escape's steps done (ScenarioFlag1 93-96, ScenarioFlag4 164 off) but not its end
    (97: the camp off the world map; in WC the party may come back, imperial_camp_map); then, as
    SNES WC, the camp reloaded with the party at (8, 21) (imperial_camp_map).
    The script starts black from the battle (vanilla fades in at ms[10]): the reward fades in
    first, or its line opens on a black screen and waits for a press nobody sees (the user's
    playtest, 2026-11-06: "the screen just went black")."""
    sc = S.load("sc_e_0128_1")
    ms = sc["Mnemonics"]
    assert ms[3]["mnemonic"] == "SetVehicle" and ms[83]["operands"]["iValues"][0] == 93, "Imperial Camp end changed"
    assert ms[10]["mnemonic"] == "FadeIn", "Imperial Camp fade-in moved"
    out = S.load("sc_e_0133")["Mnemonics"]
    exit_ = next(m for m in out if m["mnemonic"] == "ChangeMap")
    assert exit_["operands"]["iValues"][:2] == [1, 11] and exit_["operands"]["sValues"][0] == "sc_e_0133_1", "camp exit changed"
    # SNES WC (event/imperial_camp.py, "imperial camp ... finish") gives the reward and reloads the
    # camp (0x75 at 8,21, facing down): the party stays in the camp, in its after state
    # (imperial_camp_map). Through 0.6.44 it led out to the world map beside the camp (exit_,
    # sc_e_0133_1; issue 10).
    S.hook(sc, 3, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("FadeIn", i=[0, 0, 0, 255], r=[0.7]),
    ] + give("imperial_camp", [("ScenarioFlag1", f) for f in (93, 94, 95, 96)]) + [
        reset("ScenarioFlag4", 164),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        flag(WC_FLAGS, ARRIVE),
        S.op("ChangeMap", i=[350, 1, 0, 0, 0, 0]),
        S.op("Exit"),
    ])
    return sc


def camp_scripts():
    return [(imperial_camp_map(), S.path("sc_map_30410")),
            (imperial_camp_walk(), S.path("sc_e_0114")),
            (camp_no_join("sc_e_0125", 15, 16), S.path("sc_e_0125")),
            (camp_no_join("sc_e_0125_1", 13), S.path("sc_e_0125_1")),
            (camp_no_join("sc_e_0127", 15), S.path("sc_e_0127")),
            (camp_no_join("sc_e_0127_1", 13), S.path("sc_e_0127_1")),
            (camp_no_join("sc_e_0128", 15), S.path("sc_e_0128")),
            (imperial_camp(), S.path("sc_e_0128_1"))]


def moogle_defense_ask():
    """Arvis offers the defense in his Narshe house, as SNES WC does. The house's Arvis uses
    sc_e_0017_5 as his talk script in a WC game; (Yes.) moves to the mines and starts the opening,
    while (Not now.) leaves the party in the house. sc_e_0017_6 only accepts that transition --
    entering the mines from either side never offers or starts the check."""
    out = []
    sc = S.load("sc_e_0017_5")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["sValues"][0] == "ev_e_0017" and ms[43]["operands"]["sValues"][0] == "sc_e_0017_6", \
        "Arvis scene changed"
    S.hook(sc, 1, "wc_ask", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Msg", s=["WC_MOOGLE_ASK"]),
        S.op("Select", s=["WC_MOOGLE_YES", "WC_MOOGLE_NO"]),
        selection(0, "@yes"),
        S.op("Exit"),
        S.label("yes"),
        flag(WC_FLAGS, MOOGLE_OFFERED),
        # The defense plays Locke's theme: vanilla starts it in this scene (ms[13], as Locke
        # arrives), which the ask skips, so the house's music ran on into the mines. The mines'
        # map script plays it again on re-entry while ScenarioFlag1 13 is set and 14 is not.
        S.op("PlayBGM", i=[CHARACTER_THEMES[2], 1]),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        S.op("ChangeMap", i=[318, 1, 0, 0, 1], s=["sc_e_0017_6"]),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0017_5")))

    sc = S.load("sc_e_0017_6")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["sValues"][0] == "ev_e_0017" and ms[3]["mnemonic"] == "FadeIn", "moogle opening changed"
    S.hook(sc, 1, "wc_accepted", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, MOOGLE_OFFERED, 0, "@out"),
        reset(WC_FLAGS, MOOGLE_OFFERED),
        S.op("Jump", i=["@vanilla"]),
        S.label("out"),
        S.op("Exit"),
    ])
    # The PR opening uses Terra herself (entity -1) for the collapsed figure and leaves her in
    # the Fall animation. Vanilla gets away with that because Terra cannot be in Locke's defense
    # party; WC can preserve a recruited Terra, so she otherwise remains horizontal while walking
    # (the user's Deck screenshot, 2026-11-15). SNES WC avoids touching party Terra by using a
    # separate NPC. Release the PR entity's pose before the next map constructs WC's parties.
    assert ms[19]["mnemonic"] == "ChangeMap" and ms[19]["operands"]["sValues"][0] == "sc_e_0017_7", \
        "moogle party transition changed"
    # Standing her up is not enough when Terra isn't leading: her actor is then a resident actor of
    # its own, which outlives the map, and it stood at (14, 12) on top of the defense's collapsed
    # Terra (ev_e_0018's entity 32) and stayed there after the reward, even after leaving the
    # mines (the user, 2026-12-17: "terra just standing there after moogle defense"). Vanilla never
    # shows it: Terra joins right after the defense. So, as after Esper Mountain's statue scene:
    # hidden, parked (WC:park_actors) and the party's leader shown again (-1 when Terra leads).
    S.hook(sc, 19, "wc_release_terra", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_terra_default"]),
    ] + terra_actor_gone("wc_terra_gone") + [
        S.op("Jump", i=["@vanilla"]),
    ] + puppets("wc_terra_default", (-1,),
                lambda k: [S.op("CueAnim", s=["Default"], i=[0, 1], kind=2)])
      + terra_actor_gone_puppets("wc_terra_gone"))
    out.append((sc, S.path("sc_e_0017_6")))
    return out


TERRA_ACTOR_GONE = (-1, -1001)   # Terra's actor hidden, then the party's leader shown


def terra_actor_gone(name):
    """The ops hiding Terra's resident actor left by the defense's opening (moogle_defense_ask)."""
    return [S.op("Call", i=[f"@{name}"]), S.op("SysCall", s=["WC:park_actors"])]


def terra_actor_gone_puppets(name):
    return puppets(name, TERRA_ACTOR_GONE,
                   lambda k: [S.op("Show" if TERRA_ACTOR_GONE[k] == -1001 else "Hide", kind=2)])


def moogle_defense_party():
    """The defense's parties (sc_e_0017_7): no Locke joining. SNES WC keeps every member of the
    active party and fills only its empty slots with moogles; the PR used to keep only its leader.
    Save the party before the guest moogles join, then let the plugin compose party 1 from it.
    The third party stays vanilla; so does Mog's, unless recruited Mog is already in party 1
    (WC:moogle_party sets SCRATCH): vanilla would put him in party 2 as well (the user's Deck,
    2026-11-19), so guest moogle 21, which party 1 then leaves unused, takes his place."""
    sc = S.load("sc_e_0017_7")
    ms = sc["Mnemonics"]
    assert ms[12]["operands"]["sValues"][0].endswith("ロック") and ms[14]["operands"]["iValues"][:5] == [1, 2, 19, 20, 21], \
        "moogle parties changed"
    assert ms[17]["mnemonic"] == "OrganizePartySlot" and ms[17]["operands"]["iValues"][:5] == [2, 11, 22, 23, 24], \
        "Mog's moogle party changed"
    no_mog = copy.deepcopy(ms[17])
    no_mog["label"] = ""
    no_mog["operands"]["iValues"][1] = 21
    S.hook(sc, 17, "wc_party2", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, SCRATCH, 0, "@vanilla"),
        no_mog,
        S.op("Jump", i=[17]),
    ])
    skip_at(sc, 12)
    S.hook(sc, 13, "wc_save_party", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:moogle_party_save"]),
        S.op("Jump", i=["@vanilla"]),
    ])
    S.hook(sc, 14, "wc_party", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:moogle_party"]),
        S.op("Jump", i=[14]),
    ])
    return sc




def moogle_defense():
    """After the Marshal (sc_e_0018_2, map 318): the moogles leave, then the seed's reward; no
    Locke/Terra party and escape story (ScenarioFlag1 14 = the defense over, as sc_e_0018_5 sets
    it); multi-party off and one party picked (as after Narshe's battle), back in the mines.
    Vanilla's moogles-leave call (ms[13]) empties party 1 behind its leader and makes Mog
    unselectable, so the picker opened without him (the user's Deck, 2026-11-19: "i lost mog").
    Party 1 is noted before that call; afterwards the plugin puts it back as it was, Mog
    selectable again and the guest moogles gone, and the picker starts from it."""
    sc = S.load("sc_e_0018_2")
    ms = sc["Mnemonics"]
    assert ms[13]["operands"]["sValues"][0].startswith("メンバー離脱") and ms[14]["operands"]["iValues"][:3] == [1, 2, 1], \
        "Marshal end changed"
    one_party = S.copy_ops(S.load("sc_e_0259_5"), 57, 64)
    assert ms[10]["mnemonic"] == "FadeOut", "Marshal end fade moved"
    S.hook(sc, 13, "wc_note_party", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:moogle_party_end"]),
        S.op("Jump", i=["@vanilla"]),
    ])
    S.hook(sc, 14, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:moogle_party_restore"]),  # party 1 back, Mog selectable, guests gone
        # Terra's actor off the field (moogle_defense_ask): again here for saves made during the
        # defense on 0.6.75 or older, where it stood through the defense
    ] + terra_actor_gone("wc_terra_gone") + [
        fade_in(),                                    # faded out at ms[10]: the reward's line shows
    ] + give("narshe_moogle_defense", [("ScenarioFlag1", 14)]) + [
        reset("ScenarioFlag3", 41),
        reset("ScenarioFlag3", 45),
        reset(WC_FLAGS, MOOGLE_OFFERED),
        S.op("ChangePartySlot", i=[1, 1]),
        S.op("SysCall", s=["WC:one_party"]),   # the moogle parties no longer stand in the mines
    ] + one_party + [
        # back in the mines as SNES WC leaves the party: vanilla's LoadMap (CA/DDED, kept by WC's
        # after_battle_mod) puts it at (14, 11), by the way north (narshe_mines_map; through
        # 0.6.44 point 1, the far end at 20,37: issue 10)
        flag(WC_FLAGS, ARRIVE),
        S.op("ChangeMap", i=[318, 1, 0, 0, 1, 0]),
        S.op("Exit"),
    ] + terra_actor_gone_puppets("wc_terra_gone"))
    return sc


def blackjack_deck():
    """The Blackjack's deck (sc_map_20170, map 119): the wheel (ev_e_0421) is only placed after
    the Magitek Factory's escape (ScenarioFlag1 194, which WC games never set: it would also bring
    that escape back in Vector): always in a WC game."""
    sc = S.load("sc_map_20170")
    ms = sc["Mnemonics"]
    assert ms[28]["operands"]["iValues"][:3] == [194, 0, 30] and ms[29]["operands"]["sValues"][0] == "ev_e_0421", "deck changed"
    wc_jump(sc, 28, 28)
    # The Floating Continent trip (the user's Deck, 2026-11-12: "flying to the floating continent
    # just puts me back on the blackjack deck and i'm able to take the wheel again"): the deck's
    # air force state (帝国空軍戦中: no wheel, the attack's entities, the fights' counter) sits
    # under the story's airship states (178 / 194 / 226 / ScenarioFlag2 26), which a WC game
    # never sets, so the trip's deck (sc_e_0560_2 sets ScenarioFlag2 29 and runs this script)
    # was the plain deck with its wheel. In a WC game: straight to the trip's own test (29 set,
    # 30 = landed not yet), else the plain deck as before.
    assert ms[2]["operands"]["iValues"][:3] == [178, 0, 24] and ms[17]["label"] == "魔大陸突入中" \
        and ms[18]["operands"]["iValues"][:3] == [29, 0, 24] and ms[19]["operands"]["iValues"][:3] == [30, 1, 24] \
        and ms[33]["label"] == "帝国空軍戦中", "deck's air force state changed"
    wc_jump(sc, 2, 17)
    return sc


def fc_airship_trip():
    """The flight to the Floating Continent (WC event/floating_continent.py airship_battle_mod),
    after the wheel. In a WC game:
      * the air force's alert before the first fight (sc_e_1056: "Uh-oh! It's the Imperial air
        force!", dialog $084F, CA/592F) doesn't show;
      * 3 of the 6 fights (WC: CA/5978 branches to CA/59BB): after the first, on to the fifth,
        with what vanilla does after the fourth (the counter, the thing coming closer) but its
        "There's something strange up ahead!" (WC: a pause instead, CA/59BB);
      * the party is healed as it jumps off the airship, before the Air Force (sc_e_0565_1;
        SNES CA/5A37); on landing (sc_e_0565_2, sc_e_0565_3) and before the escape's fight
        (sc_e_0606) only with -bnw, as BNW does (EE/B156, EE/B14A);
      * the landing (sc_e_0565_3) has no "Just ahead are Kefka, Gestahl..." (CA/5A68);
      * boarding from outside (sc_e_BJinboard_1) with the trip begun and not landed: a trip given
        up (the wheel was open on the trip's deck before the deck fix, and saves could keep its
        flag): the flag goes, so the deck is the plain one and the wheel offers the trip again.
        (A trip under way never boards: its deck comes from the wheel, the flight and battles.)"""
    out = []
    sc = S.load("sc_e_1056")
    ms = sc["Mnemonics"]
    assert [ms[i]["operands"]["sValues"][0] for i in (2, 3)] == ["E0560_01_119_a_01", "E0560_01_119_a_02"] \
        and ms[5]["mnemonic"] == "Encount", "air force alert changed"
    wc_jump(sc, 2, 3)
    out.append((sc, S.path("sc_e_1056")))

    sc = S.load("sc_e_1056_1")
    ms = sc["Mnemonics"]
    assert ms[3]["mnemonic"] == "Calc" and ms[3]["operands"]["iValues"][:2] == [1, 1] and \
        ms[5]["operands"]["sValues"][0] == "sc_e_1058", "first air force fight's end changed"
    after4 = S.load("sc_e_1058_1")["Mnemonics"]
    assert after4[18]["label"] == "4回目後" and after4[19]["operands"]["iValues"][:2] == [1, 4] \
        and after4[24]["operands"]["sValues"][0] == "E0560_02_119_a_01" and after4[25]["mnemonic"] == "AssignMoveRoute", \
        "air force's fourth fight changed"
    S.hook(sc, 3, "wc_three_fights", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Calc", i=[1, 4], s=["MapLocalVariable", "←", "imm"]),
        S.op("SetTimer", i=[1], s=["sc_e_1058"], r=[8]),
        S.op("FadeIn", i=[0, 0, 0, 255], r=[0.7]),
        S.op("Wait", r=[0.7]),
        S.op("AssignMoveRoute", i=[4, 201708]),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_1056_1")))

    # The party's heals (CA/CFBD: statuses cleared, HP/MP full). The SNES heals as the party
    # jumps off the airship, between Ultros/Chupon and the Air Force (CA/5A37), and the landing
    # heals nothing; BNW keeps that heal and adds two (ca_cb_cc.asm, ee.asm): on landing
    # (CA/5A5D -> EE/B156) and before the escape's fight (CA/DA48 -> EE/B14A). The PR heals only
    # after the Air Force. In a WC game: the jump's heal always; the landing's and the escape's
    # with -bnw (BNW is the base game), else none.
    falls = S.load("sc_e_0565_1")
    landed = S.load("sc_e_0565_2")
    sc = S.load("sc_e_0565_3")
    fms, lms, ms = falls["Mnemonics"], landed["Mnemonics"], sc["Mnemonics"]
    assert fms[10]["mnemonic"] == "EncountBoss" and fms[10]["operands"]["iValues"][0] == 460, "Air Force fight changed"
    assert [m["mnemonic"] for m in lms[2:5]] == ["RemoveCondition", "RecoveryMP", "ChangeMap"], "Air Force's end changed"
    assert ms[9]["operands"]["sValues"][0] == "E0559_00_119_a_01" and ms[3]["operands"]["iValues"][0] == 30 \
        and [m["mnemonic"] for m in ms[11:14]] == ["RemoveCondition", "RecoveryHP", "AutoSave"], \
        "Floating Continent landing changed"
    heal = S.copy_ops(landed, 2, 3) + S.copy_ops(sc, 12, 13) + S.copy_ops(landed, 3, 4)
    S.hook(falls, 10, "wc_jump_heal", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla")] + heal)
    out.append((falls, S.path("sc_e_0565_1")))

    def bnw_heal_only(past):
        """The PR's heal here runs in a WC game only with -bnw (else on after `past`)."""
        return [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            S.op("SysCall", s=["WC:has -bnw"]),
            if_flag(WC_FLAGS, SCRATCH, 1, "@vanilla"),
            S.op("Jump", i=[past]),
        ]
    S.hook(landed, 2, "wc_landing_heal", bnw_heal_only(3))      # on at the ChangeMap
    out.append((landed, S.path("sc_e_0565_2")))

    skip_at(sc, 9, "wc_no_line")
    S.hook(sc, 11, "wc_landing_heal", bnw_heal_only(12))       # on at the AutoSave
    out.append((sc, S.path("sc_e_0565_3")))

    escape = S.load("sc_e_0606")
    ems = escape["Mnemonics"]
    assert ems[1]["mnemonic"] == "Encount" and ems[1]["operands"]["iValues"][0] == 452, "escape's fight changed"
    S.hook(escape, 1, "wc_escape_heal", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:has -bnw"]),
        if_flag(WC_FLAGS, SCRATCH, 0, "@vanilla"),
    ] + copy.deepcopy(heal))
    out.append((escape, S.path("sc_e_0606")))

    sc = S.load("sc_e_BJinboard_1")
    ms = sc["Mnemonics"]
    assert ms[3]["mnemonic"] == "ChangeScript" and ms[3]["operands"]["sValues"][0] == "sc_map_20170", "Blackjack boarding changed"
    S.hook(sc, 3, "wc_trip_given_up", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 29, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 30, 1, "@vanilla"),
        reset("ScenarioFlag2", 29),
    ])
    out.append((sc, S.path("sc_e_BJinboard_1")))
    return out


def narshe_town():
    """Narshe (sc_Map_20010, map 3): the PR's town script is the story in order (the raid, the
    bridge chase, the gate guards...); in a WC game none of it: on to its later entity sets (the
    WoB: from ev_e_0089, the secret entrance; the WoR: ev_e_0703)."""
    sc = S.load("sc_Map_20010")
    ms = sc["Mnemonics"]
    assert ms[23]["operands"]["iValues"][:3] == [11, 1, 38] and ms[66]["label"] == "ev_e_0089" and ms[104]["label"] == "ev_e_0703", \
        "Narshe town changed"
    S.hook(sc, 23, "wc_narshe", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 41, 1, "@wor"),
        S.op("Jump", i=[65]),
        S.label("wor"),
        S.op("Jump", i=[103]),
    ])
    # the WoR's thief who walks up at the town gate (ev_e_0777: "Haven't we met someplace
    # before?"); WC's start sets MET_LONE_WOLF_WOR (event/narshe_wor.py), so it never plays
    assert ms[149]["operands"]["iValues"][:3] == [22, 1, 151] and ms[150]["operands"]["sValues"][0] == "ev_e_0777", \
        "Narshe's WoR thief changed"
    skip_at(sc, 150, "wc_no_scene")
    return sc


# Story scenes outside WC's checks (the user's playtest, 2026-11-12: Setzer and Cid's engine-room
# scene on the Blackjack). The plugin already skips their lines (WcEvents.SkipStoryLine), which
# left them playing as silent animations. In a WC game each is cut where it starts: its map
# script doesn't place it (`no_layer`) or its trigger script goes straight to what the scene
# leads to. tools/wc_scene_audit.py lists the scenes a WC game can still reach.
NO_SCENE_LAYERS = [
    # (map script, index of the SetEntities, layer, what it is)
    ("sc_Map_20101_1", 10, "ev_e_0119", "Doma Castle: Cyan runs to the poisoned king (WC sets CYAN_FOUND_POISONED_KING_DOMA)"),
    ("sc_Map_20101_2", 10, "ev_e_0156", "Doma Castle: the poisoned soldiers' room (WC: CYAN_FOUND_POISONED_FAMILY_DOMA)"),
    ("sc_map_30591_1", 3, "ev_e_0551", "Esper Mountain's end: the espers and Yura (WC sets FOUND_ESPERS_ESPER_MOUNTAIN)"),
    ("sc_map_30521_2", 12, "ev_e_0393", "Magitek Factory: Kefka throws Ifrit and Shiva away"),
    ("sc_map_20081_2", 19, "ev_e_1108", "the Returners' hideout: a wounded soldier talks in his sleep"),
    ("sc_map_20371_3", 5, "ev_e_0671", "Figaro Castle WoR's prison: Gerad overheard (WC hides him: GERAD_PRISON_FIGARO_CASTLE)"),
    ("sc_map_30470", 9, "ev_e_0216", "Baren Falls: the talk on the cliff (Shadow leaves)"),
    ("sc_map_30430", 3, "ev_e_0160", "the Phantom Train's platform: finding the train (WC: phantom train skip find train event)"),
]

# the Phantom Train's friendly ghosts, who join when talked to (WC: "do not allow recruiting
# ghosts", recruit_ghosts_mod)
TRAIN_GHOSTS = ["sc_e_0165", "sc_e_0170", "sc_e_0175", "sc_e_0178", "sc_e_0192", "sc_e_0200"]
# where the roof's ghosts stand once they've surrounded the party (sc_map_30440_1 "ghost_surround",
# the map's own state after the scene): (entity, x, y, animation)
TRAIN_ROOF_GHOSTS = [(6, 119, 5, "Default"), (7, 122, 6, "WalkR"), (8, 128, 5, "Default"), (9, 126, 6, "WalkL"),
                     (10, 118, 5, "Default"), (11, 121, 6, "WalkR"), (12, 129, 5, "Default"), (13, 127, 6, "WalkL"),
                     (14, 120, 6, "WalkR"), (15, 119, 6, "Default"), (80, 128, 6, "Default")]


def phantom_train_scenes():
    """The Phantom Train (WC event/phantom_train.py: find_train_mod, enter_train_mod,
    recruit_ghosts_mod, engineer_switch_mod, escape_ghosts_mod, restaurant_mod, ziegfried_mod).
    WC keeps the dungeon (the roof fight, Sabin's jump to the front cars, the lever, the dining
    car's meal, Siegfried, the engine) and cuts its story. In a WC game:
      * boarding (sc_e_0161, map 355): straight into the first car, the train departs with no
        scene (sc_e_0161_1), and the "won't open" scene's flag (ScenarioFlag1 109, with its
        layer: the car's ghosts) is set, so the front door leads out at once;
      * Sabin's lever in the third car (sc_e_0172): nothing;
      * the friendly ghosts (TRAIN_GHOSTS): nothing (no joining);
      * after the roof fight (sc_e_0185_2, map 624): the ghosts already stand round the party
        (where the map puts them after vanilla's scene), the party where it ends;
      * the ladder (sc_e_0186): its flag and the jump's trigger, no ghosts closing in;
      * the plan to detach the cars (sc_e_0188): its flag, then on into the sixth car;
      * the lever there (sc_e_0189): the cars detached at once (114; vanilla goes outside to
        watch them roll away), with vanilla's second pull's shake (sc_e_0190, 115);
      * the dining car (sc_e_0196, sc_e_0197): the meal's recovery and its line only;
      * Siegfried (sc_e_0202): the fight."""
    out = []

    def done(sc, name):
        out.append((sc, S.path(name)))

    sc = S.load("sc_e_0161")
    ms = sc["Mnemonics"]
    assert ms[32]["mnemonic"] == "FadeOut" and ms[33]["operands"]["sValues"][0] == "sc_e_0161_1", "the train's door changed"
    S.hook(sc, 1, "wc_board", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla")] + S.copy_ops(sc, 32, 34) + [S.op("Exit")])
    done(sc, "sc_e_0161")

    sc = S.load("sc_e_0161_1")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["sValues"][0] == "ev_e_0161" and ms[3]["mnemonic"] == "FadeIn" and \
        ms[16]["mnemonic"] == "PlayEnvSe" and ms[19]["mnemonic"] == "PlayBGM" and \
        [ms[i]["operands"]["iValues"][0] for i in (42, 43, 44)] == [108, 167, 166] and ms[45]["mnemonic"] == "ShowMapTitle", \
        "the train's departure changed"
    S.hook(sc, 1, "wc_departed", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SetEntities", s=["ev_e_0163"]),       # as sc_e_0163 leaves the car (its ghosts)
    ] + S.copy_ops(sc, 16, 17) + S.copy_ops(sc, 19, 20) + S.copy_ops(sc, 42, 45) + [
        flag("ScenarioFlag1", 109),                  # the rear door's scene: seen
    ] + S.copy_ops(sc, 3, 4) + S.copy_ops(sc, 45, 46) + [S.op("Exit")])
    done(sc, "sc_e_0161_1")

    for name in ["sc_e_0172"] + TRAIN_GHOSTS:
        sc = S.load(name)
        ms = sc["Mnemonics"]
        if name == "sc_e_0172":
            assert ms[27]["operands"]["iValues"][0] == 6 and ms[3]["mnemonic"] == "Msg", "Sabin's lever changed"
        else:
            assert any(m["mnemonic"] == "SysCall" and m["operands"]["sValues"][0].startswith("メンバー加入")
                       for m in ms) and ms[1]["mnemonic"] == "Msg", f"{name}: a ghost's join changed"
        S.hook(sc, 1, "wc_no_scene", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), S.op("Exit")])
        done(sc, name)

    sc = S.load("sc_e_0185_2")
    ms = sc["Mnemonics"]
    assert ms[4]["operands"]["iValues"][0] == 159 and ms[156]["operands"]["iValues"][0] == 110 and \
        ms[157]["mnemonic"] == "AutoSave" and ms[898]["label"] == "event_end", "the roof's surround changed"
    ghosts = TRAIN_ROOF_GHOSTS
    S.hook(sc, 4, "wc_surrounded", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_ghosts"]),
        S.op("Call", i=[898]),                      # vanilla's end: the party at (124, 6), the actors hidden
        fade_in(),
        flag("ScenarioFlag1", 110),
        S.op("AutoSave"),
        S.op("Exit"),
    ] + puppets("wc_ghosts", [g[0] for g in ghosts],
                lambda k: [S.op("SetPos", i=[ghosts[k][1], ghosts[k][2]], s=[ghosts[k][3]], kind=2)]))
    done(sc, "sc_e_0185_2")

    sc = S.load("sc_e_0186")
    ms = sc["Mnemonics"]
    assert ms[10]["operands"]["iValues"][0] == 111 and ms[11]["operands"]["sValues"][0] == "ev_e_0187", "the roof's ladder changed"
    S.hook(sc, 1, "wc_no_scene", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla")] + S.copy_ops(sc, 10, 12) + [S.op("Exit")])
    done(sc, "sc_e_0186")

    sc = S.load("sc_e_0188")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [113, 1, 81] and ms[81]["label"] and \
        ms[86]["operands"]["iValues"][:2] == [362, 1], "the plan to detach the cars changed"
    S.hook(sc, 2, "wc_no_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        flag("ScenarioFlag1", 113),
        S.op("Jump", i=[81]),                       # vanilla's second visit: into the sixth car
    ])
    done(sc, "sc_e_0188")

    sc = S.load("sc_e_0189")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [114, 1, 9] and ms[10]["operands"]["sValues"][0] == "sc_e_0190", \
        "the detaching lever changed"
    S.hook(sc, 2, "wc_detach", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        flag("ScenarioFlag1", 114),                 # detached (sc_e_0189_1's flag)
        S.op("Jump", i=[9]),                        # the second pull's shake (sc_e_0190: 115)
    ])
    done(sc, "sc_e_0189")

    for name, at, heal in (("sc_e_0196", 2, 22), ("sc_e_0197", 9, 51)):
        sc = S.load(name)
        ms = sc["Mnemonics"]
        assert [ms[i]["mnemonic"] for i in range(heal, heal + 6)] == \
            ["PlaySE", "Flash", "RecoveryHP", "RecoveryMP", "RemoveCondition", "Msg"], f"{name}: the meal changed"
        S.hook(sc, at, "wc_meal", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla")] + S.copy_ops(sc, heal, heal + 6) + (
            [flag("ScenarioFlag1", 116)] if name == "sc_e_0196" else []) + [S.op("Exit")])
        done(sc, name)

    sc = S.load("sc_e_0202")
    ms = sc["Mnemonics"]
    assert ms[15]["mnemonic"] == "EncountBoss" and ms[15]["operands"]["sValues"][0] == "sc_e_0202_1", "Siegfried changed"
    S.hook(sc, 1, "wc_no_scene", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla")] + S.copy_ops(sc, 15, 17))
    done(sc, "sc_e_0202")
    return out


def no_layer(name, at, layer, why):
    """In a WC game, a map script doesn't place a story scene's entity layer (its trigger and
    actors): the SetEntities at `at` is skipped."""
    sc = S.load(name)
    ms = sc["Mnemonics"]
    assert ms[at]["mnemonic"] == "SetEntities" and ms[at]["operands"]["sValues"][0] == layer, f"{name}: {why}: changed"
    skip_at(sc, at, "wc_no_scene")
    return sc


DARILL_EXIT = (WOR_MAP, 11)   # the World of Ruin at Darill's tomb (Map_30650's way out)


def story_scenes():
    """Every cut story scene: [(script, vanilla file)]."""
    out = [(no_layer(*row), S.path(row[0])) for row in NO_SCENE_LAYERS]

    # Doma Castle, Cyan's family's room (sc_map_20101_6, map 81 = SNES 124): after the poisoning his
    # wife and son lie there (ev_e_0120: Mina and Shun cued to Fall, until ScenarioFlag2 3). WC hides
    # them with the poisoning's other NPCs (event/doma_wob.py clears VARIOUS_DOMA_POISONING at the
    # start: SNES map 124's (32,29) and (34,31)). In a WC game: the room without them.
    sc = S.load("sc_map_20101_6")
    ms = sc["Mnemonics"]
    assert ms[9]["operands"]["iValues"][:3] == [3, 1, 12] and ms[10]["operands"]["sValues"][0] == "ev_e_0120" and \
        ms[11]["mnemonic"] == "Call" and ms[12]["label"], "Doma's family room changed"
    wc_jump(sc, 9, 12, "wc_no_scene")
    out.append((sc, S.path("sc_map_20101_6")))

    # The Blackjack's stairs down to the engine room (sc_e_1033, map 121): after Gestahl's dinner
    # (ScenarioFlag2 1, which WC's start sets) and until the scene's own flag (ScenarioFlag1 73)
    # they play Setzer and Cid's talk about Darill (sc_e_1033_1, map 122). In a WC game: the
    # stairs, nothing else (vanilla's own branch when no scene is due).
    sc = S.load("sc_e_1033")
    ms = sc["Mnemonics"]
    assert ms[4]["operands"]["sValues"][0] == "sc_e_1033_1" and ms[5]["label"] and \
        ms[6]["mnemonic"] == "ChangeMap" and ms[6]["operands"]["iValues"][:2] == [122, 1] and not ms[6]["operands"]["sValues"][0], \
        "the Blackjack's engine room stairs changed"
    wc_jump(sc, 1, 5, "wc_no_scene")
    out.append((sc, S.path("sc_e_1033")))

    # Sabin's cabin (the door, sc_e_0046_0, map 36): until Sabin's scenario reaches the cabin's
    # old man (ScenarioFlag1 36) or Vargas (41), going in plays "What's that smell?" and the
    # tea scene (sc_e_0046, map 37). In a WC game: the door.
    sc = S.load("sc_e_0046_0")
    ms = sc["Mnemonics"]
    assert ms[4]["operands"]["sValues"][0] == "sc_e_0046" and ms[5]["label"] and \
        ms[6]["operands"]["iValues"][:2] == [37, 1] and not ms[6]["operands"]["sValues"][0], "Sabin's cabin door changed"
    wc_jump(sc, 2, 5, "wc_no_scene")
    out.append((sc, S.path("sc_e_0046_0")))

    # South Figaro's pub (sc_map_20071_4, map 42): Shadow sits there from his scene (ScenarioFlag1
    # 27, which WC's start sets) until Vargas (41); talking to him plays his introduction and
    # his naming screen. WC hides him (event/south_figaro.py: SHADOW_SOUTH_FIGARO_PUB). In a WC
    # game: the pub without him (vanilla's branch for that, with the pub's music).
    sc = S.load("sc_map_20071_4")
    ms = sc["Mnemonics"]
    assert ms[8]["operands"]["iValues"][:3] == [27, 0, 13] and ms[11]["operands"]["sValues"][0] == "ev_e_0041" and \
        ms[13]["label"], "South Figaro's pub changed"
    wc_jump(sc, 8, 13, "wc_no_scene")
    out.append((sc, S.path("sc_map_20071_4")))

    # Kohlingen (Rachel's house, sc_e_0283, map 102): talking to the herbalist plays Locke's
    # flashback with Rachel. WC deletes that event (event/kohlingen.py rachel_house_mod). In a
    # WC game: his line from after the flashback (sc_e_0288).
    sc = S.load("sc_e_0283")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [145, 1, 28] and ms[29]["operands"]["sValues"][0] == "sc_e_0288", \
        "Rachel's house changed"
    wc_jump(sc, 1, 28, "wc_no_scene")
    out.append((sc, S.path("sc_e_0283")))

    # Figaro Castle (sc_e_0028, map 27): until it's seen (ScenarioFlag1 16), talking to the priest
    # plays Edgar and Sabin's coin-toss flashback (sc_e_0028_1, map 28). In a WC game: her talk.
    sc = S.load("sc_e_0028")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [16, 1, 7] and ms[6]["operands"]["sValues"][0] == "sc_e_0028_1" and \
        ms[8]["operands"]["sValues"][0] == "sc_npc_20051_6_1", "Figaro's priest changed"
    wc_jump(sc, 1, 7, "wc_no_scene")
    out.append((sc, S.path("sc_e_0028")))

    # Kefka in Vector's jail (sc_e_0498, map 171): walking up to his cell starts his monologue and
    # the dinner's timer (ScenarioFlag2 2: the dinner's talks, which WC games never start; on
    # time out it changes scripts). In a WC game: nothing (he stays in his cell).
    sc = S.load("sc_e_0498")
    ms = sc["Mnemonics"]
    assert ms[2]["operands"]["sValues"][0] == "タイマー表示" and ms[9]["mnemonic"] == "Msg", \
        "Kefka's jail changed"
    S.hook(sc, 1, "wc_no_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0498")))

    # Kohlingen (sc_e_0281, map 102): an old man walks up to the party and talks about Locke and
    # Rachel. In a WC game: nothing.
    sc = S.load("sc_e_0281")
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "Calc" and ms[12]["operands"]["sValues"][0] == "E0281_00_102_a_01", "Kohlingen's old man changed"
    S.hook(sc, 1, "wc_no_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Calc", i=[1, 1], s=["MapLocalVariable", "←", "imm"]),   # as vanilla: once a visit
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0281")))

    # Darill's tomb (the stairs Dullahan opens, sc_e_0700, map 468): vanilla moves Setzer to the
    # reserve and plays two flashbacks in the Falcon's hangar (map 577: sc_e_0700_1, then
    # sc_e_0701/sc_e_0702 by talking to a Setzer there) before the Falcon scene (sc_e_0703, where
    # this port gave the reward; the hangar has no way out). WC (event/daryl_tomb.py) gives the
    # reward after Dullahan and makes the stairs the way back to the World of Ruin, Falcon
    # scenes cut. In a WC game: out to the World of Ruin at the tomb (and the reward on the stairs
    # for a save whose Dullahan fell before the gravestone gave it: gate met, not done).
    sc = S.load("sc_e_0700")
    ms = sc["Mnemonics"]
    assert ms[2]["operands"]["sValues"][0].endswith("セッツァー") and \
        ms[7]["operands"]["sValues"][0] == "sc_e_0700_1", "Darill's tomb stairs changed"
    S.hook(sc, 1, "wc_daryl_tomb", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["daryl_tomb"], 1, "@out"),
    ] + gate("daryl_tomb", "@out") + give("daryl_tomb") + [
        S.label("out"),
        S.op("ChangeMap", i=list(DARILL_EXIT)),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0700")))

    # The gravestone (sc_e_0699) and after the fight (sc_e_0699_1), as WC's daryl_tomb.py: the stone names the reward
    # ("FENRIR SLEEPS HERE"), which is given where the party stands, before the wall opens; no look up at the wall.
    sc = S.load("sc_e_0699")
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "Msg" and ms[7]["operands"]["sValues"][0] == "sc_e_0699_1", "Darill's gravestone changed"
    S.hook(sc, 2, "wc_sleeps", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=[f"WC:sleeps daryl_tomb 0 {ms[2]['operands']['sValues'][0]}"]),
        S.op("Jump", i=["@vanilla"]),
    ])
    out.append((sc, S.path("sc_e_0699")))
    sc = S.load("sc_e_0699_1")
    ms = sc["Mnemonics"]
    assert [ms[n]["mnemonic"] for n in (4, 5, 6, 12, 14)] == ["Wait", "Call", "PlaySE", "Call", "SetFlag"] and \
        ms[36]["mnemonic"] == "Move" and ms[51]["mnemonic"] == "Move" and ms[47]["operands"]["iValues"][:2] == [1, 6], \
        "after Dullahan changed"
    S.hook(sc, 4, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_up"]),
        if_flag(WC_FLAGS, CHECK_FLAGS["daryl_tomb"], 1, "@wc_given"),
    ] + give("daryl_tomb") + [
        S.label("wc_given"),
        S.op("Jump", i=[5]),
    ] + puppets("wc_up", (-1001,), lambda k: [S.op("LookAt", i=[0], kind=2)]))
    S.hook(sc, 12, "wc_wall", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_open"]),
        S.op("Jump", i=[12]),
    ] + puppets("wc_open", (6,), lambda k: [S.op("Hide", kind=2)]))
    out.append((sc, S.path("sc_e_0699_1")))
    return out


def narshe_rooms():
    """Narshe's houses in a WC game (WC's start is after the opening: the town's regular WoB state;
    the PR keys it to story flags WC's start leaves off because they also start scenes: ScenarioFlag1
    194, after the Magitek Research Facility; 138). The four shops (sc_map_20011_6/8/9/10): their
    WoB stock (groups 44-47, the SNES shops WC randomizes), not the opening's (18-21: SNES shops
    WC calls inaccessible, never randomized). The treasure room (sc_map_20011_13): the locked
    chest and its owner (ev_e_0259; without it the chest drawn in the map had nothing there: no
    collision, no "It's locked.")."""
    out = []
    for name in ("sc_map_20011_6", "sc_map_20011_8", "sc_map_20011_9", "sc_map_20011_10"):
        sc = S.load(name)
        ms = sc["Mnemonics"]
        assert ms[1]["operands"]["iValues"][:3] == [194, 1, 6] and ms[6]["label"] and \
            ms[9]["operands"]["sValues"][0] == "ev_e_0259", f"Narshe shop {name} changed"
        S.hook(sc, 1, "wc_narshe_shop", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            S.op("Jump", i=[6]),                    # after the Magitek Research Facility
        ])
        out.append((sc, S.path(name)))
    sc = S.load("sc_map_20011_13")
    ms = sc["Mnemonics"]
    assert ms[9]["operands"]["iValues"][:3] == [138, 0, 21] and ms[11]["operands"]["sValues"][0] == "ev_e_0259", \
        "Narshe treasure room changed"
    S.hook(sc, 9, "wc_treasure_room", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[9]),                        # on to its WoB / WoR entities
    ])
    out.append((sc, S.path("sc_map_20011_13")))
    return out


# Thamasa's shop rooms (map 20271: 1 item, 2 weapons + armor, 3 relics) and the code at which each
# picks its shopkeepers by ScenarioFlag2 12, with that branch's target (the working set)
THAMASA_SHOPS = (("sc_map_20271_1", 21, 25), ("sc_map_20271_2", 18, 22), ("sc_map_20271_3", 18, 22))


def thamasa_shops():
    """Thamasa's shops in a WC game (the user's Deck game, 2026-11-12: "shops in thamasa aren't
    talking to me"). The PR keys its shopkeepers to ScenarioFlag2 12, which only vanilla's landing
    near Thamasa with Leo sets (sc_e_0518_1, world map): before it the rooms hold stand-ins with no
    script (ev_e_0001), after it the shops (ev_e_0518: groups 48-51, the SNES shops WC randomizes).
    WC never plays that landing and the flag can't be a start flag (it also arms the town's arrival
    scenes, sc_map_20270's ev_e_0519/0520): in a WC game the rooms always take the shops. The
    same rooms serve the WoR."""
    out = []
    for name, at, target in THAMASA_SHOPS:
        sc = S.load(name)
        ms = sc["Mnemonics"]
        assert ms[at]["mnemonic"] == "Branch" and ms[at]["operands"]["iValues"][:3] == [12, 1, target] \
            and ms[at]["operands"]["sValues"][0] == "ScenarioFlag2" and ms[target]["label"] \
            and ms[target + 1]["operands"]["sValues"][0] == "ev_e_0518", f"Thamasa shop {name} changed"
        wc_jump(sc, at, target, label="wc_thamasa_shop")
        out.append((sc, S.path(name)))
    return out


def thamasa_strago_house():
    """Strago's house in Thamasa (sc_map_20271_5) in a WC game: nobody home. The same flag 12 as
    the shops: before it the PR places a Strago stand-in with no script (ev_e_0001, "Strago (before
    the event)"), which WC's game showed for good, silent, even with Strago in the party. WC's
    start clears his at-home NPC bit (event/burning_house.py: STRAGO_THAMASA_HOME), as vanilla's
    house is after the fire (16 set: no entity set): the WC branch goes to the script's end."""
    sc = S.load("sc_map_20271_5")
    ms = sc["Mnemonics"]
    assert ms[18]["mnemonic"] == "Branch" and ms[18]["operands"]["iValues"][:3] == [12, 1, 21] \
        and ms[19]["operands"]["sValues"][0] == "ev_e_0001" and ms[28]["label"] and ms[29]["mnemonic"] == "Exit", \
        "Strago's house changed"
    wc_jump(sc, 18, 28, label="wc_strago_house")
    return sc


def south_figaro_basement():
    """South Figaro's basement (sc_map_20071_12, map 50): WC's South Figaro is the town as it is
    after Locke's escape (event/south_figaro.py: not occupied; the start flags no longer set
    ScenarioFlag1 50, the occupation) with Celes still chained below (its npc bit). The PR places
    her only "during Locke's scenario" (50 set, 64 not): in a WC game, until she is freed. Its
    music is the town's (Kids Run Through the City; WC's SNES basement 0x53 in the SNES harness),
    not the occupation's Under Martial Law that scenario plays."""
    sc = S.load("sc_map_20071_12")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [50, 0, 11] and ms[2]["operands"]["iValues"][:3] == [64, 1, 11] \
        and ms[6]["operands"]["sValues"][0] == "ev_e_0079", "South Figaro basement changed"
    assert ms[4]["mnemonic"] == "PlayBGM" and ms[4]["operands"]["iValues"][0] == 22, "South Figaro basement's music changed"
    S.hook(sc, 1, "wc_basement", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("PlayBGM", i=[21, 1]),
        S.op("Jump", i=[4]),                        # on at 5, "during Locke's scenario": Celes until freed (59)
    ])
    return sc


SPINACH_RAG = "スピナッチラグ"   # the opera maps' label before PlayBGM 32


def opera_music(sc, name):
    """An opera house map (sc_map_20160, sc_Map_20161_1-4): vanilla picks the Overture (158, the
    overture seen) or the Wedding Waltz (165, performed) between the story's opera scenes, and
    Spinach Rag, the house's own theme, before and after them. WC's start is after the opera's
    story (SAW_OPERA_OVERTURE ... SETZER_ABDUCTED_CELES): its SNES game plays Spinach Rag in every
    opera map, before and after the performance quest (SNES harness, seed gaadl68ix7j4, maps
    0xE7-0xEB). The disruption's own track (167/176 running, 177 after) stays: those branches
    come first."""
    ms = sc["Mnemonics"]
    at = next(i for i in range(1, 12) if ms[i]["mnemonic"] == "Branch" and ms[i]["operands"]["iValues"][:2] == [165, 1]
              and ms[i]["operands"]["sValues"][0] == "ScenarioFlag1")
    rag = next(i for i, m in enumerate(ms) if m.get("label") == SPINACH_RAG)
    before = {ms[i]["operands"]["iValues"][0] for i in range(1, at) if ms[i]["mnemonic"] == "Branch"}
    assert {177, 176, 167} <= before and any(m["mnemonic"] == "PlayBGM" and m["operands"]["iValues"][0] == 32
                                            for m in ms[rag:rag + 3]), f"{name}'s music changed"
    wc_jump(sc, at, rag, "wc_opera_bgm")
    return sc


def story_music():
    """Map music the PR keys to a story scene WC's start leaves "in progress" (tools/wc_scene_audit.py
    --music lists every map whose music depends on story flags; WC's SNES game read in the SNES
    harness, seed gaadl68ix7j4, the user's report 2026-11-12: Kefka's theme in Figaro Castle):
      * the opera house: Spinach Rag (opera_music);
      * Narshe's house where Terra wakes (sc_map_20011_14): "Awakening" until Terra's escape
        (ScenarioFlag1 14, the moogle defense's reward): WC's Narshe plays the town's theme
        (SNES maps 0x14-0x2F: The Mines of Narshe, never Awakening);
      * South Figaro's pub (sc_map_20071_5): Shadow's theme while Shadow sits there (ScenarioFlag1
        27, which WC's start sets; WC hides him): Kids Run Through the City, as every South Figaro
        map in WC's game (SNES 0x4A-0x59);
      * Mobliz in the WoR (sc_map_20341_9, the house with the Phunbaba trigger): The Unforgiven
        between the Phunbaba fights (ScenarioFlag2 99, set by WC's start): From That Day On...,
        WC's (SNES 0x96/0x9A: its entrance event plays 0x34 until Terra is recruited)."""
    out = []
    for name in ("sc_map_20160", "sc_map_20161_2", "sc_map_20161_3", "sc_map_20161_4"):
        sc = opera_music(S.load(name), name)
        if name == "sc_map_20160":
            ms = sc["Mnemonics"]
            assert ms[36]["operands"]["iValues"][:3] == [177, 1, 38] and \
                ms[39]["operands"]["sValues"][0] == "ev_e_0278" and ms[78]["label"], \
                "opera entrance entities changed"
            # SNES WC clears MAN_OPERA_ENTRANCE and IMPRESARIO_OPERA_ENTRANCE at startup.  PR
            # represents those NPCs with mutually exclusive entity layers instead of NPC bits;
            # with WC's SAW_OPERA_OVERTURE flag, vanilla selects ev_e_0278 and puts the blocking
            # "There's a performance underway" attendant at the front door.  Leave the entrance
            # on its entity-default layer in WC so the player can reach the lobby impresario and
            # start the Celes-gated disruption check, in every check state just like SNES WC.
            S.hook(sc, 36, "wc_opera_entrance", [
                if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
                S.op("Jump", i=[78]),
            ])
        out.append((sc, S.path(name)))
    sc = S.load("sc_map_20011_14")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [14, 1, 4] and ms[2]["operands"]["iValues"][0] == 4 and ms[4]["label"], \
        "Narshe's Awakening house changed"
    wc_jump(sc, 1, 4, "wc_bgm")                 # on at 5: WoB Narshe / WoR
    # WC moves Arvis into this house as the moogle-defense check giver. The PR already has his
    # ev_e_0017 puppet here, but its story flags otherwise select no entity layer after the opening.
    # Show him only in the WoB while the check and its Mog gate are open.
    assert ms[12]["operands"]["iValues"][:3] == [10, 0, 65], "Narshe house entities changed"
    S.hook(sc, 12, "wc_arvis", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["narshe_moogle_defense"], 1, "@out"),
        if_flag("ScenarioFlag2", 41, 1, "@out"),
    ] + gate("narshe_moogle_defense", "@out") + [
        S.op("SetEntities", s=["ev_e_0017"]),
        S.label("out"),
        S.op("Jump", i=[65]),
    ])
    out.append((sc, S.path("sc_map_20011_14")))
    sc = S.load("sc_map_20071_5")
    ms = sc["Mnemonics"]
    assert ms[9]["operands"]["iValues"][:3] == [27, 0, 13] and ms[11]["operands"]["iValues"][0] == 12 and \
        ms[13]["label"] and ms[14]["operands"]["iValues"][0] == 21, "South Figaro's pub changed"
    wc_jump(sc, 9, 13, "wc_bgm")                # on at 14: Kids Run Through the City
    out.append((sc, S.path("sc_map_20071_5")))
    sc = S.load("sc_map_20341_9")
    ms = sc["Mnemonics"]
    assert ms[5]["operands"]["iValues"][:3] == [99, 0, 11] and ms[7]["mnemonic"] == "PlayBGM" and \
        ms[7]["operands"]["iValues"][0] == 15 and ms[13]["operands"]["iValues"][0] == 57, "Mobliz WoR house changed"
    S.hook(sc, 7, "wc_bgm", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("PlayBGM", i=[57, 1]),
        S.op("Jump", i=[7]),                    # on at 8: the Phunbaba trigger
    ])
    out.append((sc, S.path("sc_map_20341_9")))
    return out


def figaro_castle_map():
    """Figaro Castle's main WoB map (sc_map_20050): WC clears the SNES NPC bit shared by the
    castle guards during initialization. The PR models those two guards as the ev_e_0018_1 or
    ev_e_0026 entity layers instead; skip both layers in a WC game so they do not block the doors
    to the east and west wings (and therefore the shops).

    Music: vanilla plays Kefka's theme here between naming Edgar (ScenarioFlag1 17) and Kefka's
    visit (20/21), and the fire's track while Kefka attacks (23, not 24). The throne check sets
    17 and WC plays no Kefka scene, so a WC game always gets the castle's theme (the user's game,
    2026-11-12: Kefka's theme after the throne check)."""
    sc = S.load("sc_map_20050")
    ms = sc["Mnemonics"]
    assert ms[21]["operands"]["iValues"][:3] == [15, 1, 24] and \
        ms[22]["operands"]["sValues"][0] == "ev_e_0018_1" and \
        ms[26]["operands"]["sValues"][0] == "ev_e_0026" and ms[33]["label"], "Figaro castle changed"
    assert ms[3]["operands"]["iValues"][:3] == [23, 0, 9] and ms[13]["operands"]["iValues"][0] == 9 and \
        ms[15]["label"] and ms[16]["mnemonic"] == "PlayBGM" and ms[16]["operands"]["iValues"][0] == 8, \
        "Figaro castle's music changed"
    assert ms[74]["mnemonic"] == "SetFlag" and (ms[74]["operands"]["sValues"][0], ms[74]["operands"]["iValues"][0]) == CASTLE_EAST, \
        "Figaro castle's map point changed"
    wc_jump(sc, 3, 15, "wc_castle_bgm")       # on at 16: the castle's theme
    wc_jump(sc, 21, 32, "wc_no_guards")       # on to the next independent group at index 33
    S.hook(sc, 72, "wc_no_story", [           # no Kefka/Edgar story triggers after the throne check
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        flag(WC_FLAGS, FIGARO_CASTLE_SEEN),   # vanilla's [74] names the castle on the map: castle_map_points does
        S.op("Jump", i=[92]),
    ])
    return sc


def castle_map_points(moved, found=None):
    """Which Figaro Castle the map menu names, set on every load of a world map. Vanilla keeps one pair of flags for both
    worlds (CASTLE_EAST, CASTLE_WEST): its trips and its surfacing move the name, and the collapse scene clears it. A WC
    game has two castles, one in each world, goes back and forth and never plays the collapse, so one world's trip named the
    other world's castle on the wrong side of the desert. Here: the side this world's own castle is on (`moved`), once the
    party has been there; under the sand (`found` clear) neither."""
    ops = [
        if_flag(*CASTLE_EAST, 1, "@castle_seen"),        # the game's own scenes named it (or an older save)
        if_flag(*CASTLE_WEST, 0, "@castle_seen_end"),
        S.label("castle_seen"),
        flag(WC_FLAGS, FIGARO_CASTLE_SEEN),
        S.label("castle_seen_end"),
        reset(*CASTLE_EAST),
        reset(*CASTLE_WEST),
    ]
    if found:
        ops += [if_flag(*found, 0, "@castle_end"), reset(*CASTLE_CAVE)]
    return ops + [
        if_flag(WC_FLAGS, FIGARO_CASTLE_SEEN, 0, "@castle_end"),
        if_flag(*moved, 1, "@castle_west"),
        flag(*CASTLE_EAST),
        S.op("Jump", i=["@castle_end"]),
        S.label("castle_west"),
        flag(*CASTLE_WEST),
        S.label("castle_end"),
    ]


def figaro_throne_map():
    """Figaro Castle's throne room in the WoB (sc_map_20051_13): Edgar's scene (ev_e_0029, the
    figaro_castle_wob check) while the check is open (vanilla: between Kefka's visit and the fire)."""
    sc = S.load("sc_map_20051_13")
    ms = sc["Mnemonics"]
    assert ms[5]["operands"]["iValues"][:3] == [14, 0, 13] and ms[12]["operands"]["sValues"][0] == "ev_e_0029", "throne changed"
    S.hook(sc, 5, "wc_throne", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["figaro_castle_wob"], 1, 13),
        S.op("SetEntities", s=["ev_e_0029"]),
        S.op("Jump", i=[13]),
    ])
    return sc


def figaro_throne_wor_map():
    """Figaro Castle's throne room in the WoR (sc_map_20371_13): the throne check's layer
    (ev_e_0029, written by build()) while the check is open, once the Tentacles are beaten.
    In WC's SNES game the castle's inside doors stay blocked in the WoR until then (event/
    airship.py set_wor_bits, BLOCK_INSIDE_DOORS_FIGARO_CASTLE); the PR's WoR castle is always
    open, so the Figaro Castle Engine check's done flag stands in for those doors."""
    sc = S.load("sc_map_20371_13")
    ms = sc["Mnemonics"]
    assert [m["mnemonic"] for m in ms] == ["Nop", "PlayBGM", "Exit"], "WoR throne changed"
    S.hook(sc, 1, "wc_throne", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["figaro_castle_wob"], 1, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["figaro_castle_wor"], 0, "@vanilla"),
        S.op("SetEntities", s=["ev_e_0029"]),
    ])
    return sc


def wor_throne_files(out_root):
    """The WoR throne room's copy of the throne check's layer, registered with the room's copy of
    sc_e_0029 (figaro_castle_wob writes it) in the castle's package."""
    import wc_npcs
    layer = wc_npcs.wor_throne_layer(S.load_path(os.path.join(P.VANILLA, *wc_npcs.WOB_THRONE.split("/"))))
    dest = os.path.join(out_root, *wc_npcs.WOR_THRONE.split("/"))
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    with open(dest, "w", encoding="utf-8") as f:
        json.dump(layer, f, ensure_ascii=False, separators=(",", ":"))
    group, folder, room = WOR_THRONE_ROOM
    S.list_in_map(out_root, group, folder, room, ["sc_e_0029"], entities=["ev_e_0029"])
    return [wc_npcs.WOR_THRONE, f"{group}/Assets/GameAssets/Serial/Res/Map/{folder}/package.json"]


# Leo's grave layer's man and boy (ev_e_0552_2: entities 174, 175), whom the burning house's crowd
# (ev_e_0523: entities 151, 149, the same NPCs and scripts) duplicates while that check is open
def thamasa_burning_map():
    """Thamasa skips the exterior fire scene. The town is as WC's start leaves it
    (event/burning_house.py: DEFEATED_KEFKA_THAMASA,
    LEO_BURIED_THAMASA, FINISHED_THAMASA_KEFKA and THAMASA_CITIZENS set): Leo's grave with his
    sword and the three townsfolk (SNES map 340's (18,21), (41,24), (30,29)), which is vanilla's
    layer after his burial (ev_e_0552_2 + reo_sword, on ScenarioFlag2 26), without the path's
    blocker before it (ev_e_0552_1); and not the townsfolk vanilla places after Terra's "Father?"
    at Zozo (ev_e_0413 on ScenarioFlag1 203: its man and boy are ev_e_0552_2's). Neither flag is
    set: 203 also arms Blackjack and Narshe scenes (sc_Map_20171_2 ev_e_0414, Map_20011_11), 26 is
    the Blackjack's breakdown among its 22 tests."""
    sc = S.load("sc_Map_20270")
    ms = sc["Mnemonics"]
    assert ms[50]["operands"]["iValues"][:3] == [16, 0, 54] and ms[52]["operands"]["sValues"][0] == "ev_e_0523", "Thamasa changed"
    assert ms[29]["operands"]["iValues"][:3] == [203, 0, 37] and ms[29]["operands"]["sValues"][0] == "ScenarioFlag1" and \
        ms[31]["operands"]["sValues"][0] == "ev_e_0413" and ms[37]["label"], "Thamasa's townsfolk changed"
    assert ms[72]["operands"]["iValues"][:3] == [26, 1, 75] and ms[73]["operands"]["sValues"][0] == "ev_e_0552_1" and \
        ms[75]["label"] and ms[76]["operands"]["sValues"][0] == "ev_e_0552_2" and \
        ms[77]["mnemonic"] == "Call" and ms[77]["operands"]["iValues"][0] == 167, "Leo's grave changed"
    wc_jump(sc, 50, 54, "wc_no_exterior_fire")
    wc_jump(sc, 29, 37, "wc_townsfolk")          # not ev_e_0413
    wc_jump(sc, 72, 75, "wc_leo_grave")          # ev_e_0552_2, not the blocker
    return sc


def thamasa_inn():
    """Thamasa's inn (WC event/burning_house.py). WC's start sets MET_STRAGO_RELM (SNES 0x8D), so
    the SNES innkeeper (map 346, CB/D73F, the one inn of both worlds) asks 1 gil, not a stranger's
    1500; with -cg, until Strago is recruited, WC's own stranger price instead (dialog 1936:
    100000000 GP, more than anyone can hold: "You don't have enough money"), the SNES inn being
    where WC's burning house starts (sleep, wake to the fire at CB/DCC7).
    The PR keys its WoB innkeeper to ScenarioFlag2 15 (Strago met): before it the stranger's
    (ev_e_0413: sc_e_0429, product group 114 = 1500 gil), after the fire the town's (ev_e_0540:
    sc_sty_20271_4, group 115 = 1 gil). 15 can't be a start flag (on its way it routes the inn to
    the fire's night, ev_e_0521): in a WC game the room takes the after-fire inn. The WoR's inn
    (sc_sty_20461_4, group 127 = 1 gil) is 1 gil already. Until the check clears, both require
    Strago in a gated seed and start the fire after a paid stay."""
    out = []
    sc = S.load("sc_map_20271_4")
    ms = sc["Mnemonics"]
    assert ms[17]["operands"]["iValues"][:3] == [15, 1, 21] and ms[19]["operands"]["sValues"][0] == "ev_e_0413" and \
        ms[30]["operands"]["sValues"][0] == "ev_e_0540", "Thamasa's inn changed"
    S.hook(sc, 17, "wc_thamasa_inn", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SetEntities", s=["ev_e_0540"]),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_map_20271_4")))
    for name, group in THAMASA_INNS:
        sc = S.load(name)
        ms = sc["Mnemonics"]
        assert ms[1]["mnemonic"] == "SetGilTag" and ms[1]["operands"]["iValues"][0] == group and \
            ms[7]["mnemonic"] == "RemoveGil" and ms[7]["operands"]["iValues"][0] == group, f"{name}: the inn changed"
        S.hook(sc, 1, "wc_stranger", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            if_flag(WC_FLAGS, CHECK_FLAGS["burning_house"], 1, "@vanilla"),
        ] + gate("burning_house", "@stranger") + [
            S.op("Jump", i=["@vanilla"]),
            S.label("stranger"),
            S.op("Msg", s=["WC_THAMASA_INN"]),
            S.op("Select", s=list(THAMASA_STRANGER_CHOICES)),
            selection(0, "@pay"),
            S.op("Exit"),
            S.label("pay"),
            S.op("Msg", s=[NOT_ENOUGH_GIL]),
            S.op("Exit"),
        ])
        assert ms[20]["mnemonic"] == "RemoveCondition" and ms[22]["mnemonic"] == "FadeIn", f"{name}: the wake-up changed"
        # the night of the fire: the leader walks over to the beds and the screen goes dark; nobody lies down (CB/D73F on)
        assert ms[13]["mnemonic"] == "Call" and ms[ms[13]["operands"]["iValues"][0]]["label"] == "sleep_0001", f"{name}: the beds changed"
        S.hook(sc, 13, "wc_no_beds", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            if_flag(WC_FLAGS, CHECK_FLAGS["burning_house"], 1, "@vanilla"),
            S.op("Jump", i=[13]),
        ])
        S.hook(sc, 21, "wc_burning_house", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            if_flag(WC_FLAGS, CHECK_FLAGS["burning_house"], 1, "@vanilla"),
            flag("ScenarioFlag2", 17),
            S.op("ChangeMap", i=[412, 1]),  # SNES 351 (4,11), PR's corresponding front-door PointIn
            S.op("Exit"),
        ])
        out.append((sc, S.path(name)))
    return out


# the PR's Thamasa inns: (innkeeper script, product group = the price; groups 115 and 127: 1 gil)
THAMASA_INNS = (("sc_sty_20271_4", 115), ("sc_sty_20461_4", 127))
THAMASA_STRANGER_CHOICES = ("E0429_00_184_c_01", "E0429_00_184_c_02")   # the stranger's (Pay.) / (Don't pay.)
BURNING_HOUSE_WAKE_SCRIPT = "sc_wc_burning_house_wake"
BURNING_HOUSE_WAKE_POINT = 2
THAMASA_INN_MAPS = (184, 309)  # WoB and WoR copies of SNES map 346


def burning_house_wake_files(out_root):
    """The return from the fire wakes the party by the inn beds in either world."""
    morning = S.load("sc_e_0539_3")
    assert [op["mnemonic"] for op in morning["Mnemonics"][65:73]] == [
        "SetFlag", "ResetFlag", "RecoveryHP", "RecoveryMP", "RemoveCondition", "ShowMapTitle", "AutoSave", "Exit",
    ], "Thamasa's post-fire recovery changed"
    wake = S.load("sc_map_20461_4")
    wake.update(Name=BURNING_HOUSE_WAKE_SCRIPT, Mnemonics=[], Segments=[])
    # as WC's wake_up: the party lies in the beds for two seconds after the fade in, then gathers round the leader (the same
    # steps as the inn's own morning, GATHER_AFTER_INN)
    beds = ((15, 14), (11, 14), (15, 18), (11, 18))
    party = tuple(-1001 - k for k in range(4))
    up = lambda k: [S.op("Move", i=[3 if k % 2 == 0 else 1, 1, 2], s=["WalkL" if k % 2 == 0 else "WalkR"], kind=2),
                    S.op("Lerp", i=[13, 16], s=["Default" if k < 2 else "WalkB"], r=[0.4], kind=2),
                    S.op("Hide", kind=2) if k else S.op("LookAt", i=[2], kind=2)]
    S.append(wake, "Main", [S.op("Call", i=["@wc_beds"])] + S.copy_ops(morning, 67, 70) + [
        fade_in(), S.op("Wait", r=[2]), S.op("Call", i=["@wc_up"])] + S.copy_ops(morning, 70, 73)
        + puppets("wc_beds", party, lambda k: [S.op("SetPos", i=list(beds[k]), s=["Default"], kind=2)])
        + puppets("wc_up", party, up))

    out = []
    for name, _ in THAMASA_INNS:
        room_path = os.path.dirname(S.rel(name))
        group, folder, room = room_path.split("/")[0], *room_path.split("/")[-2:]
        rel = room_path + "/entity_default.json"
        doc = S.load_path(os.path.join(P.VANILLA, rel))
        objects = [o for layer in doc["layers"] for o in layer.get("objects", [])]
        layer, point_in = next((layer, o) for layer in doc["layers"] for o in layer.get("objects", [])
                               if o["name"] == "PointIn")
        point_in = copy.deepcopy(point_in)
        point_in.update(id=max(o["id"] for o in objects) + 1, x=13 * 16, y=16 * 16)
        for prop in point_in["properties"]:
            if prop["name"] == "object_id":
                prop["value"] = BURNING_HOUSE_WAKE_POINT
            elif prop["name"] == "direction":
                prop["value"] = 3  # down, as in the SNES wake-up
            elif prop["name"] == "entity_id":
                prop["value"] = 0
        layer["objects"].append(point_in)
        wake_rel = f"{room_path}/{BURNING_HOUSE_WAKE_SCRIPT}.json"
        for path, payload in ((rel, doc), (wake_rel, wake)):
            dest = os.path.join(out_root, path)
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            with open(dest, "w", encoding="utf-8") as f:
                json.dump(payload, f, ensure_ascii=False, separators=(",", ":"))
        S.list_in_map(out_root, group, folder, room, [BURNING_HOUSE_WAKE_SCRIPT])
        out += [rel, wake_rel, f"{room_path.rsplit('/', 1)[0]}/package.json"]
    return out


def esper_mountain_map():
    """The WoB's world map (sc_Map_10010): Esper Mountain's entrance open (vanilla: after
    ScenarioFlag2 19, which also turns Thamasa to after the fire).  Build on the Lethe River's
    one-time Blackjack repair: both changes target this same map script."""
    sc = wob_world_map()
    ms = sc["Mnemonics"]
    assert ms[90]["operands"]["iValues"][:3] == [19, 1, 93] and ms[91]["operands"]["sValues"][0] == "ev_e_0539", "world map changed"
    wc_jump(sc, 90, 93)
    return sc


def wor_figaro_stuck_map():
    """The WoR's world map (sc_map_10020): Figaro Castle placed even while it's stuck in the sand
    (ScenarioFlag2 169). The castle's trip in the WoR (sc_e_0674) gets stuck once "after the
    Falcon" (ScenarioFlag2 97) is on, which a WC game sets on every WoR visit, so every WoR trip
    ends stuck; the castle's gate (sc_e_0674_0) still lets the party out, onto a world map
    without the castle (the report 2026-12-02: "exiting figaro castle from the kohlingen side
    ... couldn't go back into the castle"). Placed, its doors take the party back in, where the
    trip asks vanilla's restart (sc_e_1067_2).

    The map menu's Figaro Castle: castle_map_points (80: out of the sand, 81: at Kohlingen)."""
    sc = S.load("sc_map_10020")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Branch" and ms[47]["operands"]["iValues"][:3] == [80, 0, 55] and \
        ms[51]["operands"]["iValues"][:3] == [81, 1, 53], "WoR world map's start or castle changed"
    S.hook(sc, 1, "wc_castle_points", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + castle_map_points(moved=("ScenarioFlag2", 81), found=("ScenarioFlag2", 80)) + [
        S.op("Jump", i=["@vanilla"]),
    ])
    assert ms[48]["operands"]["iValues"][:3] == [169, 1, 55] and ms[49]["operands"]["sValues"][0] == "ev_e_0674", \
        "WoR world map's castle changed"
    skip_at(sc, 48, "wc_stuck_castle")
    # The Kohlingen side (position_figaro, ms[79]): vanilla moves the doors (154, 155) and the
    # chocobo blockers (180, 181) onto the same two cells. Headless (wc-report-1203
    # fc_kohlingen_wor, GateProbe): the blockers stand there as live colliders (FieldColliderEntity)
    # and stop the party a cell short of the doors (the game's own move test calls the cells free);
    # the WoB's Kohlingen-side gate has no collider at its doors and takes the party in. WC's
    # placement: the castle and its doors as vanilla, the blockers hidden.
    assert ms[54]["mnemonic"] == "Call" and ms[54]["operands"]["iValues"][0] == 79 and \
        [ms[i]["operands"]["iValues"][:2] for i in (80, 81, 82, 83, 84)] == \
        [[0, 156], [1, 154], [2, 155], [3, 180], [4, 181]], "WoR castle placement changed"
    cells = [ms[i]["operands"]["iValues"][:2] for i in (88, 91, 94, 97, 100)]
    assert cells == [[53, 58], [52, 58], [53, 58], [52, 58], [53, 58]], f"WoR castle cells changed: {cells}"
    # the Figaro side keeps the blockers where ev_e_0674 puts them: on its doors (81/82, 85) too
    assert ms[50]["mnemonic"] == "Call" and ms[50]["operands"]["iValues"][0] == 72, "WoR castle default changed"
    S.hook(sc, 50, "wc_figaro_blockers", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_hide_blockers"]),
        S.op("Jump", i=["@vanilla"]),
    ] + puppets("wc_hide_blockers", (180, 181), lambda k: [S.op("Hide", kind=2)]))
    S.hook(sc, 54, "wc_figaro_layer", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_position_figaro"]),
        S.op("Jump", i=[54]),
    ] + puppets("wc_position_figaro", (156, 154, 155, 180, 181),
                lambda k: [S.op("SetPos", i=[53, 58, 0], s=["figaro8"], kind=2)] if k == 0
                else [S.op("SetPos", i=cells[k] + [0], kind=2)] if k < 3
                else [S.op("Hide", kind=2)]))
    return sc


def kt_skip():
    """WC's "Unlock KT Skip" objective result (event/kefka_tower.py's landing menu): after the
    three parties are picked for Kefka's Tower (sc_e_0966_3_1, before the landing), a WC game
    whose KT skip objective is complete (and whose final Kefka is open: WC:kt_skip) may go straight
    to Kefka's room (sc_e_1002_1, map 571; the final room works out who's there itself). Also
    no forced Celes lead in a WC game (she may not be recruited)."""
    sc = S.load("sc_e_0966_3_1")
    ms = sc["Mnemonics"]
    assert ms[6]["mnemonic"] == "OrganizePartySlot" and ms[7]["operands"]["sValues"][0].startswith("パーティ編成") \
        and ms[11]["operands"]["sValues"][0] == "sc_e_0966_3", "KT formation changed"
    skip_at(sc, 6)
    # Not the stairway's scene itself (sc_e_1002): vanilla plays it with the three parties on the
    # switches, and its puppets move those parties' leaders (entities 1-3); arriving by ChangeMap
    # there's one party, and the scene waited on the others forever (the report 2026-12-02: "got
    # skip in my run ... it hard locked"). Its state (ScenarioVariable, ScenarioFlag2 245), then
    # Kefka's room as its ChangeMap makes it (map 571 point 1, sc_e_1002_1).
    f = [f for f in S.all_paths("sc_e_1002") if "Map_30871_28" in f]
    assert len(f) == 1, "final stairway not found"
    stairway = S.load_path(f[0])
    sm = stairway["Mnemonics"]
    assert [sm[i]["mnemonic"] for i in (3, 4, 17)] == ["Calc", "SetFlag", "ChangeMap"] \
        and sm[4]["operands"]["iValues"][0] == 245 and sm[17]["operands"]["iValues"][:2] == [571, 1] \
        and sm[17]["operands"]["sValues"][0] == "sc_e_1002_1", "final stairway changed"
    stairway_state = S.copy_ops(stairway, 3, 5)
    S.hook(sc, 11, "wc_kt_skip", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:kt_skip"]),
        if_flag(WC_FLAGS, SCRATCH, 0, "@vanilla"),
        S.op("FadeIn", i=[0, 0, 0, 255], r=[0.7]),
        S.op("Msg", s=["WC_KT_ASK"]),
        S.op("Select", s=["WC_KT_YES", "WC_KT_NO"]),
        selection(1, "@climb"),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
    ] + stairway_state + [
        S.op("StopBGM", i=[0]),
        S.op("ChangeMap", i=[571, 1, 0, 0, 0], s=["sc_e_1002_1"]),
        S.op("Exit"),
        S.label("climb"),
        S.op("FadeOut", i=[0, 0, 0, 255], r=[0.7]),
        S.op("Jump", i=["@vanilla"]),
    ])
    return sc


def final_kefka():
    """WC's "Unlock Final Kefka" objective result (event/kefka_tower.py: the final switches send
    the party back until it's complete): the stairway into Kefka's room (sc_e_1002 in map 570,
    ChangeMap 571) only once WC:final_kefka finds the objective complete (or the seed has none)."""
    f = [f for f in S.all_paths("sc_e_1002") if "Map_30871_28" in f]
    assert len(f) == 1, "final stairway not found"
    sc = S.load_path(f[0])
    ms = sc["Mnemonics"]
    assert ms[17]["mnemonic"] == "ChangeMap" and ms[17]["operands"]["iValues"][0] == 571, "final stairway changed"
    S.hook(sc, 1, "wc_final", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:final_kefka"]),
        if_flag(WC_FLAGS, SCRATCH, 1, "@vanilla"),
        S.op("Msg", s=["WC_REWARD"]),
        S.op("Exit"),
    ])
    return [(sc, f[0])]


def final_scene():
    """Kefka's room (WC event/kefka_tower.py kefka_scene_mod: "ultimate power, each party member's
    joy", "wor attack and pillar scenes", "its over kefka, terra mobliz scene"): SNES WC keeps
    Kefka's appearance, then goes straight to the final lineup and battle. In a WC game:
      * sc_e_1002_1 (map 571): the arrival and Kefka's appearance (barrier, Kefka, the camera) as
        vanilla; then no talk and no attack on the party: on to the who's-here flags
        (ScenarioFlag3 48-59, which sc_e_1002_5, sc_e_1004 and the ending read; their lines are
        spoken, so the story rule skips them), then the scene's own fade-out and the parties'
        hiding, and the map reloads at sc_e_1002_5 (vanilla's return from the second World of
        Ruin shot). No Light of Judgment on the world map (sc_e_1002_2, sc_e_1002_4) and no
        second talk (sc_e_1002_3);
      * sc_e_1002_5: the final lineup whether or not Mobliz's Phunbaba was beaten (ScenarioFlag2
        100): no children calling Terra in from Mobliz (sc_e_1003*), as SNES WC."""
    sc = S.load("sc_e_1002_1")
    ms = sc["Mnemonics"]
    key = lambda i: ms[i]["operands"]["sValues"][0]
    assert ms[36]["mnemonic"] == "Call" and ms[36]["operands"]["iValues"][0] == 445 \
        and ms[37]["mnemonic"] == "Msg" and key(37) == "E1002_00_571_a_03" and key(38) == "E1002_00_571_a_04" \
        and ms[83]["mnemonic"] == "Call" and ms[84]["mnemonic"] == "ChangePartySlot" \
        and ms[85]["mnemonic"] == "BranchByCharacter" and ms[91]["operands"]["iValues"][0] == 48 \
        and ms[201]["operands"]["iValues"][0] == 59 and ms[204]["mnemonic"] == "ChangePartySlot" \
        and ms[205]["mnemonic"] == "Call" and ms[205]["operands"]["iValues"][0] == 698 \
        and ms[241]["mnemonic"] == "FadeOut" and ms[243]["operands"]["iValues"][0] == 790 \
        and ms[250]["mnemonic"] == "ChangeMap" and ms[250]["operands"]["iValues"][0] == 2 \
        and key(250) == "sc_e_1002_2", "Kefka's room changed"
    # the flag runs set ScenarioFlag3 48-59 by who's in the three parties (a line each)
    assert sorted(m["operands"]["iValues"][0] for m in ms[84:204] if m["mnemonic"] == "SetFlag") == list(range(48, 60)), \
        "Kefka's room's who's-here flags changed"
    wc_jump(sc, 38, 83, "wc_no_talk")            # on at 84 (a_03 before it is a WC-removed line)
    wc_jump(sc, 205, 240, "wc_no_attack")         # on at 241: fade out, the parties hidden
    S.hook(sc, 250, "wc_to_lineup", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("ChangeMap", i=[571, 1, 0, 0, 1], s=["sc_e_1002_5"]),
        S.op("Exit"),
    ])
    lineup = S.load("sc_e_1002_5")
    lm = lineup["Mnemonics"]
    assert lm[52]["mnemonic"] == "Msg" and lm[52]["operands"]["sValues"][0] == "E1002_00_571_a_34" \
        and lm[53]["mnemonic"] == "Branch" and lm[53]["operands"]["iValues"][:3] == [100, 1, 63] \
        and lm[63]["label"] and lm[64]["mnemonic"] == "SysCall" and lm[65]["operands"]["sValues"][0] == "sc_e_1004" \
        and lm[62]["operands"]["sValues"][0] == "sc_e_1003", "the final lineup changed"
    wc_jump(lineup, 53, 63, "wc_no_mobliz")       # on at 64: the lineup, then sc_e_1004
    return [(sc, S.path("sc_e_1002_1")), (lineup, S.path("sc_e_1002_5"))]


def auction_houses(name):
    """The vanilla files of an auction script: the PR has a copy for each world's Jidoor (maps 111 and 288; both sell both
    espers). Until 2026-12-26 only the first was changed, so the World of Ruin's house was closed for good (its vanilla
    start asks for ScenarioFlag1 203) and never sold the seed's rewards; SNES WC changes both worlds' sales."""
    files = S.all_paths(name)
    rooms = sorted(os.path.basename(os.path.dirname(f)) for f in files)
    assert rooms == ["Map_20151_6", "Map_20431_6"], f"{name}: {rooms}"
    return files


def auction(f, name, announce, se, got, item, n, check):
    """Jidoor's auction (WC event/auction_house.py): the sale of an esper (`name`, one world's copy `f`)
    announces and gives the seed's n-th reward instead (the vanilla bidding and prices)."""
    sc = S.load_path(f)
    ms = sc["Mnemonics"]
    key = ms[announce]["operands"]["sValues"][0]
    assert ms[announce]["mnemonic"] == "Msg" and key.endswith("_00_111_a_01") and ms[se]["mnemonic"] == "PlaySE" \
        and ms[got]["mnemonic"] == "Msg" and ms[item]["mnemonic"] == "GetItem", f"{name} changed"
    S.hook(sc, announce, "wc_announce", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=[f"WC:announce auction_house {n} {key}"]),
        S.op("Jump", i=["@vanilla"]),
    ])
    S.hook(sc, se, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + give("auction_house", n=n, check=check) + [S.op("Jump", i=[got])])
    skip_at(sc, item)
    return sc


def auction_golem():
    """The Golem's sale (sc_e_0422: the auction's start, its random pick, the Golem): WC's reward2.
    At the start, WC's -adeh hint: the greeting every sale opens with (E0422_99_111_a_01) says
    whether an esper is still for sale."""
    return [(golem_sale(f), f) for f in auction_houses("sc_e_0422")]


def golem_sale(f):
    sc = auction(f, "sc_e_0422", 37, 84, 85, 89, n=1, check="auction_2")
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "Branch" and ms[2]["operands"]["iValues"][0] == 203, "auction start changed"
    # WC's -anca (no talking chocobo / 1/1200 airship sales): the random pick (map-local 2) draws
    # from one fewer and the last value becomes the next sale's: WoB 1-4 (4 -> 5, the Cure Ring;
    # the Talkobo is 4), WoR 1-5 (5 -> 6, the imp robot; the airship is 5). The same odds as WC's
    # re-roll, without a loop
    for at, count, sale in ((8, 5, 4), (15, 6, 5)):
        assert ms[at]["mnemonic"] == "SetRandomValue" and ms[at]["operands"]["iValues"][:2] == [2, count], "auction picks changed"
        S.hook(sc, at, f"wc_anca_{at}", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            S.op("SysCall", s=["WC:hasflag -anca"]),
            if_flag(WC_FLAGS, SCRATCH, 0, "@vanilla"),
            S.op("SetRandomValue", i=[2, count - 1], s=["MapLocalVariable"]),
            S.op("Branch", i=[2, sale, "@last"], s=["MapLocalVariable", EQ, "imm"]),
            S.op("Jump", i=[at]),
            S.label("last"),
            S.op("Calc", i=[2, count], s=["MapLocalVariable", "←", "imm"]),
            S.op("Jump", i=[at]),
        ])
    S.hook(sc, 2, "wc_hint", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=[f"WC:auction_hint E0422_99_111_a_01 {CHECK_FLAGS['auction_1']} {CHECK_FLAGS['auction_2']}"]),
        # WC's requirements_mod removes the post-Magitek-Factory/Cranes prerequisite.
        # ScenarioFlag1 203 is normally unset in a WC game, so returning to the vanilla
        # branch above sends every visit straight to "This auction is now closed."
        # Continue with the map-local one-sale-per-visit check instead.
        S.op("Jump", i=[2]),                 # resume at original instruction 3 (Jump targets run after their label)
    ])
    return sc


def auction_zona_seeker():
    """The Zona Seeker's sale (sc_e_0423): WC's reward1."""
    return [(auction(f, "sc_e_0423", 14, 77, 78, 82, n=0, check="auction_1"), f) for f in auction_houses("sc_e_0423")]


# the 8 dragons in WC's reward order: (check, PR "defeated" flag, ScenarioFlag2)
DRAGONS = [("narshe_dragon", 138), ("mt_zozo_dragon", 108), ("opera_house_dragon", 178), ("kefka_tower_dragon_g", 225),
           ("kefka_tower_dragon_s", 220), ("ancient_castle_dragon", 175), ("phoenix_cave_dragon", 148),
           ("fanatics_tower_dragon", 166)]


def dragons():
    """WC's 8 dragons (event/eight_dragons.py): every dragon's scene ends in the countdown
    (sc_e_0975, a copy in each dragon's map), which first gives the seed's reward of each dragon
    defeated (its flag) and not yet rewarded, instead of the countdown (and the Crusader after
    the eighth: WC has neither)."""
    out = []
    for f in S.all_paths("sc_e_0975"):
        sc = S.load_path(f)
        ms = sc["Mnemonics"]
        flags = [ms[i]["operands"]["iValues"][0] for i in range(2, 31, 4)]
        assert sorted(flags) == sorted(fl for _, fl in DRAGONS) and ms[2]["mnemonic"] == "Branch", f"{f}: countdown changed"
        ops = [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla")]
        for i, (check, fl) in enumerate(DRAGONS):
            ops += [
                if_flag("ScenarioFlag2", fl, 0, f"@d{i}"),
                if_flag(WC_FLAGS, CHECK_FLAGS[check], 1, f"@d{i}"),
            ] + give("eight_dragons", n=i, check=check, se=False) + [S.label(f"d{i}")]
        # WC drops the countdown and the Crusader after the eighth (memory/free.py 0xc1f9f-0xc2047)
        ops.append(S.op("Exit"))
        S.hook(sc, 2, "wc_dragons", ops)
        out.append((sc, f))
    return out


def ebots_rock_start(name):
    sc = S.load(name)
    gate_at(sc, 1, "ebots_rock")
    return sc


def ebots_rock_fight_a():
    """Ebot's Rock (WC event/ebots_rock.py, gate Strago; map 540): Hidon only with the gate met
    (two versions of the fight)."""
    return ebots_rock_start("sc_e_0950")


def ebots_rock_fight_b():
    return ebots_rock_start("sc_e_0952")


EBOTS_WORLD_POINT = 32   # WoR (249, 224): SNES WC's world map tile after an esper/item reward


def ebots_rock_a():
    """After Hidon, first version (sc_e_0950_1, Strago cheering): the seed's reward first."""
    sc = S.load("sc_e_0950_1")
    ms = sc["Mnemonics"]
    assert ms[6]["operands"]["sValues"][0] == "E0950_00_540_a_01", "Ebot's Rock a changed"
    assert ms[11]["operands"]["sValues"][0] == "sc_e_0950_2" and ms[10]["mnemonic"] == "FadeOut", "after Hidon changed"
    # the reward instead of Strago's cheering (WC: "strago celebrating after hidon defeated"), on
    # at the fade out (10)
    reward_at(sc, 6, "ebots_rock", then=10)
    # then none of the Thamasa scenes vanilla chains after it (sc_e_0950_2-5: Gungho hurt, the
    # dinner's story, Relm looking for Strago; no flags): straight to their end in Strago's house
    # (sc_e_0950_6, map 310: ScenarioFlag2 205, the Falcon outside Thamasa, the save). That is
    # SNES WC's way for a character reward only: with an esper or item it sets the after-Hidon
    # bits (CB/73E1, PR: 205) and loads the WoR world map at 249,224 (point 32), the Falcon left
    # where it was (event/ebots_rock.py esper_item_mod; before 0.6.44 every reward went to
    # Strago's house, issue 10)
    S.hook(sc, 11, "wc_no_scene", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, PICK_PARTY, 0, "@wc_world"),       # give(): 1 = a character joined
        S.op("ChangeMap", i=[310, 1, 0, 0, 1], s=["sc_e_0950_6"]),
        S.op("Exit"),
        S.label("wc_world"),
        flag("ScenarioFlag2", 205),
        S.op("RemoveTelepoCache"),
        S.op("ChangeMap", i=[WOR_MAP, EBOTS_WORLD_POINT, 0, 0, 0, 0]),
        S.op("Exit"),
    ])
    return sc


def ebots_rock_b():
    """After Hidon, second version (sc_e_0952_1): the seed's reward before its done flag (ScenarioFlag2 207)."""
    sc = S.load("sc_e_0952_1")
    ms = sc["Mnemonics"]
    assert ms[3]["mnemonic"] == "SetFlag" and ms[3]["operands"]["iValues"][0] == 207, "Ebot's Rock b changed"
    reward_at(sc, 3, "ebots_rock", then="keep")
    return sc


def ebots_rock_evening():
    """After Hidon, the bedroom card on the way to the dinner (sc_e_0950_3: the room fades in,
    "That evening...", out to sc_e_0950_4). WC cuts the bedroom scene and "that evening" (its
    event/ebots_rock.py: straight to the dinner table, the party in Strago's place); its
    narration was the one story line a WC game still showed in a check's scenes (the text
    audit, 2026-11-11). In a WC game: from the tint straight to the dinner, on black."""
    sc = S.load("sc_e_0950_3")
    ms = sc["Mnemonics"]
    assert ms[4]["mnemonic"] == "FadeIn" and ms[6]["operands"]["sValues"][0] == "E0950_02_305_a_01"         and ms[9]["mnemonic"] == "ChangeMap" and ms[9]["operands"]["sValues"][0] == "sc_e_0950_4", "Ebot's Rock evening changed"
    S.hook(sc, 4, "wc_no_evening", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[8]),                                   # on at 9: the dinner
    ])
    return sc


EBOTS_CORAL = 22         # the coral that fills the chest


def ebots_rock_chest():
    """The coral chest (sc_e_0943, map 540). With 22 coral found (ScenarioVariable 7), vanilla
    lets the party through only with Strago in the party, the first time (ScenarioFlag2 206 not
    set); without him it eats every coral, resets the count and says it wasn't enough. WC
    (event/ebots_rock.py chest_mod) asks for its gate instead: Strago recruited with -cg, else
    nobody. The PR's chest kept the party check, so a WC party without Strago in it could not
    get past with plenty of coral (the user, 2026-12-17: 32 coral). In a WC game: the gate met,
    the chest is stuffed (on at 15); not met, it pushes the party back and keeps the coral (on
    at 44) instead of eating it. Read the Coral inventory after the player agrees to feed the
    chest so a stale cave counter cannot turn a full offering into a partial one."""
    sc = S.load("sc_e_0943")
    ms = sc["Mnemonics"]
    assert ms[10]["mnemonic"] == "Branch" and ms[10]["operands"]["iValues"][:3] == [7, 0, 33] and \
        ms[11]["operands"]["iValues"][:3] == [7, 22, 36] and ms[12]["operands"]["iValues"][:3] == [206, 1, 15] and \
        ms[14]["mnemonic"] == "BranchByCharacter" and ms[14]["operands"]["iValues"][:4] == [8, 1, 0, 36] and \
        ms[29]["mnemonic"] == "RemoveItem" and ms[29]["operands"]["iValues"][0] == 47 and \
        ms[17]["operands"]["sValues"][0] == "E0943_00_540_a_07" and ms[44]["label"] and \
        ms[45]["mnemonic"] == "Call" and ms[45]["operands"]["iValues"][0] == 138, "coral chest changed"
    S.hook(sc, 10, "wc_coral_count", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", i=[47, 7], s=["WC:ebots_rock_coral_count"]),  # Coral content id, scenario counter
    ])
    S.hook(sc, 14, "wc_coral_gate", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gate("ebots_rock", "@closed") + [
        S.op("Jump", i=[14]),                                 # stuffed (on at 15)
        S.label("closed"),
        S.op("Jump", i=[43]),                                 # pushed back, coral kept (on at 44)
    ])
    # WC's short talk (chest_mod): one question, no scolding, and a full chest shuts and goes without a word
    assert ms[8]["mnemonic"] == "Select" and ms[6]["operands"]["sValues"][0] == "E0943_00_540_a_02" and \
        ms[25]["operands"]["iValues"][0] == 109 and ms[27]["operands"]["iValues"][0] == 117 and \
        ms[37]["operands"]["sValues"][0] == "E0943_00_540_a_06" and ms[43]["operands"]["sValues"][0] == "E0943_00_540_a_03", \
        "coral chest's talk changed"
    S.hook(sc, 6, "wc_coral_ask", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Msg", s=["WC_CORAL_ASK"]),
        S.op("Select", s=["WC_CORAL_YES", "WC_CORAL_NO"]),
        S.op("Jump", i=[8]),
    ])
    S.hook(sc, 17, "wc_coral_stuffed", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=[102]),                                # the lid shuts
        S.op("Call", i=[109]),                                # a hop back, and it is gone
        S.op("Jump", i=[26]),
    ])
    S.hook(sc, 37, "wc_coral_more", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Msg", s=["WC_CORAL_MORE"]),
        S.op("Jump", i=[38]),
    ])
    skip_at(sc, 43, "wc_coral_no_scolding")
    return sc


def ebots_rock_teleporters():
    """The cave's teleporters (sc_e_0947, a copy in each of its three rooms) pick one of fifteen ways. WC's
    (event/ebots_rock.py warp_to_chest_mod) lead out of the maze once the coral is enough for the chest: to the chest half
    of the time, else to the save point or the entrance."""
    out = []
    for f in S.all_paths("sc_e_0947"):
        sc = S.load_path(f)
        ms = sc["Mnemonics"]
        assert ms[3]["mnemonic"] == "SetRandomValue" and ms[3]["operands"]["iValues"][:2] == [3, 15] and \
            [ms[n]["operands"]["iValues"][:2] for n in (20, 23, 26)] == [[540, 1], [539, 2], [539, 3]], "Ebot's Rock teleporters changed"
        S.hook(sc, 7, "wc_enough_coral", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            S.op("SysCall", i=[47, 7], s=["WC:ebots_rock_coral_count"]),
            S.op("Branch", i=[7, EBOTS_CORAL, "@vanilla"], s=["ScenarioVariable", "＜", "imm"]),
            S.op("SetRandomValue", i=[3, 4], s=["AreaLocalVariable"]),
            S.op("Branch", i=[3, 3, 22], s=["AreaLocalVariable", "＝", "imm"]),     # the save point
            S.op("Branch", i=[3, 4, 25], s=["AreaLocalVariable", "＝", "imm"]),     # the entrance
            S.op("Jump", i=[19]),                                                   # the chest
        ])
        out.append((sc, f))
    return out


def burning_house():
    """After the Flame Eater (sc_e_0539_1, map 420), as WC's character_mod and esper_item_mod leave it: no Strago jumping
    about. An item or an esper is given at once. For a character the rescue plays on (from the back room's fade in): the
    leader lies where Strago does, Relm beside him, and the one who comes in with Interceptor, calls off the flames and
    throws the smoke bomb is the reward (the layer's Strago, whom nobody else needs: wc_npcs.py paints him), without the
    smoke bomb's line; then the dark and the party menu. Either way the party wakes in the inn."""
    sc = S.load("sc_e_0539_1")
    ms = sc["Mnemonics"]
    assert ms[50]["mnemonic"] == "ChangeMap" and ms[50]["operands"]["iValues"][0] == 186, "Flame Eater changed"
    assert ms[47]["mnemonic"] == "FadeOut", "Flame Eater fade moved"
    assert ms[2]["mnemonic"] == "HidePlayer" and ms[3]["mnemonic"] == "FadeIn", "after the Flame Eater changed"
    # The fire's scenes (sc_e_0539 going in, this one's first Call) stand the characters' own actors
    # in the house: Terra, Locke, Shadow, Strago, Relm (-1, -2, -4, -8, -9). Vanilla's rescue scene and
    # the inn put them away; WC goes from here to the reward and the inn, so they stayed: resident
    # actors, which outlive the map (the user, 2026-12-17: "terra shown after the burning house check
    # just standing", "with strago and locke"). As after Esper Mountain's statue scene: hidden, parked
    # (WC:park_actors) and the party's leader shown (one of them, when it leads).
    puppeted = {m["operands"]["iValues"][1] for m in ms if m["mnemonic"] == "SetPuppet"}
    assert {-1, -2, -4, -9} <= puppeted and not (puppeted - set(FIRE_ACTORS)) & set(range(-16, 0)), \
        "the fire's actors changed"
    assert ms[31]["mnemonic"] == "Call" and ms[45]["operands"]["sValues"][0] == "E0539_00_180_a_05" and \
        [ms[n]["operands"]["iValues"][1] for n in (247, 248, 249, 250, 251)] == [11, -9, -1, -2, 3], "the rescue changed"
    rescue = S.recast_story(sc, S.op("Jump", i=["@vanilla"]), {11: -1001, -4: 11}, [45, 249, 250], "wc_rescue")
    reward = give("burning_house")
    assert reward[1]["mnemonic"] == "SysCall", "give changed"
    gone = [S.op("Call", i=["@wc_fire_actors_gone"]), S.op("SysCall", s=["WC:park_actors"])]
    S.hook(sc, 1, "wc_finish", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + gone + [
        if_flag(WC_FLAGS, CHECK_FLAGS["burning_house"], 1, "@return"),
    ] + reward[:2] + [
        if_flag(WC_FLAGS, PICK_PARTY, 1, "@wc_to_rescue"),
        fade_in(),
        S.op("Jump", i=["@wc_rewarded"]),
        S.label("wc_to_rescue"),
        S.op("Jump", i=[rescue + 29]),
        S.label("wc_rescued"),
    ] + gone + [
        S.label("wc_rewarded"),
    ] + reward[2:] + [
        fade_out(),
        S.label("return"),
        S.op("StopEnvSe"),
        flag("ScenarioFlag2", 19),
        reset("ScenarioFlag4", 179),
        if_flag("ScenarioFlag2", 41, 1, "@wor"),
        S.op("ChangeMap", i=[THAMASA_INN_MAPS[0], BURNING_HOUSE_WAKE_POINT, 0, 0, 1], s=[BURNING_HOUSE_WAKE_SCRIPT]),
        S.op("Exit"),
        S.label("wor"),
        S.op("ChangeMap", i=[THAMASA_INN_MAPS[1], BURNING_HOUSE_WAKE_POINT, 0, 0, 1], s=[BURNING_HOUSE_WAKE_SCRIPT]),
        S.op("Exit"),
    ] + puppets("wc_fire_actors_gone", FIRE_ACTORS,
                lambda k: [S.op("Show" if FIRE_ACTORS[k] == -1001 else "Hide", kind=2)]))
    ms[rescue + 48] = S.op("Jump", i=[next(n for n, m in enumerate(ms) if m["label"] == "wc_rescued")])
    return sc


FIRE_ACTORS = (-1, -2, -4, -8, -9, -1001)   # the Burning House's character actors hidden, then the leader shown


def mines_1f_map():
    """Narshe's mines 1F (sc_map_30021_1, maps 323/632): ScenarioFlag1 13 (the opening's mine
    march over) gates three sets: the opening's Magitek walls (ev_e_0001: 64 colliders), the
    mine door (ev_e_0010) and the Whelk (ev_e_0011). A WC game leaves 13 clear so the Whelk check
    loads here, which left the walls up too: they block the bridge before the east tunnel's
    mouth (320,384; the tunnel to map 634/325) and the save point's side (the user's Deck,
    2026-11-12: "i can't go through that mouth"). In a WC game the walls stay out."""
    sc = skip("sc_map_30021_1", 18, "SetEntities ev_e_0001", "the opening's Magitek walls")
    ms = sc["Mnemonics"]
    assert ms[17]["mnemonic"] == "Branch" and ms[17]["operands"]["iValues"][:2] == [13, 1], \
        "the opening-march entity gate changed"
    assert ms[22]["mnemonic"] == "Branch" and ms[22]["operands"]["iValues"][:2] == [9, 1], \
        "the Whelk entity gate changed"
    # A progressed save (including after the moogle defense) has ScenarioFlag1 13 set. Vanilla
    # then skips this entire block before reaching Whelk. WC must bypass that outer story gate;
    # the wall hook below still keeps ev_e_0001 out, while the door and Whelk use their own flags.
    S.hook(sc, 17, "wc_progressed_mine", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[19]),
    ])
    # WC relocates the SNES guard from map 029 to 02B. PR split and cropped that SNES mine,
    # but reuses this Map_30021_1 gate for the ordinary WoB route (the user's screenshots,
    # 2026-11-16). Keep the PR-native guard here and gate it with WC's completion bit.
    S.hook(sc, 22, "wc_whelk_entities", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 41, 1, "@closed"),       # WoR: no Whelk check
        if_flag(WC_FLAGS, CHECK_FLAGS["whelk"], 0, "@open"),
        # Repair an old port save that has only the WC bit, without Whelk's vanilla defeated bit.
        if_flag("ScenarioFlag1", 9, 0, "@repair"),
        S.op("Jump", i=["@closed"]),
        S.label("repair"),
        reset(WC_FLAGS, CHECK_FLAGS["whelk"]),
        S.label("open"),
        S.op("SetEntities", s=["ev_e_0011"]),
        S.label("closed"),
        S.op("Jump", i=[24]),
    ])
    return sc


def whelk_start():
    """Narshe's mines (WC event/whelk.py, gate Terra): the PR gate's guard starts Whelk
    directly. Do not run the PR opening's fixed-coordinate Biggs/Wedge/guard puppet scene."""
    sc = S.load("sc_e_0011")
    ms = sc["Mnemonics"]
    assert ms[8]["mnemonic"] == "SysCall" and ms[9]["mnemonic"] == "EncountBoss", "Whelk start changed"
    S.hook(sc, 1, "wc_gate", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["whelk"], 1, "@closed"),
    ] + gate("whelk", "@closed") + [
        S.op("SysCall", s=["戦闘不能キャラを全て蘇生"]),
        copy.deepcopy(ms[9]),
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ])
    return sc


def whelk():
    """After the Whelk (sc_e_0011_1): the seed's reward before the done flag (ScenarioFlag1 9)."""
    sc = S.load("sc_e_0011_1")
    ms = sc["Mnemonics"]
    assert ms[4]["mnemonic"] == "SetFlag" and ms[4]["operands"]["iValues"][0] == 9, "Whelk changed"
    reward_at(sc, 4, "whelk", then="keep")
    # Skip the PR opening's fixed party choreography/teleport and reveal the field before reward.
    S.hook(sc, 1, "wc_relocated", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        fade_in(),
        S.op("Jump", i=[3]),                       # continue at the reward hook at index 4
    ])
    return sc


MAGITEK_IFRIT_SHIVA_DONE = [("ScenarioFlag1", x) for x in (184, 188, 189, 190)]


def magitek_pickup(name, msg_key):
    """Fallback for a save already at the Ifrit / Shiva magicite (map 398): either one gives
    the factory's first reward and removes both stones.  Fresh WC games receive this reward in
    the battle callback, as SNES Worlds Collide does."""
    sc = S.load(name)
    ms = sc["Mnemonics"]
    assert ms[6]["operands"]["sValues"][0] == msg_key and ms[8]["mnemonic"] == "GetItem", f"{name} changed"
    gate_at(sc, 1, "magitek_factory")
    S.hook(sc, 6, "wc_reward", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Call", i=["@wc_hide_magicite"]),
    ] + give("magitek_factory", MAGITEK_IFRIT_SHIVA_DONE) + [
        S.op("Exit"),
    ] + puppets("wc_hide_magicite", (11, 1), lambda k: [S.op("Hide", kind=2)]))
    return sc


def magitek_ifrit():
    return magitek_pickup("sc_e_0399", "E0399_00_398_a_01")


def magitek_shiva():
    return magitek_pickup("sc_e_0400", "E0400_00_398_a_02")


def magitek_ifrit_shiva():
    """The first Magitek Factory check, as WC's ifrit_shiva_mod has it: the battle is won without a word and both espers
    stay; talking to either gives the reward and takes them away (the SNES game played beside the port, 2027-01-01; before
    that the reward came right after the battle). PR normally wants both talked to and then makes them two magicite
    pickups.

    The map initializer also repairs completed saves whose old reward flags did not include
    PR's conversation-finished bit.
    """
    out = []

    start_path = S.path("sc_e_0394")
    start = S.load_path(start_path)
    sm = start["Mnemonics"]
    assert sm[7]["mnemonic"] == "EncountBoss" and sm[7]["operands"]["sValues"][0] == "sc_e_0394_1", \
        "Ifrit/Shiva battle changed"
    gate_at(start, 1, "magitek_factory")
    out.append((start, start_path))

    after_path = S.path("sc_e_0394_1")
    after = S.load_path(after_path)
    am = after["Mnemonics"]
    assert am[1]["operands"]["sValues"][0] == "図鑑登録：シヴァ・イフリート" \
        and am[7]["mnemonic"] == "SetFlag" and am[7]["operands"]["iValues"][0] == 184, \
        "Ifrit/Shiva battle callback changed"
    S.hook(after, 1, "wc_ifrit_shiva_won", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + S.copy_ops(after, 1, 4) + S.copy_ops(after, 6, 9) + [        # vanilla's, without the two lines
        S.op("Exit"),
    ])
    out.append((after, after_path))

    # Talking to either esper once the battle is won (184) completes the check without PR's story handshake.
    for name in ("sc_e_0395", "sc_e_0397"):
        path = S.path(name)
        talk = S.load_path(path)
        tm = talk["Mnemonics"]
        assert tm[1]["mnemonic"] == "Msg" and tm[3]["mnemonic"] == "SetFlag", f"{name} changed"
        S.hook(talk, 1, "wc_ifrit_shiva_repair", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            if_flag("ScenarioFlag1", 184, 0, "@closed"),
            if_flag(WC_FLAGS, CHECK_FLAGS["magitek_factory"], 1, "@already"),
            S.op("PlaySE", i=[138, 1]),
            S.op("Call", i=["@wc_hide_espers"]),
            S.op("Wait", r=[1.5]),
        ] + give("magitek_factory", MAGITEK_IFRIT_SHIVA_DONE) + [
            S.op("Exit"),
            S.label("already"),
        ] + [flag(*f) for f in MAGITEK_IFRIT_SHIVA_DONE] + [
            S.op("Call", i=["@wc_hide_espers"]),
            S.label("closed"),
            S.op("Exit"),
        ] + puppets("wc_hide_espers", (13, 12, 14), lambda k: [S.op("Hide", kind=2)]))
        out.append((talk, path))

    map_path = S.path("sc_map_30521_3")
    room = S.load_path(map_path)
    mm = room["Mnemonics"]
    assert mm[3]["mnemonic"] == "Nop" and mm[4]["mnemonic"] == "Branch" \
        and mm[6]["operands"]["sValues"][0] == "ev_e_0394" \
        and mm[10]["operands"]["sValues"][0] == "ev_e_0399" \
        and mm[23]["operands"]["sValues"][0] == "ev_e_0400", "Ifrit/Shiva room changed"
    S.hook(room, 4, "wc_ifrit_shiva_done", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["magitek_factory"], 0, "@vanilla"),
    ] + [flag(*f) for f in MAGITEK_IFRIT_SHIVA_DONE] + [
        S.op("Jump", i=[25]),
    ])
    out.append((room, map_path))

    out.append((magitek_ifrit(), S.path("sc_e_0399")))
    out.append((magitek_shiva(), S.path("sc_e_0400")))
    return out


OWZER_EXIT = (282, 9)   # Jidoor (Map_20430, whose door leads to the WoR mansion, 442): (21, 14), outside the door


def owzer_mansion():
    """Owzer's Mansion (WC event/owzer_mansion.py; map 446): the seed's reward immediately
    after Chadarnook, instead of making the player inspect Lakshmi's bookshelf.

    The PR splits the post-battle continuation between sc_e_0773_1 (the battle callback) and
    sc_e_0773_2 (the reloaded room).  The old port hooked only sc_e_0775, the bookshelf, so the
    callback ended with no reward and Owzer kept asking "Where's the stone now?".  Keep that
    shelf hook as a fallback, but own both callback continuations.  Owzer's ordinary talk also
    repairs saves that already defeated Chadarnook (ScenarioFlag2 134) under the old scripts.
    ScenarioFlag2 135 is the vanilla completed/took-Lakshmi flag.
    """
    done = [("ScenarioFlag2", 135)]
    out = []

    # Fresh victory: _1 changes/reloads the map into _2.  Normally only _2 reaches the reward;
    # the _1 hook after ChangeMap is a safe fallback if this engine path ever resumes there.
    for name, at in (("sc_e_0773_1", 3), ("sc_e_0773_2", 1)):
        path = S.path(name)
        sc = S.load_path(path)
        ms = sc["Mnemonics"]
        assert ms[at]["mnemonic"] == "SetFlag" and ms[at]["operands"]["iValues"][0] == 134, \
            f"{name}'s post-Chadarnook continuation changed"
        S.hook(sc, at, "wc_owzer_reward", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            if_flag(WC_FLAGS, CHECK_FLAGS["owzer_mansion"], 1, "@closed"),
            fade_in(),                         # the post-battle room starts black
        ] + give("owzer_mansion", done, theme=50) + [
            # then out to Jidoor by the mansion's door, as SNES WC (vanilla's LoadMap at CB/4E1F:
            # SNES 0xC6 at 16,14 = Jidoor's point 9). Before 0.6.44 the party stayed in the room.
            fade_out(),
            S.op("ChangeMap", i=list(OWZER_EXIT)),
            S.op("Exit"),
            S.label("closed"),
            S.op("Exit"),
        ])
        out.append((sc, path))

    # Old-save repair: flag 134 means Chadarnook is gone.  Owzer's talk reaches instruction 20
    # before displaying the missing-stone lines; grant the still-open WC check there instead.
    path = S.path("sc_e_0773")
    sc = S.load_path(path)
    ms = sc["Mnemonics"]
    assert ms[20]["mnemonic"] == "Branch" and ms[20]["operands"]["iValues"][:2] == [135, 1] \
        and ms[21]["operands"]["sValues"][0] == "E0773_02_446_a_06", "Owzer's post-battle talk changed"
    S.hook(sc, 20, "wc_owzer_reward_repair", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["owzer_mansion"], 1, "@vanilla"),
    ] + give("owzer_mansion", done, theme=50) + [S.op("Exit")])
    out.append((sc, path))

    # Bookshelf fallback, and vanilla behavior outside WC.
    path = S.path("sc_e_0775")
    out.append((talk_reward("sc_e_0775", 1, "owzer_mansion", done, expect="PlayBGM", theme=50), path))
    return out


def owzer_mansion_start():
    """Owzer's Mansion entrance hall (PR map 442 / sc_map_30631_1): WC's check is available
    in the WoR once Relm is recruited.  Vanilla creates the interactive light switch only after
    its Relm-captured NPC and diary sequence (ScenarioFlag2 42/122/123 and ScenarioFlag3 65),
    flags a WC game never sets.  Place the switch and the woman-portrait battle trigger directly
    while the WC check is unfinished, and put WC's Relm character gate on both as the SNES mod
    does."""
    path = S.path("sc_map_30631_1")
    room = S.load_path(path)
    ms = room["Mnemonics"]
    assert ms[3]["label"] and ms[4]["mnemonic"] == "Branch" and ms[4]["operands"]["iValues"][:2] == [135, 1], \
        "Owzer entrance map changed"
    S.hook(room, 4, "wc_owzer_switch", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 41, 0, "@vanilla"),             # the check is in the WoR
        if_flag(WC_FLAGS, CHECK_FLAGS["owzer_mansion"], 1, "@vanilla"),
        S.op("SetEntities", s=["ev_e_0758"]),                    # interactive light switch
        S.op("SetEntities", s=["ev_e_0762"]),                    # woman portrait / hidden-door battle
        S.op("Exit"),
    ])

    light_path = S.path("sc_e_0758")
    light = S.load_path(light_path)
    lm = light["Mnemonics"]
    assert lm[1]["label"] and lm[2]["mnemonic"] == "Branch" and lm[2]["operands"]["iValues"][:2] == [42, 1], \
        "Owzer light switch changed"
    S.hook(light, 2, "wc_owzer_gate", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 41, 0, "@closed"),
        if_flag(WC_FLAGS, CHECK_FLAGS["owzer_mansion"], 1, "@closed"),
    ] + gate("owzer_mansion", "@stay_away") + [
        S.op("Jump", i=["@vanilla"]),
        S.label("stay_away"),
        S.op("Msg", s=["E0756_00_442_a_01"]),
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ])

    portrait_path = S.path("sc_e_0762")
    portrait = S.load_path(portrait_path)
    pm = portrait["Mnemonics"]
    assert pm[1]["mnemonic"] == "Msg" and pm[2]["mnemonic"] == "Branch" and \
        pm[2]["operands"]["iValues"][:2] == [42, 1] and pm[4]["label"], \
        "Owzer woman portrait changed"
    # Vanilla starts the battle only when Relm is captured (42/122). WC already has Relm and
    # never sets those story flags, so skip its portrait line and go straight to the labelled
    # vanilla battle block.
    S.hook(portrait, 1, "wc_owzer_portrait", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag("ScenarioFlag2", 41, 0, "@closed"),
        if_flag(WC_FLAGS, CHECK_FLAGS["owzer_mansion"], 1, "@closed"),
    ] + gate("owzer_mansion", "@stay_away") + [
        S.op("Jump", i=[4]),
        S.label("stay_away"),
        S.op("Msg", s=["E0756_00_442_a_01"]),
        S.op("Exit"),
        S.label("closed"),
        S.op("Exit"),
    ])
    return [(room, path), (light, light_path), (portrait, portrait_path)]


def zone_eater():
    """Inside the Zone Eater (WC event/zone_eater.py; map 507): Gogo (sc_e_0865): the seed's reward
    instead of Gogo (ScenarioFlag2 154); the stand-in (entity 1, ev_e_0865) is gone after it."""
    return talk_reward("sc_e_0865", 1, "zone_eater", [("ScenarioFlag2", 154)], expect="BranchByPlayerDirection",
                       hide=(1,))


ZOZO_STREET = "map_30510/Assets/GameAssets/Serial/Res/Map/Map_30510/Map_30510"
ZOZO_DRUNK = 98                                     # vanilla's, lying by the pub (its map script's down_npc_02)
ZOZO_PUB_DRUNK, ZOZO_PUB_DRUNK_ENTITY, ZOZO_PUB_DRUNK_CELL = "ev_wc_zozo_drunk", 474, (38, 58)


def zozo_drunk_files(out_root):
    """The drunk before Zozo's pub in the World of Ruin (mt_zozo_way_in): SNES WC's entrance_event_mod puts him on (38, 58),
    the one cell the pub's door (38, 57) is reached from. A layer of its own: a townsman the party can push steps out of its
    way ("pushed", as vanilla's drunk has it), so this one can't be pushed, as the PR's own guards can't."""
    layers = {}
    for f in os.listdir(os.path.join(P.VANILLA, *ZOZO_STREET.split("/"))):
        if f.endswith(".json") and (f.startswith("ev_") or f == "entity_default.json"):
            layers[f[:-5]] = S.load_path(os.path.join(P.VANILLA, *ZOZO_STREET.split("/"), f))
    objects = [(o, {p["name"]: p["value"] for p in o.get("properties", [])})
               for doc in layers.values() for g in doc["layers"] for o in g.get("objects") or []]
    (drunk, props), = [(o, pp) for o, pp in objects if pp.get("entity_id") == ZOZO_DRUNK]
    assert props["message_key"] == "N008_C00_383_02_01" and props["pushed"] and (drunk["x"], drunk["y"]) == (41 * 16, 59 * 16), \
        "Zozo's drunk changed"
    assert ZOZO_PUB_DRUNK_ENTITY not in {pp.get("entity_id") for _, pp in objects}, "Zozo's entity ids changed"
    drunk = copy.deepcopy(drunk)
    x, y = ZOZO_PUB_DRUNK_CELL
    drunk.update(id=max(o["id"] for o, _ in objects) + 1, x=16 * x, y=16 * (y + 1))     # bottom-anchored
    for prop in drunk["properties"]:
        if prop["name"] == "entity_id":
            prop["value"] = ZOZO_PUB_DRUNK_ENTITY
        elif prop["name"] == "pushed":
            prop["value"] = False
    doc = layers["ev_e_0732"]                       # the shape of one of the street's own layers
    ground, = doc["layers"]
    doc["name"], ground["objects"] = ZOZO_PUB_DRUNK, [drunk]
    rel = f"{ZOZO_STREET}/{ZOZO_PUB_DRUNK}.json"
    dest = os.path.join(out_root, *rel.split("/"))
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    with open(dest, "w", encoding="utf-8") as f:
        json.dump(doc, f, ensure_ascii=False, separators=(",", ":"))
    S.list_in_map(out_root, "map_30510", "Map_30510", "Map_30510", entities=[ZOZO_PUB_DRUNK])
    return [rel, "map_30510/Assets/GameAssets/Serial/Res/Map/Map_30510/package.json"]


def mt_zozo_way_in():
    """Zozo's ways to Mt. Zozo and to Zozo Tower (WC event/mt_zozo.py mod_rust_rid_salesman, entrance_event_mod; map 383, one
    map for both worlds): the first is the World of Ruin's only, the second the World of Balance's.
    * The Rust-Rid's seller (sc_npc_30510_1, WC's 0xDD:0x19): in the World of Balance "This place is dangerous!" and no
      sale. In the World of Ruin the sale, or with -cg and Cyan not found yet (as once it's bought) the line about Mt. Zozo.
    * The rusted door (ev_e_0732, sc_e_0732): SNES WC stands the drunk in the way to it in the World of Balance. Here
      the door is rusted shut there, for a save that has the Rust-Rid or opened the door already too.
    * The pub's door, the one way up to the tower: in the World of Ruin SNES WC's drunk lies right before it (zozo_drunk_files;
      vanilla's, a few steps away, is hidden meanwhile)."""
    out = []
    sc = S.load("sc_npc_30510_1")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [103, 1, 4] and ms[2]["operands"]["sValues"][0] == "N008_C00_383_04_01" and \
        ms[5]["operands"]["iValues"][:3] == [105, 1, 8] and ms[6]["operands"]["sValues"][0] == "sc_e_0731" and \
        ms[9]["operands"]["sValues"][0] == "E0731_00_383_a_01", "the Rust-Rid's seller changed"
    S.hook(sc, 1, "wc_mt_zozo", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(*COLLAPSED, 1, "@ruin"),
        S.op("Jump", i=[1]),                        # "This place is dangerous!"
        S.label("ruin"),
    ] + gate("mt_zozo", 8) + [                      # closed: the line about Mt. Zozo
        S.op("Jump", i=["@vanilla"]),
    ])
    out.append((sc, S.path("sc_npc_30510_1")))

    sc = S.load("sc_map_30510")
    ms = sc["Mnemonics"]
    assert ms[4]["operands"]["iValues"][:3] == [106, 1, 7] and ms[5]["operands"]["sValues"][0] == "ev_e_0732" and \
        ms[8]["operands"]["sValues"][0] == "ev_e_0732_1", "Zozo's rusted door changed"
    assert ms[34]["operands"]["iValues"][:3] == [2, ZOZO_DRUNK, 51] and ms[52]["operands"]["sValues"][0] == "Fall", \
        "Zozo's drunk doesn't lie down"
    lie = S.copy_ops(sc, 52, 53)
    S.hook(sc, 4, "wc_mt_zozo", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(*COLLAPSED, 1, "@ruin"),
        S.op("Jump", i=[4]),                        # shut
        S.label("ruin"),
        S.op("SetEntities", s=[ZOZO_PUB_DRUNK]),
        S.op("Call", i=["@drunk"]),
        S.op("Jump", i=["@vanilla"]),
    ] + puppets("drunk", (ZOZO_DRUNK, ZOZO_PUB_DRUNK_ENTITY), lambda k: lie if k else [S.op("Hide", kind=2)]))
    out.append((sc, S.path("sc_map_30510")))

    sc = S.load("sc_e_0732")
    ms = sc["Mnemonics"]
    assert ms[1]["operands"]["iValues"][:3] == [105, 1, 4] and ms[2]["operands"]["sValues"][0] == "N999_C28_383_09_01", \
        "the rusted door changed"
    S.hook(sc, 1, "wc_mt_zozo", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(*COLLAPSED, 1, "@vanilla"),
        S.op("Jump", i=[1]),                        # "The door is rusted shut."
    ])
    out.append((sc, S.path("sc_e_0732")))
    return out


ZOZO_PERSON, ZOZO_PERSON_ENTITY = "ev_wc_zozo_person", 16


def mt_zozo_person_files(out_root):
    """Mt. Zozo's cliff scene for a character (mt_zozo): the bird's layer with somebody beside the bird, where vanilla puts
    Cyan's own figure; wc_npcs.py paints them as the reward."""
    import wc_npcs
    d = wc_npcs.ZOZO_CLIFF
    doc = S.load_path(os.path.join(P.VANILLA, *d.split("/"), "ev_e_0735.json"))
    bird, = doc["layers"][0]["objects"]
    props = {p["name"]: p["value"] for p in bird["properties"]}
    assert len(doc["layers"]) == 1 and bird["id"] + 2 == wc_npcs.PAIRS[(181, 0x12)][0][1] and props["asset_id"] == 70, "the cliff's bird changed"
    person = copy.deepcopy(bird)
    person.update(id=bird["id"] + 2, name="", x=14 * 16, y=17 * 16)          # bottom-anchored
    for prop in person["properties"]:
        prop["value"] = {"asset_id": wc_npcs.CHARACTER_NPC[3], "entity_id": ZOZO_PERSON_ENTITY}.get(prop["name"], prop["value"])
    doc["name"] = ZOZO_PERSON
    doc["layers"][0]["objects"].append(person)
    rel = f"{d}/{ZOZO_PERSON}.json"
    dest = os.path.join(out_root, *rel.split("/"))
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    with open(dest, "w", encoding="utf-8") as f:
        json.dump(doc, f, ensure_ascii=False, separators=(",", ":"))
    S.list_in_map(out_root, "map_30690", "Map_30690", "Map_30690", entities=[ZOZO_PERSON])
    return [rel, "map_30690/Assets/GameAssets/Serial/Res/Map/Map_30690/package.json"]


def mt_zozo():
    """Mt. Zozo (WC event/mt_zozo.py esper_item_mod; maps 474 = Cyan's room, 475 = the cliff).
    WC plays the cliff scene without Cyan: the bird by his spot flies off, the camera follows it,
    and the reward waits on the cliff until the party takes it. Here (the user, 2026-12-17: "the
    check should have a cutscene play where a bird flies off and drops a magicite"):
    * The room's door to the cliff (sc_e_0735): vanilla, which takes the party to the cliff and
      plays the scene there while ScenarioFlag2 109 is clear. Gate closed (or the check done):
      to the cliff with no scene. (Before: the reward at the door, no scene, no way out to the cliff.)
    * The cliff scene (map 475's sc_e_0735_1; map_30680 has an unused copy): the bird flies off
      (vanilla's bird and camera puppets, no Cyan, no lines), and the sparkle on the cliff
      (ev_e_0736, vanilla's key to Cyan's chest) appears where it fell; 109 set, so the room and
      the cliff are in their after-scene state from then on and the sparkle stays until taken.
      A character (WC's character_mod) stands there themself: vanilla's scene without its lines up to where Cyan jumps
      down to the party, then the dark and the party menu, and the party is still on the cliff. No sparkle and no key:
      Cyan's chest just opens (110).
    * The sparkle (sc_e_0736): the seed's reward (Cyan's theme, or the reward character's),
      then vanilla's key line: ScenarioFlag2 110, so Cyan's chest (sc_e_0737, drawn in the room's
      tiles) opens as vanilla (the Books, Cyan's gag with him in the party). SNES WC deletes the
      chest and its key; the PR can't take the chest out of the tiles, and it stayed "It's locked."
      forever (the user, 2026-12-17: "why can't they open the chest"). Check done (a save that
      took the reward at the door): the sparkle is vanilla's key.
    Returns [(script, vanilla file)]."""
    out = []
    door = S.path("sc_e_0735")
    sc = S.load("sc_e_0735")
    ms = sc["Mnemonics"]
    assert "Map_30681_1" in door.replace("\\", "/").split("/") and ms[1]["operands"]["iValues"][:3] == [109, 1, 4] \
        and ms[2]["operands"]["sValues"][0] == "sc_e_0735_1" and ms[5]["operands"]["iValues"][:2] == [475, 1], \
        "Cyan's door changed"
    S.hook(sc, 1, "wc_mt_zozo", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["mt_zozo"], 1, "@closed"),
        if_flag("ScenarioFlag2", 109, 1, "@vanilla"),
    ] + gate("mt_zozo", "@closed") + [
        S.op("Jump", i=["@vanilla"]),
        S.label("closed"),                          # or done
        S.op("Jump", i=[4]),                        # to the cliff, no scene
    ])
    out.append((sc, door))

    f = [x for x in S.all_paths("sc_e_0735_1") if "Map_30690" in x.replace("\\", "/").split("/")]
    assert len(f) == 1, f"the cliff scene: {f}"
    f = f[0]
    sc = S.load_path(f)
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "StopBGM" and ms[2]["operands"]["sValues"][0] == "ev_e_0735" and \
        ms[4]["mnemonic"] == "FadeIn" and [ms[k]["operands"]["iValues"][:3] for k in (33, 34, 35)] == \
        [[0, -3, 38], [1, 0, 41], [2, 15, 44]] and ms[47]["label"] and \
        [ms[k]["operands"]["iValues"][:3] for k in (56, 57)] == [[1, 15, 67], [2, 0, 78]] and \
        ms[76]["mnemonic"] == "Hide" and ms[86]["mnemonic"] == "Lerp", "the cliff scene changed"
    assert ms[11]["mnemonic"] == "PlayBGM" and [ms[k]["operands"]["sValues"][0] for k in (14, 16, 19)] == \
        [f"E0735_00_475_a_0{k}" for k in (1, 2, 3)] and ms[21]["operands"]["iValues"][0] == 122 and \
        ms[22]["operands"]["iValues"][0] == 134, "the cliff scene's middle changed"
    person = S.recast_story(sc, S.op("Jump", i=["@vanilla"]), {-3: ZOZO_PERSON_ENTITY}, [14, 16, 19], "wc_person")
    S.hook(sc, 1, "wc_mt_zozo", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
    ] + if_person("mt_zozo", "@wc_to_person") + [
        S.op("Jump", i=["@wc_dropped"]),
        S.label("wc_to_person"),
        S.op("Jump", i=[person]),
        S.label("wc_person_theme"),
    ] + reward_theme("mt_zozo", 14) + [
        S.op("Jump", i=[person + 11]),
        S.label("wc_person_met"),
        fade_out(),
        S.op("Call", i=["@wc_person_gone"]),
        S.op("Call", i=["@party"]),
        flag("ScenarioFlag2", 109),
    ] + give("mt_zozo", [("ScenarioFlag2", 110)]) + [
        fade_in(),
        S.op("Exit"),
        S.label("wc_dropped"),
        S.op("SetEntities", s=["ev_e_0735"]),       # the bird
        S.op("Call", i=["@start"]),
    ] + S.copy_ops(sc, 4, 5) + [                    # FadeIn
        S.op("Call", i=[47]),                       # the camera up to the ledge
        S.op("Wait", r=[0.7]),
        S.op("Call", i=["@fly"]),                   # the bird flies off, the camera after it
        S.op("Wait", r=[0.7]),
        S.op("Call", i=["@ledge"]),                 # back down to where it stood
        S.op("SetEntities", s=["ev_e_0736"]),       # what it dropped
        S.op("Wait", r=[1.4]),
        S.op("Call", i=["@party"]),                 # the camera back to the party
        flag("ScenarioFlag2", 109),
        S.op("Exit"),
        S.label("start", kind=2),
        S.op("SetPuppet", i=[0, 0, 41], kind=2),    # vanilla's camera and bird spots, no Cyan
        S.op("SetPuppet", i=[1, 15, 44], kind=2),
        S.op("ExecPuppet", kind=2),
        S.op("Return", kind=2),
        S.label("fly", kind=2),
        S.op("SetPuppet", i=[0, 15, 67], kind=2),
        S.op("SetPuppet", i=[1, 0, 78], kind=2),
        S.op("ExecPuppet", kind=2),
        S.op("Return", kind=2),
    ] + puppets("ledge", (0,), lambda k: [S.op("Lerp", i=[14, 17], r=[2], kind=2)])
      + puppets("party", (0,), lambda k: [S.op("MoveTo", i=[1, 1, -1001], kind=2)])
      + puppets("wc_person_gone", (ZOZO_PERSON_ENTITY,), lambda k: [S.op("Hide", kind=2)]))
    label = {m["label"]: n for n, m in enumerate(ms) if m.get("label")}
    ms[person + 2]["operands"]["sValues"][0] = ZOZO_PERSON
    ms[person + 11] = S.op("Jump", i=[label["wc_person_theme"]])
    ms[person + 22] = S.op("Jump", i=[label["wc_person_met"]])
    out.append((sc, f))

    sc = S.load("sc_e_0736")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "PlaySE" and ms[2]["operands"]["sValues"][0] == "E0736_00_475_a_01" and \
        ms[3]["operands"]["iValues"][0] == 9 and ms[4]["operands"]["iValues"][0] == 110, "Cyan's key changed"
    S.hook(sc, 1, "wc_mt_zozo", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(WC_FLAGS, CHECK_FLAGS["mt_zozo"], 1, "@vanilla"),
        S.op("Call", i=[9]),                        # the sparkle gone
    ] + give("mt_zozo", [("ScenarioFlag2", 110)], theme=14) + S.copy_ops(sc, 1, 3) + [
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0736")))
    return out


def umaro_cave():
    """Umaro's cave (WC event/umaro_cave.py; map 496): after the battle, talking to Umaro
    (sc_e_0790): the seed's reward instead of Umaro (no Mog needed, as WC; ScenarioFlag2 142);
    the stand-in (entity 1, ev_e_0790) is gone after it."""
    return talk_reward("sc_e_0790", 1, "umaro_cave", [("ScenarioFlag2", 142)], expect="BranchByCharacter",
                       hide=(1,))


def umaro_cliff():
    """The jump into Umaro's cave (sc_e_0781, Tritoch's cliff, map 20; WC event/umaro_cave.py
    add_gating_condition, gate Umaro): with the gate closed WC shows only "There's an opening
    in the cliff." and walks the party back (CLIFF_MOVE_BACK), no jump offered. Not tied to the
    check being done: WC lets the party jump again afterwards. (Gated only at the reward before,
    after the cave and Umaro's battle: the user's Deck playtest, 2026-11-12.)"""
    sc = S.load("sc_e_0781")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Msg" and ms[1]["operands"]["sValues"][0] == "E0781_00_020_a_01" \
        and ms[11]["mnemonic"] == "Call" and ms[11]["operands"]["iValues"][0] == 27 \
        and ms[27]["label"] == "return_move", "Umaro's cliff changed"
    # Resume directly after the hook. Jumping to @vanilla copied the Msg and then resumed at the
    # original Msg, displaying it twice.
    S.hook(sc, 1, "wc_gate", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@open"),
    ] + gate("umaro_cave", "@closed") + [
        S.label("open"),
        S.op("Jump", i=[1]),
        S.label("closed"),
        S.op("Msg", s=["WC_UMARO_CLIFF"]),
        S.op("Call", i=[27]),                 # return_move: the party steps back from the edge
        S.op("Exit"),
    ])
    return sc


def umaro_carving_line():
    """The bone carving (sc_e_0789): no "Obtained Midgardsormr magicite!" in a WC game (WC puts
    the esper in its reward pool); the battle with Umaro still follows."""
    return skip("sc_e_0789", 22, "Msg E0789_00_496_a_04", "Midgardsormr's line")


def umaro_carving_item():
    """After that battle (sc_e_0789_1): no Midgardsormr magicite in a WC game."""
    return skip("sc_e_0789_1", 3, "GetItem", "Midgardsormr")


def tzen_map():
    """Tzen (WoB): the seller is there in a WC game (WC sets ESPER_SELLER_TZEN at the start; the
    PR's flag for him, ScenarioFlag1 203, is a big story flag tested in 13 places)."""
    sc = S.load("sc_map_20190")
    ms = sc["Mnemonics"]
    assert ms[4]["mnemonic"] == "Branch" and ms[4]["operands"]["iValues"][:3] == [203, 0, 6] and ms[6]["label"], "Tzen map changed"
    S.hook(sc, 4, "wc_tzen_seller", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SetEntities", s=["ev_e_0427"]),
        S.op("Jump", i=[6]),
    ])
    return sc


# WC's quests (constants/objectives/condition_bits.py quest_bit): done flags ScenarioFlag4 70 + the
# plugin's index (WcTrack.QuestNames). Story quests the PR has no flag for get one here.
QUEST_FLAG = 70
QUEST_CHECKPOINT, QUEST_OPERA, QUEST_ZOZO_CLOCK = 3, 4, 6
CHECKPOINT_STARTED = 85    # Narshe's light-path trial under way


def quest_checkpoint_start():
    """"Pass Security Checkpoint": Narshe's light-path trial (map 320) starts in sc_e_0090 (its
    map-local step counter set to 1). A failure warps back to the south side.
    WC keeps the trial but deletes its explanation (event/narshe_wob.py security_checkpoint_mod:
    CC/DA09 returns; the party gathering and Edgar's line, dialog 0x1AC). Here, in a WC game:
    the route of light still shows, Edgar's and Terra's three lines don't (ScenarioFlag1 68's
    "already explained" path; the user's playtest, 2026-11-06)."""
    sc = S.load("sc_e_0090")
    ms = sc["Mnemonics"]
    assert ms[17]["mnemonic"] == "Calc" and ms[17]["operands"]["sValues"][0] == "MapLocalVariable", "checkpoint start changed"
    assert ms[6]["mnemonic"] == "Branch" and ms[6]["operands"]["iValues"][:3] == [68, 1, 16] and ms[16]["label"] \
        and ms[10]["operands"]["sValues"][0] == "E0090_00_320_a_01", "checkpoint explanation changed"
    S.hook(sc, 6, "wc_no_explanation", [if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"), S.op("Jump", i=[16 - 1])])
    S.hook(sc, 17, "wc_checkpoint_start", [flag(WC_FLAGS, CHECKPOINT_STARTED)])
    return sc


def quest_checkpoint_south():
    """The trial's south side (map 321, sc_Map_30011_5): a failure (or leaving) ends the attempt."""
    sc = S.load("sc_Map_30011_5")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "ResetFlag" and ms[1]["operands"]["iValues"][0] == 46, "checkpoint south changed"
    S.hook(sc, 1, "wc_checkpoint_south", [reset(WC_FLAGS, CHECKPOINT_STARTED)])
    return sc


def quest_checkpoint_north():
    """The trial's north side (map 317, sc_Map_30011_1) reached with the trial under way: passed."""
    sc = S.load("sc_Map_30011_1")
    ms = sc["Mnemonics"]
    assert ms[2]["mnemonic"] == "ResetFlag" and ms[2]["operands"]["iValues"][0] == 46, "checkpoint north changed"
    S.hook(sc, 2, "wc_checkpoint_north", [
        if_flag(WC_FLAGS, CHECKPOINT_STARTED, 0, "@vanilla"),
        flag(WC_FLAGS, QUEST_FLAG + QUEST_CHECKPOINT),
        reset(WC_FLAGS, CHECKPOINT_STARTED),
    ])
    return sc


# WC's Zozo clock clues (event/zozo.py randomize_clock_mod's dialog ids) -> the PR's NPC lines
ZOZO_CLUES = {1046: "N008_C00_390_06_01", 1047: "N008_C00_390_02_01", 1048: "N008_C00_390_03_01",
              1049: "N008_C00_390_04_01", 1050: "N008_C00_390_05_01", 1057: "N008_C00_384_01_01",
              1058: "N008_C00_387_01_01", 1066: "N002_C00_387_02_01", 1059: "N008_C00_383_05_01",
              1061: "N008_C00_391_01_01"}


def wc_text(text):
    """WC dialog markup as PR message text: <line> a line break, <end> dropped."""
    return text.replace("<end>", "").replace("<line>", "\\n").strip()


def quest_zozo_clock():
    """The Zozo clock (sc_e_0299). WC randomizes its time (-rc, always on): each hand's menu
    (hour, minute, second; the PR's options are WC's order) asks the plugin whether the choice is
    the seed's (WC:clock <hand>: ScenarioFlag4 SCRATCH), right -> the hand's counter, wrong -> the
    next hand; 3 right -> the reward. "Set Zozo Clock" (the quest): its right answer (after the
    label at 30)."""
    sc = S.load("sc_e_0299")
    ms = sc["Mnemonics"]
    assert ms[30]["label"] and ms[31]["mnemonic"] == "Call", "Zozo clock changed"
    # (first Branch of the hand, its counter Calc, the next hand's label)
    hands = [(4, 9, 10), (13, 17, 18), (21, 25, 26)]
    for hand, (at, calc, nxt) in enumerate(hands):
        assert ms[at - 1]["mnemonic"] == "Select" and ms[calc]["mnemonic"] == "Calc" and ms[nxt]["label"], "Zozo clock changed"
        S.hook(sc, at, f"wc_clock_{hand}", [
            if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
            S.op("SysCall", s=[f"WC:clock {hand}"]),
            if_flag(WC_FLAGS, SCRATCH, 0, nxt),       # wrong: on to the next hand
            S.op("Jump", i=[calc - 1]),               # right: the hand's counter
        ])
    S.hook(sc, 31, "wc_zozo_clock", [flag(WC_FLAGS, QUEST_FLAG + QUEST_ZOZO_CLOCK)])
    return sc


def opera_performance():
    """WC's opera performance (event/opera_house_wob.py), the "Perform In Opera" quest: playable in
    the WoB until done, not while the disruption runs; failing it is game over; done -> the quest.
    The PR: the stage trigger ev_e_0318 (sc_Map_20161_1, placed while ScenarioFlag1 159 is set and
    165, performed, isn't), the performance sc_e_0318_1 (the PR's opera system; map-local 7 = 1 on
    a failure), its success sc_e_0320_1. The impresario (sc_npc_20161_2_1) starts the disruption
    (sc_e_0330, the opera check) once the letter is read (166): in a WC game without waiting for
    the performance (165)."""
    out = []
    sc = opera_music(S.load("sc_Map_20161_1"), "sc_Map_20161_1")
    ms = sc["Mnemonics"]
    assert ms[26]["operands"]["iValues"][:3] == [161, 1, 29] and ms[42]["label"], "opera stage map changed"
    S.hook(sc, 26, "wc_opera_stage", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        if_flag(*COLLAPSED, 1, 42),                 # not in the WoR
        if_flag("ScenarioFlag1", 177, 1, "@vanilla"),   # the disruption over: open again
        if_flag("ScenarioFlag1", 167, 1, 42),       # the disruption running: no stage
        if_flag("ScenarioFlag1", 174, 1, 42),
    ])
    out.append((sc, S.path("sc_Map_20161_1")))
    sc = S.load("sc_e_0318_1")
    ms = sc["Mnemonics"]
    assert ms[11]["label"] and ms[12]["mnemonic"] == "ChangePartySlot" and ms[29]["label"] and \
        ms[30]["operands"]["sValues"][0] == "sc_e_0328_1", "opera performance changed"
    S.hook(sc, 12, "wc_opera_failed", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("Jump", i=[29]),                       # game over (no retries, no Locke/Celes joining)
    ])
    out.append((sc, S.path("sc_e_0318_1")))
    sc = S.load("sc_e_0320_1")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "ChangePartySlot" and ms[2]["mnemonic"] == "RemoveCondition" and ms[6]["mnemonic"] == "FadeIn", \
        "opera success changed"
    fade = ms[6]
    S.hook(sc, 1, "wc_opera_done", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("RemoveCondition", i=ms[2]["operands"]["iValues"][:2]),
        flag("ScenarioFlag1", 165),
        flag(WC_FLAGS, QUEST_FLAG + QUEST_OPERA),
        # in the dressing room, as both versions' scene ends (without Locke), and WC's words for it
        S.op("SetPuppet", i=[0, -1001, 15]), S.op("SetPuppet", i=[1, 0, 19]), S.op("ExecPuppet"),
        S.op("FadeIn", i=fade["operands"]["iValues"][:4], r=fade["operands"]["rValues"][:1]),
        S.op("Wait", r=[0.5]),
        S.op("Msg", s=["WC_WELL_DONE"]),
        S.op("Exit"),
    ])
    out.append((sc, S.path("sc_e_0320_1")))
    return out


def bum_rush_last():
    """WC's -brl (Bum Rush last): Duncan's scene (sc_e_0954, where the PR teaches it) waits until
    a Blitz holder knows the other seven (WC:brl answers; without -brl always): it ends before it
    starts and stays for a later visit (its done flag, ScenarioFlag2 208, is set at its end)."""
    sc = S.load("sc_e_0954")
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "StopBGM" and ms[151]["operands"]["sValues"][0].endswith("夢幻闘舞"), "Duncan's scene changed"
    S.hook(sc, 1, "wc_bum_rush", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:brl"]),
        if_flag(WC_FLAGS, SCRATCH, 1, "@vanilla"),
        S.op("Exit"),
    ])
    return sc


DEMON_BEATEN = ("ScenarioFlag2", 238)   # Kefka's Tower's Demon statue beaten (sc_e_0994_1; WC's Poltergeist)


def kt_demon_drop():
    """WC's -fbs (both presets): the ledge behind Kefka's Tower's Demon statue (map 564: in through
    the door at (36, 25), the drop at (36, 28), sc_e_0968) is a way past the statue, which WC blocks
    until its Poltergeist (the PR's Demon) is beaten (event/kefka_tower.py poltergeist_skip_fix; the
    Inferno one needs nothing: the PR's walls leave no way round its trigger). In a WC game with
    -fbs, before that, the drop sets the party back a tile instead."""
    # (the main tower map has a ledge script of the same name: map 564's only)
    f = [f for f in S.all_paths("sc_e_0968") if "Map_30871_22" in f]
    assert len(f) == 1, "Kefka's Tower ledge not found"
    sc = S.load_path(f[0])
    ms = sc["Mnemonics"]
    assert ms[1]["mnemonic"] == "Call" and ms[3]["label"] == "move_f", "Kefka's Tower ledge changed"
    S.hook(sc, 1, "wc_fbs", [
        if_flag(WC_FLAGS, WC_GAME, 0, "@vanilla"),
        S.op("SysCall", s=["WC:has -fbs"]),
        if_flag(WC_FLAGS, SCRATCH, 0, "@vanilla"),
        if_flag(*DEMON_BEATEN, 1, "@vanilla"),
        S.op("Call", i=["@back"]),
        S.op("Exit"),
    ] + puppets("back", (-1001, 0), lambda k: [S.op("Move", i=[0, 1], kind=2)]))
    return [(sc, f[0])]


SCRIPTS = [opening, blackjack_helm, falcon_helm, blackjack_party_npc, falcon_party_npc_grounded, falcon_party_npc, tzen_wob, tzen_wor, mobliz_letters, tzen_map, ancient_castle, ancient_castle_room,
           gau_father_house_map, gau_father_house, kohlingen_map, kohlingen_wor_map, kohlingen, kohlingen_wor, tritoch, tritoch_map, zozo_map, zozo,
           owzer_mansion_start, owzer_mansion, zone_eater, mt_zozo_way_in, mt_zozo, umaro_cliff, umaro_cave, umaro_carving_line, umaro_carving_item,
           esper_mountain_start, esper_mountain, figaro_castle_wor_start, figaro_castle_wor,
           collapsing_house_map, collapsing_house, narshe_wor, narshe_wor_doors, magitek_ifrit_shiva,
           doma_wor, doma_wor_throne, mobliz_wor_start, mobliz_wor, mobliz_fenrir, doom_gaze_start, doom_gaze_met, doom_gaze,
           magitek_tubes, magitek_escape, lone_wolf_chase, lone_wolf_confront, lone_wolf, lone_wolf_hairpin, lone_wolf_cave, daryl_tomb_entrance, daryl_tomb, baren_falls_jump, baren_falls, south_figaro,
           figaro_castle_wob, mt_kolts_start, mt_kolts_map, mt_kolts, magitek_024_start, magitek_024, doma_stooges, doma_stooges_lines, veldt, veldt_world, veldt_battle, ultima_intros, nelapa_battle, wrexsoul_battle, ultros_battles, boss_battle_events,
            fanatics_tower_map, fanatics_tower, fanatics_tower_dragon, magimaster, dragons, auction_golem, auction_zona_seeker, kefka_tower_atma, final_kefka, final_scene,
           fc_airship_trip, fc_arrive, fc_airship_return, fc_beast, fc_statues, fc_escape, veldt_cave_start, veldt_cave_shadow,
           veldt_cave_relm, thamasa_wor_map, narshe_mines_map, lete_river_start, lete_river, imperial_observation_post_map,
           sealed_gate_start, sealed_gate, sealed_gate_after,
           sealed_gate_map, serpent_trench_start, serpent_trench_cave, serpent_trench_cliff, serpent_trench, nikeah_ferry,
           phantom_train_start, phantom_train, south_figaro_cave_map, south_figaro_cave_start, south_figaro_cave,
           south_figaro_cave_ledge, south_figaro_cave_town_exit,
           doma_siege_start, doma_siege, phoenix_cave_entry, phoenix_cave_map, phoenix_cave, narshe_battle_map, narshe_lineups,
           narshe_battle_start, narshe_battle, opera_scripts, camp_scripts, moogle_defense_ask, moogle_defense_party,
           moogle_defense, event_timers, blackjack_deck, narshe_town, figaro_castle_map, figaro_throne_map, figaro_throne_wor_map, figaro_shops, thamasa_burning_map,
           esper_mountain_map, wor_figaro_stuck_map, kt_skip, kt_demon_drop, ebots_rock_fight_a, ebots_rock_fight_b, ebots_rock_a, ebots_rock_b, ebots_rock_evening,
           ebots_rock_chest, ebots_rock_teleporters, burning_house, mines_1f_map, whelk_start, whelk,
           quest_checkpoint_start, quest_checkpoint_south, quest_checkpoint_north, quest_zozo_clock, bum_rush_last,
           opera_performance, narshe_rooms, thamasa_shops, thamasa_strago_house, south_figaro_basement,
           story_music, story_scenes, phantom_train_scenes, doma_dream, tower_scenes, wor_scenes,
           thamasa_inn, phantom_forest_map, figaro_cave_siegfried]


# Lines WC removes that the PR gives no speaker (the user's Deck, 2026-11-12: "i'm gettting
# dialogue on the three stooges during doma dream and other places i shouldn't be getting
# ddialogue"). The plugin's story rule (WcEvents.SkipStoryLine) skips a line a character speaks
# and keeps one with no speaker as narration, but the PR leaves the speaker off many party and
# monster lines. tools/wc_scene_audit.py listed every speakerless line a WC game can reach; each
# below was matched to its SNES dialog and found inside code WC removes (its event module's
# Reserve(..., field.NOP()) or a scene it branches past). Kept as WC keeps them: questions and
# their answers (the moogle defense's optional three-parties explanation), signs and letters,
# puzzle text, and lines WC leaves in (Lone Wolf's "That's far enough!", the Phantom Train's
# "We'll have to detach the rear cars!", the collapsing house's "Please help him!", the burning
# house's "Huh!?", Thamasa's children, Gau's father's stove, Vector's guard, Kefka's Tower's
# weights, its three-parties tip).
WC_REMOVED_LINES = [
    # (script, line, WC's event module: the removed dialog)
    ("sc_e_0939", "E0939_00_537_a_01", "doma_wor.py: you must be wrexsoul"),
    ("sc_e_0792_1", "E0792_00_268_a_01", "phoenix_cave.py: the landing skips All right. We're going in!"),
    ("sc_e_0966_1", "E0792_00_268_a_01", "kefka_tower.py: kefka tower first landing scene"),
    ("sc_e_0966_4", "E0966_01_542_a_01", "kefka_tower.py: kefka tower the statues are up ahead"),
    ("sc_e_1002_1", "E1002_00_571_a_01", "kefka_tower.py: kefka tower welcome, friends"),
    ("sc_e_1002_1", "E1002_00_571_a_02", "kefka_tower.py: i knew you'd make it here"),
    ("sc_e_1002_1", "E1002_00_571_a_03", "kefka_tower.py: ultimate power, each party member's joy"),
    ("sc_e_1002_1", "E1002_00_571_a_07", "kefka_tower.py: ultimate power, each party member's joy"),
    ("sc_e_1002_1", "E1002_00_571_a_09", "kefka_tower.py: ultimate power, each party member's joy"),
    ("sc_e_1002_1", "E1002_00_571_a_10", "kefka_tower.py: ultimate power, each party member's joy"),
    ("sc_e_1002_1", "E1002_00_571_a_12", "kefka_tower.py: ultimate power, each party member's joy"),
    ("sc_e_1002_1", "E1002_00_571_a_27", "kefka_tower.py: kefka tower now for my next trick"),
    ("sc_e_1002_3", "E1002_00_571_a_30", "kefka_tower.py: kefka tower wor attack and pillar scenes"),
    ("sc_e_1002_3", "E1002_00_571_a_32", "kefka_tower.py: kefka tower wor attack and pillar scenes"),
    ("sc_e_1002_5", "E1002_00_571_a_34", "kefka_tower.py: shaking screen, its over kefka"),
    ("sc_e_0741", "E7041_00_488_a_01", "veldt_cave_wor.py: you're coming with us"),
    ("sc_e_0744_1", "E7044_00_492_a_02", "veldt_cave_wor.py: look at those wounds"),
    ("sc_e_0745_1", "E7044_00_492_a_02", "veldt_cave_wor.py: look at those wounds"),
    ("sc_e_0789", "E0789_00_496_a_01", "umaro_cave.py: what's with this carving"),
    ("sc_e_0789", "E0789_00_496_a_02", "umaro_cave.py: what's with this carving"),
    # the sweep of 2027-01-02 (every dialog of the original game's events that the seed's ROM no longer shows, against the
    # lines a WC game can reach here)
    ("sc_e_0301", "E0301_00_383_a_01", "zozo.py: dadaluma good day, gentle folks dialog"),
    ("sc_e_0202_1", "E0202_02_365_a_01", "phantom_train.py: phantom train ziegfried what a bag of wind"),
    ("sc_e_0329", "E0329_00_113_a_01", "opera_house_wob.py: ultros's first opera house note"),
    ("sc_e_0448_1", "E0448_00_408_a_01", "sealed_gate.py: sealed gate ninja i thought i had the monopoly"),
    ("sc_e_0637", "E0637_00_434_a_02", "collapsing_house.py: collapsing house child dialog"),
    ("sc_e_0998", "E0098_00_568_a_01", "kefka_tower.py: defeat the statues, and magical power will not disappear"),
    ("sc_e_0998", "E0098_00_568_a_02", "kefka_tower.py: defeat the statues, and magical power will not disappear"),
    ("sc_e_0998", "E0098_00_568_a_03", "kefka_tower.py: defeat the statues, and magical power will not disappear"),
    ("sc_e_0890", "E0890_00_519_a_01", "ancient_castle.py: even the queen was turned to stone"),
    ("sc_e_0890", "E0890_00_519_a_02", "ancient_castle.py: a tear comes from the stone"),
    ("sc_e_0890", "E0890_00_519_a_03", "ancient_castle.py: a tear comes from the stone"),
    ("sc_e_0539", "E0539_00_420_a_01", "burning_house.py: approach flame eater dialog"),
    ("sc_e_0735_1", "E0735_00_475_a_01", "mt_zozo.py: mountain view dialog"),
    ("sc_e_0735_1", "E0735_00_475_a_02", "mt_zozo.py: CYAN!! dialog"),
    ("sc_e_0735_1", "E0735_00_475_a_04", "mt_zozo.py: cyan runs back to room"),
    ("sc_e_0773", "E0773_00_446_a_02", "owzer_mansion.py: help that painting!!"),
    ("sc_e_0773", "E0773_00_446_a_04", "owzer_mansion.py: help that painting!!"),
    ("sc_e_0206", "E0206_00_356_a_01", "phantom_train.py: ghosts leave party event before the last two cars"),
    ("sc_e_0206", "E0206_00_356_a_02", "phantom_train.py: ghosts leave party event before the last two cars"),
    ("sc_e_0214", "E0214_00_356_a_01", "phantom_train.py: phantom train press this switch"),
    ("sc_e_0063", "E0063_00_345_a_01", "lete_river.py: heal party, here we go"),
    ("sc_e_0063", "E0063_00_345_a_03", "lete_river.py: lete river tutorial"),
    ("sc_e_0143_1", "E0065_00_347_a_01", "lete_river.py: lete river what is it?"),
    ("sc_e_0636", "E0636_00_201_a_05", "collapsing_house.py: enter collapsing house dialog"),
    ("sc_e_0636", "E0636_00_201_a_07", "collapsing_house.py: enter collapsing house dialog"),
    ("sc_e_0017_6", "E0018_00_318_a_03", "narshe_moogle_defense.py: There's a whole bunch of 'em + Kupo"),
    ("sc_e_0017_6", "E0018_00_318_a_05", "narshe_moogle_defense.py: Moogles! ... + Kupo!!!"),
    ("sc_e_0881", "E0881_00_486_a_01", "fanatics_tower.py: master kefka's treasure"),
    ("sc_e_0303", "E0303_00_395_a_01", "zozo.py: receive ramuh esper dialog"),
]


# The staging WC cuts along with its line: the script goes straight on, in a WC game. Without the line there is nothing left
# to step out for (the user, 2027-01-01: "in burning house, my party splits off for no reason and then comes back").
WC_REMOVED_STAGING = [
    # (script, from, goes on at, what is there, WC's event module: the scene)
    ("sc_e_0539", 1, 6, ("Call", "Encount"), "burning_house.py: approach flame eater dialog"),
    ("sc_npc_20421_3_2", 6, 3, ("Branch", "Msg"), "coliseum.py: coliseum npc shadow striker dialog (his other line instead)"),
    ("sc_e_0949", 1, 4, ("Call", "SetFlag"), "ebots_rock.py: ebots rock that's hidon!"),
    ("sc_e_0949", 5, 6, ("Call", "Exit"), "ebots_rock.py: ebots rock that's hidon!"),
    ("sc_e_0206", 1, 55, ("Call", "Exit"), "phantom_train.py: ghosts leave party event (WC deletes the event: no ghost ever joins)"),
]


def cut_removed_staging(out_root):
    """build()'s pass after cut_removed_lines: the scenes around those lines. Returns the files."""
    written = []
    for name, at, to, (first, then), why in WC_REMOVED_STAGING:
        for f in S.all_paths(name):
            built = os.path.join(out_root, *os.path.relpath(f, P.VANILLA).replace("\\", "/").split("/"))
            sc = S.load_path(built if os.path.exists(built) else f)
            ms = sc["Mnemonics"]
            assert ms[at]["mnemonic"] == first and ms[to]["mnemonic"] == then, f"{name}[{at}..{to}] changed ({why})"
            wc_jump(sc, at, to - 1, f"wc_removed_staging_{at}")
            written.append(S.save_path(sc, out_root, f))
    return written


def cut_removed_lines(out_root):
    """build()'s last pass: in a WC game each WC_REMOVED_LINES line doesn't show, in every copy
    of its script (the port's own copy where a check already changed it). Returns the files."""
    by_script = {}
    for name, key, _ in WC_REMOVED_LINES:
        by_script.setdefault(name, []).append(key)
    written = []
    for name, keys in by_script.items():
        found = set()
        for f in S.all_paths(name):
            rel_ = os.path.relpath(f, P.VANILLA).replace("\\", "/")
            built = os.path.join(out_root, *rel_.split("/"))
            sc = S.load_path(built if os.path.exists(built) else f)
            ms = sc["Mnemonics"]
            ats = [n for n, m in enumerate(ms) if m["mnemonic"] == "Msg" and m["operands"]["sValues"][0] in keys]
            if not ats:
                continue
            for at in ats:
                found.add(ms[at]["operands"]["sValues"][0])
                skip_at(sc, at, f"wc_removed_line_{at}")
            written.append(S.save_path(sc, out_root, f))
        assert found == set(keys), f"{name}: WC-removed lines not found: {sorted(set(keys) - found)}"
    return written


def build(out_root):
    """Write every changed script under out_root at its vanilla relative path; returns the paths."""
    written = []
    for make in SCRIPTS:
        made = make()
        if isinstance(made, list):          # [(script, vanilla file)]: every copy of a scene
            for sc, f in made:
                written.append(S.save_path(sc, out_root, f))
        else:
            S.save(made, out_root)
            written.append(S.rel(made["Name"]))
    written += [r for r in cut_removed_lines(out_root) if r not in written]
    written += [r for r in cut_removed_staging(out_root) if r not in written]
    # Arvis's existing ev_e_0017 puppet in his house is scene-only in vanilla. Make that copy
    # talkable and point it at sc_e_0017_5, whose WC branch is the moogle-defense offer.
    arvis = os.path.join(P.VANILLA, "map_20011", "Assets", "GameAssets", "Serial", "Res", "Map",
                         "Map_20011", "Map_20011_14", "ev_e_0017.json")
    layer = json.load(open(arvis, encoding="utf-8"))
    entities = [o for group in layer["layers"] for o in group.get("objects", [])
                if any(p.get("name") == "entity_id" and p.get("value") == 12 for p in o.get("properties", []))]
    assert len(entities) == 1, "Arvis's Narshe-house entity changed"
    props = {p["name"]: p for p in entities[0]["properties"]}
    assert props["action_id"]["value"] == 0 and props["script_id"]["value"] == 0, "Arvis's talk state changed"
    props["action_id"]["value"] = 2
    props["script_id"]["value"] = 39                         # sc_e_0017_5
    rel = os.path.relpath(arvis, P.VANILLA).replace("\\", "/")
    dest = os.path.join(out_root, *rel.split("/"))
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    with open(dest, "w", encoding="utf-8") as f:
        json.dump(layer, f, ensure_ascii=False, separators=(",", ":"))
    if rel not in written:
        written.append(rel)

    # The SNES has one Kohlingen inn in both worlds; the PR duplicated it. Put the same Shadow
    # and Interceptor check layer in the WoR copy under that map's existing layer name, replacing
    # its vanilla Setzer recruitment actor. Keeping entity ids 1/2 lets sc_e_0285's puppet calls
    # work unchanged in either copy.
    src = os.path.join(P.VANILLA, "map_20131", "Assets", "GameAssets", "Serial", "Res", "Map",
                       "Map_20131", "Map_20131_1", "ev_e_0285.json")
    layer = json.load(open(src, encoding="utf-8"))
    layer["name"] = "ev_e_0681"
    # Map 263's default layer already uses field entity id 2 (its point-in). The WoB layer uses
    # ids 1/2, so move Shadow to the next free id or the engine silently drops him.
    for group in layer["layers"]:
        for obj in group.get("objects", []):
            props = {p["name"]: p for p in obj.get("properties", [])}
            script = props.get("script_id", {}).get("value")
            if script == 313:
                props["entity_id"]["value"] = 9
                props["script_id"]["value"] = 709              # this map's local sc_e_0681
            elif script == 315:
                props["action_id"]["value"] = 0                 # no sc_e_0285 dog script here
                props["script_id"]["value"] = 0
    rel = "map_20381/Assets/GameAssets/Serial/Res/Map/Map_20381/Map_20381_1/ev_e_0681.json"
    dest = os.path.join(out_root, *rel.split("/"))
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    with open(dest, "w", encoding="utf-8") as f:
        json.dump(layer, f, ensure_ascii=False, separators=(",", ":"))
    if rel not in written:
        written.append(rel)

    # WC's ghost merchant in the Phantom Forest (phantom_forest_map places its layer)
    written += [r for r in ghost_shop_files(out_root) if r not in written]
    written += [r for r in burning_house_wake_files(out_root) if r not in written]
    written += [r for r in wor_throne_files(out_root) if r not in written]
    written += [r for r in fanatics_tower_trigger_files(out_root) if r not in written]
    written += [r for r in zozo_drunk_files(out_root) if r not in written]
    written += [r for r in mt_zozo_person_files(out_root) if r not in written]
    S.require_continuations(out_root, S.field_scripts(out_root, written))
    return written


CHARACTER_IDS = {"Terra": 1, "Locke": 2, "Cyan": 3, "Shadow": 4, "Edgar": 5, "Sabin": 6, "Celes": 7, "Strago": 8,
                 "Relm": 9, "Setzer": 10, "Mog": 11, "Gau": 12, "Gogo": 13, "Umaro": 14}


def track_list(wc_dir):
    """WC's Track menu: every check of WC (its constants/objectives/condition_bits.py) with its
    gate character (constants/gates.py), our done flag (-1: not in the PR port yet) and where it is
    on the world maps (wc_places.py: the minimap's marks)."""
    import re
    import wc_places
    bits = open(os.path.join(wc_dir, "constants", "objectives", "condition_bits.py"), encoding="utf-8").read()
    start = bits.index("check_bit")
    names = re.findall(r'NameBit\("([^"]+)"', bits[start:bits.index("]", start)])
    gates_src = open(os.path.join(wc_dir, "constants", "gates.py"), encoding="utf-8").read()
    gate_of = {}
    for who, body in re.findall(r'"(\w*)"\s*:\s*\[(.*?)\]', gates_src, re.S):
        for n in re.findall(r'"([^"]+)"', body):
            gate_of[n] = CHARACTER_IDS.get(who, 0)
    flag_of = {TRACK_NAMES[k]: CHECK_FLAGS[k] for k in TRACK_NAMES}
    unknown = set(flag_of) - set(names)
    assert not unknown, f"TRACK_NAMES not in WC's checks: {unknown}"
    key_of = {TRACK_NAMES[k]: k for k in TRACK_NAMES}
    table = wc_places.points()
    return [{"name": n, "gate": gate_of.get(n, 0), "flag": flag_of.get(n, -1),
             "places": wc_places.resolve(key_of[n], table) if n in key_of else []} for n in names]


def write_track(path, wc_dir):
    import json
    lst = track_list(wc_dir)
    with open(path, "w", encoding="utf-8") as f:
        json.dump({"checks": lst, "ported": sum(1 for c in lst if c["flag"] >= 0)}, f, indent=1)
    return lst


def write_messages(out_root, message_path):
    """WC's text as Magicite message files (merged by key into the game's): story_mes_en with
    MESSAGES, story_cha_en with an empty speaker for each; returns {file: path} for the keys file."""
    files = {"story_mes_en": MESSAGES, "story_cha_en": {k: "" for k in MESSAGES}}
    out = {}
    for name, lines in files.items():
        path = os.path.join(out_root, "message", *message_path.split("/"), name + ".txt")
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8", newline="") as f:
            for k in sorted(lines):
                f.write(f"{k}\t{lines[k]}\r\n")
        out[name] = f"{message_path}/{name}"
    return out


if __name__ == "__main__":
    out = os.path.abspath(sys.argv[1])
    for rel in build(out):
        print(rel)
