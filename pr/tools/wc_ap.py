"""Archipelago (multiworld) seeds for the Worlds Collide port: the player's .apff6wc patch -> a WC seed.

The FF6 Worlds Collide apworld ("Final Fantasy 6 Worlds Collide", bigmalletman / Rosalie-A's
Archipelago fork, https://bigmalletman.com/dl/ff6wc.apworld) is used unchanged. Its patch file
(.apff6wc, a zip) carries:
  archipelago.json   {"server", "player", "player_name", "game", ...} (APContainer's manifest)
  gen_data.json      {"flag_string": [WC flags...], "locations": {AP location name: item name}}
On the SNES its client runs the apworld's modified WC (`-ap placements`) to make a ROM whose checks
give the multiworld's items. Here wc_seed.py makes the seed from the same flags with our WC 1.4.3,
then finish() replaces each check's rewards with the placements (this module), and the plugin
(WcArchipelago.cs) talks to the server: checks out as LocationChecks, other players' items in.

What a placement becomes (the apworld's own event/event_reward.py choose_reward):
  one of our characters / espers / items  -> that reward, given by the check as WC would
  "Archipelago Item"                      -> ["ap", 0]: someone else's item (the plugin names it)
Treasuresanity (chests as locations) isn't ported yet: such a patch is refused with a message.
"""
import json
import os
import zipfile

GAME = "Final Fantasy 6 Worlds Collide"

# the apworld's location_equivalences.json: WC event name -> its AP locations, by reward index
# (Event.add_reward order = WC's reward1, reward2 ... order, the order wc_seed.event_rewards keeps)
EQUIVALENCES = {
    "Ancient Castle": ["Ancient Castle"],
    "Auction House": ["Auction House 10kGP", "Auction House 20kGP"],
    "Baren Falls": ["Baren Falls"],
    "Burning House": ["Burning House"],
    "Collapsing House": ["Collapsing House"],
    "Daryl's Tomb": ["Daryl's Tomb"],
    "Doma WOB": ["Doma Castle Siege"],
    "Doma WOR": ["Wrexsoul", "Doma Castle Throne", "Dream Stooges"],
    "Doom Gaze": ["Doom Gaze"],
    "Ebot's Rock": ["Ebot's Rock"],
    "8 Dragons": ["Ice Dragon", "Storm Dragon", "Dirt Dragon", "Gold Dragon", "Skull Dragon", "Blue Dragon",
                  "Red Dragon", "White Dragon"],
    "Esper Mountain": ["Esper Mountain"],
    "Fanatic's Tower": ["MagiMaster", "Gem Box"],
    "Figaro Castle WOB": ["Figaro Castle Throne"],
    "Figaro Castle WOR": ["Figaro Castle Basement"],
    "Floating Continent": ["Imperial Air Force", "AtmaWeapon", "Nerapa"],
    "Gau Father House": ["Gau Father House"],
    "Imperial Camp": ["Imperial Camp"],
    "Kefka's Tower": ["Atma"],
    "Kohlingen": ["Kohlingen"],
    "Lete River": ["Lete River"],
    "Lone Wolf": ["Lone Wolf 1", "Lone Wolf 2"],
    "Magitek Factory": ["Ifrit and Shiva", "Number 024", "Cranes"],
    "Mobliz WOR": ["Mobliz"],
    "Mt. Kolts": ["Mt. Kolts"],
    "Mt. Zozo": ["Mt. Zozo"],
    "Narshe Battle": ["Kefka at Narshe"],
    "Narshe Moogle Defense": ["Narshe Moogle Defense"],
    "Narshe WOR": ["Narshe Weapon Shop 1", "Narshe Weapon Shop 2"],
    "Opera House": ["Opera House"],
    "Owzer Mansion": ["Owzer Mansion"],
    "Phantom Train": ["Phantom Train"],
    "Phoenix Cave": ["Phoenix Cave"],
    "Sealed Gate": ["Sealed Gate"],
    "Serpent Trench": ["Serpent Trench"],
    "South Figaro": ["South Figaro"],
    "South Figaro Cave": ["South Figaro Cave"],
    "Tritoch": ["Tritoch"],
    "Tzen": ["Tzen Thief"],
    "Umaro's Cave": ["Umaro's Cave"],
    "Veldt": ["Veldt"],
    "Veldt Cave WOR": ["Veldt Cave"],
    "Whelk": ["Whelk"],
    "Zone Eater": ["Gogo's Cave"],
    "Zozo": ["Zozo"],
}

CHARACTERS = ["Terra", "Locke", "Cyan", "Shadow", "Edgar", "Sabin", "Celes", "Strago", "Relm", "Setzer",
              "Mog", "Gau", "Gogo", "Umaro"]   # WC's character ids 0..13 (status id = id + 1)
REMOTE = "Archipelago Item"


class ApError(Exception):
    pass


def read_patch(path):
    """(manifest, flags list, locations dict) from a .apff6wc"""
    try:
        with zipfile.ZipFile(path) as z:
            manifest = json.loads(z.read("archipelago.json").decode("utf-8"))
            gen = json.loads(z.read("gen_data.json").decode("utf-8"))
    except (OSError, KeyError, zipfile.BadZipFile, ValueError) as e:
        raise ApError(f"not an Archipelago FF6WC patch ({e})")
    if manifest.get("game") != GAME:
        raise ApError(f"the patch is for {manifest.get('game')!r}, not {GAME}")
    return manifest, [f for f in gen["flag_string"] if f], dict(gen["locations"])


def split_flags(flags):
    """The apworld's flags as one string for our WC, and the espers its -sen (starting espers by
    WC esper index, the apworld's own flag; our WC 1.4.3 has no -sen) names. Values given as
    "-sc1=locke" stay as typed (WC's argparse takes both)."""
    out, sen, i = [], [], 0
    while i < len(flags):
        f = flags[i]
        if f == "-sen" or f.startswith("-sen="):
            value = f[5:] if f.startswith("-sen=") else (flags[i + 1] if i + 1 < len(flags) else "")
            sen = [int(x) for x in value.split(",") if x.strip().isdigit()]
            i += 1 if f.startswith("-sen=") else 2
            continue
        out.append(f)
        i += 1
    return " ".join(out), sen


def check_supported(locations):
    """Treasuresanity puts chests in the pool (their keys are WC chest ids): not ported yet"""
    chests = [k for k in locations if k.isdigit()]
    if chests:
        raise ApError(f"Treasuresanity isn't supported on the Pixel Remaster yet ({len(chests)} chests are "
                      "locations): generate with Treasuresanity off")


def reward_table(wc_dir):
    """every item name the apworld can place -> [kind, PR id] (characters by status id, espers and
    items by content id), from WC's own name tables"""
    import importlib.util
    import idmap as M

    def load(name):
        spec = importlib.util.spec_from_file_location("wcap_" + name.replace("/", "_"),
                                                      os.path.join(wc_dir, *name.split("/")) + ".py")
        m = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(m)
        return m

    items = load("constants/items")
    espers = load("constants/espers")
    table = {}
    for i, n in enumerate(CHARACTERS):
        table[n] = ["character", i + 1]
    for i, n in espers.id_esper.items():
        table["Ragnarok Esper" if n == "Ragnarok" else n] = ["esper", M.esper_content(i)]
    for n, i in items.name_id.items():
        if n in table or i == 255:
            continue
        c = M.item_content(i)
        if c:
            table["Ragnarok Sword" if n == "Ragnarok" else n] = ["item", c]
    return table


def reward_for(item, table):
    if item is None or item == REMOTE:
        return ["ap", 0]
    r = table.get(item)
    return list(r) if r else ["ap", 0]


def finish(out, patch, manifest, locations, sen, wc_dir):
    """Rewrites out/wc_seed.json for the multiworld: every check's rewards from the placements, the
    -sen espers at the start, and an "archipelago" section the plugin reads (slot, server, which AP
    location each check's reward is, our own items placed here, names -> rewards for items received)."""
    import idmap as M
    path = os.path.join(out, "wc_seed.json")
    info = json.load(open(path, encoding="utf-8"))
    table = reward_table(wc_dir)
    where = {}
    missing = []
    for c in info.get("checks", []):
        names = EQUIVALENCES.get(c["event"])
        if not names:
            continue
        rewards = []
        for n, name in enumerate(names):
            if name not in locations:
                missing.append(name)
            rewards.append(reward_for(locations.get(name), table))
            where[name] = [c["module"], n]
        c["rewards"] = rewards
    start = info.setdefault("start", {})
    espers = start.setdefault("espers", [])
    for e in sen:
        content = M.esper_content(e)
        if content and content not in espers:
            espers.append(content)
    info["archipelago"] = {
        "game": GAME,
        "slot": manifest.get("player_name", ""),
        "player": manifest.get("player", 0),
        "server": manifest.get("server", "") or "",
        "patch": os.path.basename(patch),
        "locations": where,
        "local": {k: v for k, v in locations.items() if k in where and v != REMOTE},
        "items": table,
    }
    with open(path, "w", encoding="utf-8") as f:
        json.dump(info, f, indent=1)
    return where, missing
