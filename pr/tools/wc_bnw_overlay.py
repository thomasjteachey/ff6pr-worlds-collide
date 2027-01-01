"""Brave New World's combat data over a Worlds Collide seed (WC's -bnw flag, "Use BNW rules"; the user, 2026-12-10).

  .venv/Scripts/python tools/wc_bnw_overlay.py make [BNW_PACKAGE]
      The whole -bnw data, afresh, into build/wc-bnw/bnw: both steps below from a BNW player package (its zip, or the
      folder it unpacks to). Without one: BNW_PACKAGE, else BNW's newest GitHub release. The packager runs this for
      every Worlds Collide package (modkit.json, post_plugin_build), so its data is never an older release's.
      Without access to BNW's releases, BNW_PACKAGE can be a Worlds Collide release (its zip, or the
      folder it unpacks to): its finished -bnw data is taken as it is, and no BNW ROM is needed.
  .venv/Scripts/python tools/wc_bnw_overlay.py build BNW_MAGICITE BNW_DATA_JSON OUT_DIR
      BNW's Magicite folder (a BNW release as installed) and its plugin's bnw_data.json -> OUT_DIR, the folder WC
      ships as BepInEx/WorldsCollide/bnw/: bnw_data.json (BNW's rules in the plugin), overlay.json (every cell of
      the combat tables and every system text line BNW changed from vanilla) and ai/<slot>.json (BNW's monster AI).
  .venv/Scripts/python tools/wc_bnw_overlay.py monsters VANILLA_ROM BNW_ROM OUT_DIR
      -> OUT_DIR/monsters.json: what WC's monster flags read that BNW's tables don't hold, taken once from BNW's
      SNES ROM on the development PC (no ROM data ships, only these facts): each monster's "can't run" bit (the
      PR keeps escapes on the battle party, which stays WC's), the monsters with a name (WC's loot shuffles take
      only those) and each monster's special attack (the PR ability; -rnc gives Nightshade's Rage its special).
  wc_seed.py calls apply(port_dir, bnw_dir, log) after the port when the seed's flags have -bnw.

What BNW's wins (the cells BNW changed; a row BNW added comes whole): monsters, their pictures (monster_asset_id and
BNW's monster_asset rows: the pictures themselves are made from the player's game by WC's plugin, BnwHost.Options.ImageDir
-> BnwMonsterImages, into WC's Magicite folder), their AI scripts,
spells and other abilities, Rage/Dance/Sketch picks, items, weapons, armor, statuses, the function, attribute,
condition, content-flag and job groups those rows point to, item and spell names and descriptions, character base
stats (not starting gear), HP/MP growth, the EXP table, game constants and learning. WC's stay: formations and
encounter sets (monster_party, monster_set), shops (product), maps, events, commands (job assignment is
character_status / the seed's), starting gear and the AI of the fights BNW stages its own way (STAGED). BNW's AI for Gau's stand-in after a Leap (sc_ai_549_Gau: he can't be
scared off) isn't a combat rule and isn't in: the AI slots here are BNW's monster scripts (3000 + slot); Rages are
ability / monster rows, which are.
"""
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import kitpath  # noqa: E402,F401  (the modding kit's tools, when it's this repository's kit/ submodule)

MASTER = "master/Assets/GameAssets/Serial/Data/Master"
MESSAGE = "message/Assets/GameAssets/Serial/Data/Message"
AI_DIR = "monster_ai/Assets/GameAssets/Serial/Res/Battle/MonsterAI"
AI_BASE = 3000          # monster_ai_script id of AI slot 0 (the porter's shims)

# table -> the columns BNW's values replace (None: every column)
TABLES = {
    "ability": None, "ability_random_group": None, "armor": None, "weapon": None, "item": None,
    "attribute_group": None, "condition": None, "condition_group": None, "function_group": None,
    "content": None, "content_flag_group": None, "job_group": None,
    "monster": None, "monster_ai_script": None, "monster_asset": None, "monster_flag_group": None,
    "growth_curve": None, "exp_table": None, "game_constant_int": None, "learning": None,
    "character_status": {"hp", "mp", "strength", "vitality", "agility", "magic", "attack", "defense",
                         "evasion_rate", "ability_defense", "magic_evasion_rate"},
}
NOT_COLUMNS = {}

# Fights BNW stages with a formation or scene of its own, which WC's seeds don't have: these monsters (SNES ids) keep
# the seed's AI slot, and BNW's script for them is taken off the plugin's list.
#   302 Ultros on Esper Mountain: BNW's four-slot formation 0x17D; he falls to Sketch alone, once Relm has come. WC takes
#       Relm's arrival out (wc_events.ultros_battles), so a party without Sketch could never end the fight.
#   13, 359 Wrexsoul and the Soulblazers: BNW's formation 0x15C (WC's has vanilla's Wrexsoul, 290).
#   371 Kefka against Leo: a story scene.
STAGED = (13, 302, 359, 371)

# battle_effect_asset rows BNW changed go in as new rows, this far past BNW's ids, and the rows that name them follow:
# only a -bnw seed has the table, and a normal seed played after it in the same session wouldn't put a changed row back.
# WcBnwRules.SwitchLooks gives them BNW's looks at the same offset.
EFFECT_OFFSET = 10000
EFFECT_COLUMNS = {"ability": ("battle_effect_asset_id",), "item": ("battle_effect_asset_id",),
                  "weapon": ("battle_effect_asset_id",)}


def own_effects(tables, van, theirs, full):
    """BNW's changed battle_effect_asset rows as new ones in `tables`, with their references. van, theirs: the table;
    full: {table of EFFECT_COLUMNS: BNW's whole table} (a row may name the effect as the game's own does: no change)"""
    changed = {rid for rid, row in theirs.rows.items() if row != van.rows.get(rid)}
    if not changed:
        return
    tables["battle_effect_asset"] = {str(rid + EFFECT_OFFSET): dict(theirs.rows[rid], id=str(rid + EFFECT_OFFSET))
                                     for rid in sorted(changed)}
    for t, cols in EFFECT_COLUMNS.items():
        for rid, row in full[t].rows.items():
            for c in cols:
                if str(row.get(c) or "").isdigit() and int(row[c]) in changed:
                    tables.setdefault(t, {}).setdefault(str(rid), {})[c] = str(int(row[c]) + EFFECT_OFFSET)


# BNW's own monster_flag_group rows and groups, moved up by this much: any seed's port makes new groups from the first
# free id, and a normal seed played after a -bnw one in the same session would find BNW's rows in its groups.
FLAG_GROUP_OFFSET = 1000


def own_flag_groups(tables, van):
    """BNW's new monster_flag_group rows moved by FLAG_GROUP_OFFSET, the monsters' references with them. van: the game's
    table. A row or group the game has stays."""
    groups = {int(r["group_id"]) for r in van.rows.values()}

    def moved(g):
        return str(g if int(g) in groups else int(g) + FLAG_GROUP_OFFSET)
    rows = tables.get("monster_flag_group", {})
    assert not set(map(int, rows)) & set(van.rows), "a changed flag group of the game's: carry it as a new group"
    tables["monster_flag_group"] = {
        str(int(rid) + FLAG_GROUP_OFFSET): dict(row, id=str(int(rid) + FLAG_GROUP_OFFSET), group_id=moved(row["group_id"]))
        for rid, row in rows.items()}
    for row in tables.get("monster", {}).values():
        if int(row.get("monster_flag_group_id") or 0):
            row["monster_flag_group_id"] = moved(row["monster_flag_group_id"])


def drop_staged(tables, slots, data):
    """The seed's own AI for STAGED's monsters: no BNW slot, script row, script id or place on the plugin's list.
    -> the slots left; `tables` and `data` (bnw_data.json) are changed in place"""
    for e in STAGED:
        tables.get("monster_ai_script", {}).pop(str(AI_BASE + e), None)
        tables.get("monster", {}).get(str(e + 1), {}).pop("script_id", None)
    ai = data.get("snes_ai") or {}
    if "plugin" in ai:
        ai["plugin"] = [e for e in ai["plugin"] if int(e) not in STAGED]
    return [s for s in slots if s not in STAGED]


def say(text):
    print(f"{os.path.basename(__file__)[:-3]}: {text}")


def build(magicite, data_json, out):
    import prdata as P
    os.makedirs(out, exist_ok=True)
    tables = {}
    for t, cols in TABLES.items():
        path = os.path.join(magicite, *MASTER.split("/"), t + ".csv")
        if not os.path.exists(path):
            continue
        van = P.Table(t)
        new = P.Table(t, open(path, encoding="utf-8", newline="").read())
        rows = {}
        for rid, row in new.rows.items():
            old = van.rows.get(rid)
            keep = [c for c in new.columns if (cols is None or c in cols) and c not in NOT_COLUMNS.get(t, ())]
            if old is None:
                rows[str(rid)] = {c: row.get(c) for c in new.columns}
            else:
                d = {c: row.get(c) for c in keep if row.get(c) != old.get(c)}
                if d:
                    rows[str(rid)] = d
        if t == "character_status":
            # a character BNW leaves out (Gogo: 0 HP, 0 MP there) keeps the seed's stats: WC can still recruit them
            gone = [rid for rid, row in new.rows.items() if row.get("hp") in ("0", 0)]
            for rid in gone:
                rows.pop(str(rid), None)
            if gone:
                print(f"wc_bnw_overlay: characters BNW leaves out keep the seed's stats: {gone}")
        tables[t] = rows

    def whole(t):
        """BNW's whole table: the game's with the rows of BNW's folder"""
        table = P.Table(t)
        path = os.path.join(magicite, *MASTER.split("/"), t + ".csv")
        if os.path.exists(path):
            with open(path, encoding="utf-8", newline="") as f:
                table.rows.update(P.Table(t, f.read()).rows)
        return table
    own_effects(tables, P.Table("battle_effect_asset"), whole("battle_effect_asset"), {t: whole(t) for t in EFFECT_COLUMNS})
    own_flag_groups(tables, P.Table("monster_flag_group"))
    with open(data_json, encoding="utf-8") as f:
        data = json.load(f)
    # monster AI: BNW's slot files (sc_ai_<prefix>_NNN, slot NNN = monster_ai_script id - 3000), renamed to the seed's
    ai_src = os.path.join(magicite, *AI_DIR.split("/"))
    ai_out = os.path.join(out, "ai")
    shutil.rmtree(ai_out, ignore_errors=True)
    os.makedirs(ai_out)
    slots = []
    for rid, row in P.Table("monster_ai_script", open(os.path.join(magicite, *MASTER.split("/"), "monster_ai_script.csv"),
                                                      encoding="utf-8", newline="").read()).rows.items():
        name = row.get("script_name") or ""
        src = os.path.join(ai_src, name + ".json")
        if rid >= AI_BASE and rid - AI_BASE not in STAGED and os.path.exists(src):
            slot = rid - AI_BASE
            shutil.copyfile(src, os.path.join(ai_out, f"{slot:03d}.json"))
            slots.append(slot)
    slots = drop_staged(tables, slots, data)
    # system text: every line BNW changed or added
    msgs = {}
    path = os.path.join(magicite, *MESSAGE.split("/"), "system_en.txt")
    if os.path.exists(path):
        van = P.messages("system", "en")
        with open(path, encoding="utf-8") as f:
            for line in f:
                line = line.rstrip("\r\n")
                if "\t" in line:
                    k, v = line.split("\t", 1)
                    if van.get(k) != v:
                        msgs[k] = v
    with open(os.path.join(out, "bnw_data.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, indent=1)
    with open(os.path.join(out, "overlay.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"_doc": "BNW's combat data over a WC seed (tools/wc_bnw_overlay.py)", "ai_slots": sorted(slots),
                   "tables": tables, "messages": msgs}, f, ensure_ascii=False, separators=(",", ":"))
    n = sum(len(r) for r in tables.values())
    say(f"{n} rows in {len(tables)} tables, {len(slots)} AI scripts, {len(msgs)} text lines -> {out}")


def monsters(van_rom, rom, out):
    """monsters.json (see the module's doc) from the vanilla and BNW SNES ROMs."""
    import ff6snes as S
    import port_specials
    van, new = S.Rom(van_rom), S.Rom(rom)
    ev, eb = S.enemies(van), S.enemies(new)
    specials = {}
    for e in range(384):
        a = port_specials.special_of(van, new, e)
        if a is not None:
            specials[str(e)] = int(a)
    data = {"_doc": "BNW's monster facts for WC's -bnw (tools/wc_bnw_overlay.py monsters): SNES monster ids",
            "no_run": {"vanilla": [e.id for e in ev if e.raw[19] & 0x08], "bnw": [e.id for e in eb if e.raw[19] & 0x08]},
            "named": [e for e in range(384) if not S.blank_enemy(new, e)],
            "specials": specials}
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, "monsters.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, separators=(",", ":"))
    print(f"wc_bnw_overlay: monsters.json: {len(data['no_run']['bnw'])} can't-run monsters (vanilla "
          f"{len(data['no_run']['vanilla'])}), {len(data['named'])} named, {len(specials)} specials -> {out}")


# The port's own new rows that the overlay's new rows would land on (the overlay pastes by id; ids past the game's
# are new rows on both sides): moved past both before the overlay goes in, every reference to them in the port's
# rows following. Membership tables (rows of group_id + member) move colliding rows, and a group id both made with
# different members; row tables move the row. Columns that hold each table's ids (a function's value1 holds a
# condition group for functions 10 / 12 and a random ability group for 46).
GROUP_TABLES = {"condition_group": "condition_id", "attribute_group": "attribute_id",
                "content_flag_group": "content_flag_id", "ability_random_group": "ability_id"}
ROW_TABLES = ("function_group", "job_group")
REFS = {
    "condition_group": ({"condition_group_id", "wear_condition_group_id", "additional_condition_group_id",
                         "resistance_condition", "initial_condition", "initial_condition_group",
                         "erase_condition_group_id"}, {10, 12}),
    "attribute_group": ({"attribute_group_id", "resistance_attribute", "weak_attribute", "attack_attribute"}, set()),
    "content_flag_group": ({"content_flag_group_id"}, set()),
    "ability_random_group": ({"ability_random_group_id", "p_use_ability_random_group_id",
                              "release_ability_random_group_id", "rage_ability_random_group_id"}, {46}),
    "function_group": ({"menu_function_group_id", "battle_function_group_id", "wear_function_group_id"}, set()),
    "job_group": ({"equip_job_group_id", "use_job_group_id"}, set()),
}
REF_TABLES = ("ability", "armor", "weapon", "item", "monster", "character_status", "condition", "command", "job",
              "function_group")


def relocate(tables, ov, log=lambda m: None):
    """Move the port's new rows (and groups) that collide with the overlay's new ones; tables: {name: (Table,
    changed rows)}, the port's. Returns {table: {old id: new id}} (group ids for membership tables)."""
    import prdata as P
    moved = {}
    for t in list(GROUP_TABLES) + list(ROW_TABLES):
        if t not in tables or t not in ov["tables"]:
            continue
        table, changed = tables[t]
        van = P.Table(t)
        vmax = max(van.rows)
        ovt = ov["tables"][t]
        ov_new = {int(k) for k in ovt if int(k) > vmax}
        port_new = {r for r in changed if r > vmax and r in table.rows}
        if not (ov_new & port_new) and t in ROW_TABLES:
            continue
        top = max([vmax] + list(ov_new) + list(table.rows))
        if t in ROW_TABLES:
            ren = {}
            for r in sorted(ov_new & port_new):
                old = {c: table.rows[r].get(c) for c in table.columns if c != "id"}
                if all(str(ovt[str(r)].get(c)) == str(v) for c, v in old.items() if c in ovt[str(r)]):
                    continue        # the same row on both sides
                top += 1
                table.rows[top] = dict(table.rows[r], id=str(top))
                changed.add(top)
                ren[r] = top
        else:
            member = GROUP_TABLES[t]
            vg = max(int(r["group_id"]) for r in van)
            port_groups, ov_groups = {}, {}
            for r in port_new:
                port_groups.setdefault(int(table.rows[r]["group_id"]), set()).add(table.rows[r][member])
            for k in ov_new:
                ov_groups.setdefault(int(ovt[str(k)]["group_id"]), set()).add(ovt[str(k)][member])
            gtop = max([vg] + list(port_groups) + list(ov_groups) +
                       [int(r["group_id"]) for r in table.rows.values()])
            ren = {}
            for g in sorted(set(port_groups) & set(ov_groups)):
                if g > vg and port_groups[g] != ov_groups[g]:
                    gtop += 1
                    ren[g] = gtop
            rows_moved = 0
            for r in sorted(port_new):
                row = table.rows[r]
                g = int(row["group_id"])
                if r in ov_new or g in ren:
                    if r in ov_new:
                        top += 1
                        new = top
                        rows_moved += 1
                    else:
                        new = r
                    table.rows[new] = dict(row, id=str(new), group_id=str(ren.get(g, g)))
                    changed.add(new)
            if ren or rows_moved:
                log(f"bnw: {t}: {rows_moved} of the port's rows moved past the overlay's, groups {ren}")
        if not ren:
            continue
        moved[t] = ren
        cols, funcs = REFS[t]
        n = 0
        for name in REF_TABLES:
            if name not in tables:
                continue
            rt, rch = tables[name]
            for rid in sorted(rch):
                row = rt.rows.get(rid)
                if row is None:
                    continue
                for c in rt.columns:
                    v = row.get(c)
                    hit = c in cols or (funcs and c.endswith("_value1") and c.startswith("function")
                                        and row.get(c[:-len("_value1")] + "_id") in {str(f) for f in funcs})
                    if hit and v not in (None, "") and str(v).lstrip("-").isdigit() and int(v) in ren:
                        row[c] = str(ren[int(v)])
                        n += 1
        log(f"bnw: {t}: the port's {sorted(ren)} -> {[ren[k] for k in sorted(ren)]} ({n} references)")
    return moved


def apply(port_dir, data_dir, log=lambda m: None):
    """BNW's combat data into a seed's port folder (its partial tables, text and AI files). Returns a summary."""
    import seed_live
    ov = json.load(open(os.path.join(data_dir, "overlay.json"), encoding="utf-8"))
    master = os.path.join(port_dir, *seed_live.MASTER_PATH.split("/"))
    os.makedirs(master, exist_ok=True)
    # the port's new rows the overlay's would land on: moved first (their references with them)
    port_tables = {}
    for t in set(GROUP_TABLES) | set(ROW_TABLES) | set(REF_TABLES):
        path = os.path.join(master, t + ".csv")
        if os.path.exists(path):
            port_tables[t] = seed_live.full_table(t, path)
    moved = relocate(port_tables, ov, log)
    for t, (table, changed) in port_tables.items():
        if not moved:
            break
        with open(os.path.join(master, t + ".csv"), "w", encoding="utf-8", newline="") as f:
            f.write(table.to_csv(sorted(changed)))
    # the seed's AI slot files: the name the seed mod's folder ships for each slot
    slot_files = seed_live.ai_files()
    ai_names = {}
    for slot in ov["ai_slots"]:
        if slot >= len(slot_files):
            log(f"bnw: AI slot {slot} past the seed's {len(slot_files)}: left out")
            continue
        rel = slot_files[slot]
        dest = os.path.join(port_dir, *rel.split("/"))
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        shutil.copyfile(os.path.join(data_dir, "ai", f"{slot:03d}.json"), dest)
        ai_names[AI_BASE + slot] = os.path.splitext(os.path.basename(rel))[0]
    counts = {}
    for t, rows in ov["tables"].items():
        path = os.path.join(master, t + ".csv")
        table, changed = seed_live.full_table(t, path)
        for sid, d in rows.items():
            rid = int(sid)
            row = dict(table.rows.get(rid) or {c: "" for c in table.columns})
            row.update({c: v for c, v in d.items() if c in table.columns})
            if t == "monster_ai_script" and rid in ai_names:
                row["script_name"] = ai_names[rid]
            table.rows[rid] = row
            changed.add(rid)
        with open(path, "w", encoding="utf-8", newline="") as f:
            f.write(table.to_csv(sorted(changed)))
        counts[t] = len(rows)
    msg_path = os.path.join(port_dir, *seed_live.MESSAGE_PATH.split("/"), "system_en.txt")
    text = {}
    if os.path.exists(msg_path):
        with open(msg_path, encoding="utf-8") as f:
            for line in f:
                line = line.rstrip("\r\n")
                if "\t" in line:
                    k, v = line.split("\t", 1)
                    text[k] = v
    text.update(ov["messages"])
    os.makedirs(os.path.dirname(msg_path), exist_ok=True)
    with open(msg_path, "w", encoding="utf-8", newline="") as f:
        for k, v in text.items():
            f.write(f"{k}\t{v}\r\n")
    line = (f"bnw rules: {sum(counts.values())} rows over {len(counts)} tables, {len(ai_names)} AI scripts, "
            f"{len(ov['messages'])} text lines")
    log(line)
    return line


RELEASES = "thomasjteachey/ff6pr-brave-new-world"


def newest_release(cache):
    """BNW's newest release zip, kept in cache by its tag"""
    r = subprocess.run(["gh", "release", "view", "-R", RELEASES, "--json", "tagName", "--jq", ".tagName"],
                       capture_output=True, text=True)
    tag = r.stdout.strip()
    if r.returncode or not tag:
        sys.exit(f"wc_bnw_overlay: no BNW release found ({r.stderr.strip()[-200:]}): name a package, or set BNW_PACKAGE.\n"
                 "A Worlds Collide release's zip (WorldsCollide-PR.zip) will do, its finished data is taken:\n"
                 "https://github.com/thomasjteachey/ff6pr-worlds-collide/releases")
    path = os.path.join(cache, f"{tag}.zip")
    if not os.path.exists(path):
        os.makedirs(cache, exist_ok=True)
        subprocess.run(["gh", "release", "download", tag, "-R", RELEASES, "--pattern", "BraveNewWorld-PR.zip",
                        "--output", path + ".part", "--clobber"], check=True)
        os.replace(path + ".part", path)
    return path


def from_wc(package, out):
    """The finished -bnw data of a Worlds Collide package (zip or folder) into out, the folder of the same
    name; False when it isn't one."""
    data = f"BepInEx/WorldsCollide/{os.path.basename(out)}/"
    if os.path.isfile(package):
        with zipfile.ZipFile(package) as z:
            names = [n for n in z.namelist() if n.startswith(data) and not n.endswith("/")]
            if data + "overlay.json" not in names:
                return False
            with tempfile.TemporaryDirectory(dir=os.path.dirname(out)) as tmp:
                z.extractall(tmp, names)
                shutil.copytree(os.path.join(tmp, *data.strip("/").split("/")), out, dirs_exist_ok=True)
        return True
    folder = os.path.join(package, *data.strip("/").split("/"))
    if not os.path.exists(os.path.join(folder, "overlay.json")):
        return False
    shutil.copytree(folder, out, dirs_exist_ok=True, ignore=shutil.ignore_patterns("images"))   # (made in the game)
    return True


def make(package=None):
    """build/wc-bnw/bnw from a BNW player package: build + monsters (or a Worlds Collide package's own data)"""
    import prdata as P
    work = os.path.join(P.ROOT, "build", "wc-bnw")
    out = os.path.join(work, "bnw")
    shutil.rmtree(out, ignore_errors=True)
    os.makedirs(out)
    left_out = os.environ.get("SharedRules", "").lower() != "true"     # MSBuild reads the same variable (WcPlugin.csproj)
    if left_out or not os.path.exists(os.path.join(P.ROOT, "..", "bnw-rules", "rules.props")):
        print(f"wc_bnw_overlay: {'SharedRules is not true' if left_out else 'bnw-rules/ is empty'}: a package without Brave New World's rules, and without their data")
        return
    package = os.path.abspath(package or os.environ.get("BNW_PACKAGE") or newest_release(os.path.join(work, "packages")))
    if from_wc(package, out):
        say(f"the finished data of a Worlds Collide package, {package} (as old as that release)")
        return
    with tempfile.TemporaryDirectory(dir=work) as tmp:
        if os.path.isfile(package):
            with zipfile.ZipFile(package) as z:   # the data alone: the tables, the AI, the text, the rules' numbers
                want = [n for n in z.namelist() if re.search(r"/BraveNewWorld/(bnw_data\.json$|master/|message/|monster_ai/)", n)]
                z.extractall(tmp, want)
        root = tmp if os.path.isfile(package) else package
        data = glob.glob(os.path.join(root, "BepInEx", "plugins", "BraveNewWorld", "bnw_data.json"))
        magicite = glob.glob(os.path.join(root, "*_Data", "StreamingAssets", "Magicite", "BraveNewWorld"))
        if not data or not magicite:
            sys.exit(f"wc_bnw_overlay: {package} is neither a BNW nor a Worlds Collide player package")
        say(f"from {package}")
        build(magicite[0], data[0], out)
    rom = os.environ.get("BNW_ROM") or os.path.join(P.ROOT, "..", "build", "brave-new-world", "Brave New World 3.0 FRC.sfc")
    if not os.path.exists(rom):
        sys.exit(f"wc_bnw_overlay: no Brave New World ROM at {os.path.abspath(rom)} (or set BNW_ROM)")
    monsters(P.VANILLA_ROM, rom, out)


if __name__ == "__main__":
    if len(sys.argv) in (2, 3) and sys.argv[1] == "make":
        make(*sys.argv[2:])
    elif len(sys.argv) == 5 and sys.argv[1] == "build":
        build(*[os.path.abspath(a) for a in sys.argv[2:]])
    elif len(sys.argv) == 5 and sys.argv[1] == "monsters":
        monsters(*[os.path.abspath(a) for a in sys.argv[2:]])
    else:
        sys.exit(__doc__)
