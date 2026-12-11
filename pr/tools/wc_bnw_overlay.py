"""Brave New World's combat data over a Worlds Collide seed (WC's -bnw flag, "Use BNW rules"; the user, 2026-12-10).

  .venv/Scripts/python tools/wc_bnw_overlay.py build BNW_MAGICITE BNW_DATA_JSON OUT_DIR
      BNW's Magicite folder (a BNW release as installed) and its plugin's bnw_data.json -> OUT_DIR, the folder WC
      ships as BepInEx/WorldsCollide/bnw/: bnw_data.json (BNW's rules in the plugin), overlay.json (every cell of
      the combat tables and every system text line BNW changed from vanilla) and ai/<slot>.json (BNW's monster AI).
  wc_seed.py calls apply(port_dir, bnw_dir, log) after the port when the seed's flags have -bnw.

What BNW's wins (the cells BNW changed; a row BNW added comes whole): monsters, their pictures (monster_asset_id and
BNW's monster_asset rows: the pictures themselves are made from the player's game by WC's plugin, BnwHost.Options.ImageDir
-> BnwMonsterImages, into WC's Magicite folder), their AI scripts,
spells and other abilities, Rage/Dance/Sketch picks, items, weapons, armor, statuses, the function, attribute,
condition, content-flag and job groups those rows point to, item and spell names and descriptions, character base
stats (not starting gear), HP/MP growth, the EXP table, game constants and learning. WC's stay: formations and
encounter sets (monster_party, monster_set), shops (product), maps, events, commands (job assignment is
character_status / the seed's) and starting gear. BNW's AI for Gau's stand-in after a Leap (sc_ai_549_Gau: he can't be
scared off) isn't a combat rule and isn't in: the AI slots here are BNW's monster scripts (3000 + slot); Rages are
ability / monster rows, which are.
"""
import json
import os
import shutil
import sys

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
    "monster": None, "monster_ai_script": None, "monster_asset": None,
    "growth_curve": None, "exp_table": None, "game_constant_int": None, "learning": None,
    "character_status": {"hp", "mp", "strength", "vitality", "agility", "magic", "attack", "defense",
                         "evasion_rate", "ability_defense", "magic_evasion_rate"},
}
NOT_COLUMNS = {}


def build(magicite, data_json, out):
    import prdata as P
    os.makedirs(out, exist_ok=True)
    tables = {}
    for t, cols in TABLES.items():
        path = os.path.join(magicite, *MASTER.split("/"), t + ".csv")
        if not os.path.exists(path):
            continue
        van = P.Table(t)
        bnw = P.Table(t, open(path, encoding="utf-8", newline="").read())
        rows = {}
        for rid, row in bnw.rows.items():
            old = van.rows.get(rid)
            keep = [c for c in bnw.columns if (cols is None or c in cols) and c not in NOT_COLUMNS.get(t, ())]
            if old is None:
                rows[str(rid)] = {c: row.get(c) for c in bnw.columns}
            else:
                d = {c: row.get(c) for c in keep if row.get(c) != old.get(c)}
                if d:
                    rows[str(rid)] = d
        if t == "character_status":
            # a character BNW leaves out (Gogo: 0 HP, 0 MP there) keeps the seed's stats: WC can still recruit them
            gone = [rid for rid, row in bnw.rows.items() if row.get("hp") in ("0", 0)]
            for rid in gone:
                rows.pop(str(rid), None)
            if gone:
                print(f"wc_bnw_overlay: characters BNW leaves out keep the seed's stats: {gone}")
        tables[t] = rows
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
        if rid >= AI_BASE and os.path.exists(src):
            slot = rid - AI_BASE
            shutil.copyfile(src, os.path.join(ai_out, f"{slot:03d}.json"))
            slots.append(slot)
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
    shutil.copyfile(data_json, os.path.join(out, "bnw_data.json"))
    with open(os.path.join(out, "overlay.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"_doc": "BNW's combat data over a WC seed (tools/wc_bnw_overlay.py)", "ai_slots": sorted(slots),
                   "tables": tables, "messages": msgs}, f, ensure_ascii=False, separators=(",", ":"))
    n = sum(len(r) for r in tables.values())
    print(f"wc_bnw_overlay: {n} rows in {len(tables)} tables, {len(slots)} AI scripts, {len(msgs)} text lines -> {out}")


def apply(port_dir, bnw_dir, log=lambda m: None):
    """BNW's combat data into a seed's port folder (its partial tables, text and AI files). Returns a summary."""
    import seed_live
    ov = json.load(open(os.path.join(bnw_dir, "overlay.json"), encoding="utf-8"))
    master = os.path.join(port_dir, *seed_live.MASTER_PATH.split("/"))
    os.makedirs(master, exist_ok=True)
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
        shutil.copyfile(os.path.join(bnw_dir, "ai", f"{slot:03d}.json"), dest)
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


if __name__ == "__main__":
    if len(sys.argv) == 5 and sys.argv[1] == "build":
        build(*[os.path.abspath(a) for a in sys.argv[2:]])
    else:
        sys.exit(__doc__)
