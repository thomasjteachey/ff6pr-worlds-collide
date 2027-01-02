"""Worlds Collide seed -> PR data, for the in-game generator (no restart).

  python tools/wc_seed.py --seed abc123 --flags "-cg -oa ..." [--preset "moogle cup"] --out DIR

Runs WC (its own wc.py, untouched, in a fresh process: seeds match the website's) on the
vanilla US v1.0 ROM, then our porter on the result, and writes a seed folder the plugin
applies live (WcPlugin, tools/wc_live.py):
  DIR/master/.../Master/<table>.csv   full tables (wc_live.MANAGED_TABLES + anything else changed)
  DIR/message/.../Message/system_en.txt  full text
  DIR/files/<mod path>                 changed chest maps / AI scripts (wc_live.managed_files())
  DIR/wc_seed.json                     {seed, flags, hash, wc_version, tables, files, ...}
  DIR/wc_log.txt, DIR/generate.log     WC's own log (flags summary, spoilers with -sl); our log
Prints "[wc] ..." progress lines for the plugin's screen. About 5 seconds on a PC.

Runs from the project (pr/.venv) or from the generator bundle (tools/wc_bundle.py), where
wc/, rom/ and vanilla/ sit next to tools/.
"""
import argparse
import json
import re
import os
import shlex
import shutil
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)  # pr/ or the bundle
sys.path.insert(0, HERE)
import kitpath  # noqa: E402,F401  (the modding kit's tools, when it's this repository's kit/ submodule)
import prdata as P  # noqa: E402
import ff6snes as S  # noqa: E402
import wc_live as L  # noqa: E402
import wc_options  # noqa: E402
import wc_pyrun  # noqa: E402

# The ROM-free generator (PORTING.md "WC without an SNES ROM"): WC's input is the data the
# generator ships (tools/wc_basedata.py: the ROM's data tables, no graphics, text, maps or code)
# with stand-ins for what WC only rewrites (tools/wc_romfree.py); no SNES ROM is read or written.
# The default where there's no ROM (the generator bundle); FF6_WC_ROMFREE=1 / 0 forces it.
BASE = os.path.join(ROOT, "data", "wc_base.bin")
_mode = os.environ.get("FF6_WC_ROMFREE", "")
ROMFREE = _mode == "1" or (_mode != "0" and not os.path.exists(P.VANILLA_ROM) and os.path.exists(BASE))
if ROMFREE:
    import wc_basedata  # noqa: E402
    P.VANILLA_ROM = BASE                       # the porter's vanilla side: the same input WC had
    S.MEMORY[os.path.abspath(BASE)] = wc_basedata.load(BASE)

WC = os.environ.get("FF6_WC_DIR") or next(
    (p for p in (os.path.join(ROOT, "wc"), os.path.join(ROOT, "..", "mods", "worlds-collide")) if os.path.isdir(p)),
    os.path.join(ROOT, "wc"))
PRESETS = next((p for p in (os.path.join(ROOT, "wc_presets.json"),
                            os.path.join(ROOT, "..", "mods", "worlds-collide-presets.json")) if os.path.exists(p)), None)


def say(text):
    print(f"[wc] {text}", flush=True)


WAITING = "waiting for another seed to finish"   # the plugin's screen knows this line (WcGenerator.Waiting)


def lock_seed(out):
    """One generation per seed folder at a time: the kit porter's lock (port.lock_out: <out>.porting
    with the holder's pid, waited for up to PORT_LOCK_WAIT s, taken over when its process is gone).
    A second run into the same --out would otherwise clear the first one's .work folder under it.
    Returns the lock's path (port.unlock_out)."""
    import port

    def told(m):
        print(m, flush=True)   # the kit's own line (the holder's pid, start, command): the generator's log
        if m.startswith("port lock: waiting"):
            say(WAITING)

    try:
        return port.lock_out(out, told)
    except SystemExit as e:   # waited PORT_LOCK_WAIT seconds
        say(f"error: {e.code}")
        raise SystemExit(1)


# -cpor (character portraits): WC's portrait id -> the PR character whose art it is (0-13 the party, 15 Leo, 16 Banon,
# 17 Ghost, 18 Wedge/Vicks). Sprites: wc_npcs.SPRITE_ART.
PORTRAIT_ART = {**{i: i + 1 for i in range(14)}, 15: 16, 16: 15, 17: 17, 18: 31}


def _gift(cid, num):
    """A scripted chest's gift: the plugin's item / gil calls (they set the reward message's line; headless-tested)."""
    import pr_script
    return [pr_script.op("SysCall", s=[f"WC:item {cid} {num}" if cid != 1 else f"WC:gil {num}"]),
            pr_script.op("Msg", s=["WC_REWARD"])]


def seed_rules_of(flags, tiers=None):
    """What a seed with these flags asks of the kit's porter beyond its ROM (seed_rules.SeedRules). tiers: WC's ability
    scaling, as wc_run.py wrote it."""
    import seed_rules
    import wc_npcs
    given = flags.split()

    def arg(flag):
        return given[given.index(flag) + 1].split(".") if flag in given[:-1] else []

    def art(flag, donors):
        ids = [int(x) for x in arg(flag) if x.isdigit()]
        return {c + 1: donors[i] for c, i in enumerate(ids[:14]) if i in donors}

    def renamed_or_redressed(originals):
        """-ond draws the original name under each one: the characters -name or -cspr changed (the others keep the PR's
        job title: both presets set -ond)"""
        names, sprites = arg("-name"), arg("-cspr")
        return {c for c, original in originals.items()
                if c <= len(names) and names[c - 1] not in ("", original)
                or c <= len(sprites) and sprites[c - 1].isdigit() and int(sprites[c - 1]) != c - 1}

    return seed_rules.SeedRules(
        live=True, gift=_gift, own_veldt=True, start_level=True, random_magic=True, skills_follow_commands=True,
        event_formations=True,
        everyone_learns=tuple(job for flag, job in (("-sel", 3), ("-bel", 6)) if flag in given),
        sprites=art("-cspr", wc_npcs.SPRITE_ART), portraits=art("-cpor", PORTRAIT_ART),
        original_names=renamed_or_redressed if "-ond" in given else None,
        sell_divisor=4 if "-ssf4" in given else 8 if "-ssf8" in given else 0 if "-ssf0" in given else 2,
        bushido_charge_divisor=4 if "-fst" in given else 1,
        control_always_hits="-scis" in given, level_lores="-llr" in given, free_scan="-scan" in given,
        dances_never_stumble="-dns" in given, spell_tiers=tiers)


def port_in_process(rom, name, log, out=None, status_links=None, flags="", tiers=None):
    """port.py's main in this process (it was a second Python: start-up and imports again, seconds
    under Proton on the Deck); its report goes to the log as before. `out`: the folder it ports
    into (a generation's own, in its .work folder); else the porter's shared mods/<name>.
    status_links: the porter's linked statuses (profile.status_links; [] = none: -bnw links after its overlay).
    flags, tiers: seed_rules_of."""
    import contextlib
    t = time.time()
    cwd = os.getcwd()
    try:
        os.chdir(ROOT)
        import port
        import port_ai
        import profiles
        cls = profiles.Profile
        if out:
            cls = type("SeedProfile", (cls,), {"out": property(lambda self: out)})
        prof = cls()
        prof.rom, prof.mod_name = rom, name
        prof.rage_second_attack = True   # WC's Rage menu (menus/rage.py): a rage's second attack described
        prof.seed = seed_rules_of(flags, tiers)
        prof.dance_descriptions = "-dda" in flags.split()   # each dance lists its steps
        port_ai.SNES_AI = True           # monsters run WC's own scripts in the plugin (port_ai shims)
        prof.rom_dialogue = False        # WC's text is its own (WC's dialog changes), not the porter's ROM dialogue step
        prof.scene_checks = False        # which checks its scenes lose is wc_events' and the plugin's
        if status_links is not None:
            prof.status_links = status_links
        with contextlib.redirect_stdout(log):
            port.main(prof)
    except SystemExit as e:
        log.write(f"port: exit {e.code}\n")
        say(f"error: the port stopped ({e.code})")
        raise SystemExit(1)
    except Exception as e:  # noqa: BLE001
        import traceback
        log.write(traceback.format_exc())
        say(f"error: the port failed: {e}")
        raise SystemExit(1)
    finally:
        os.chdir(cwd)
    log.write(f"(port: {time.time() - t:.1f} s)\n")
    log.flush()


def link_statuses(port_dir, log):
    """-bnw: the game's linked statuses (Regen/Sap, Haste/Slow: the kit's port_resist) on the final armor and
    monster rows, once BNW's overlay and randomizer are in. The port leaves them out for -bnw: the overlay
    takes BNW's cells only where BNW differs from vanilla, so WC's linked cells would stay on rows whose
    statuses are BNW's (WC's armor 92 wears Regen, BNW's doesn't). Returns the rows changed per table."""
    import port_resist
    import seed_live
    master = os.path.join(port_dir, *seed_live.MASTER_PATH.split("/"))
    loaded = {t: seed_live.full_table(t, os.path.join(master, t + ".csv")) for t in ("armor", "monster", "condition_group")}
    changed = port_resist.apply_links(None, {t: tc[0] for t, tc in loaded.items()}, log, port_resist.GAME_LINKS)
    for t, ids in changed.items():
        table, ch = loaded[t]
        ch.update(ids)
        with open(os.path.join(master, t + ".csv"), "w", encoding="utf-8", newline="") as f:
            f.write(table.to_csv(sorted(ch)))
    return {t: len(ids) for t, ids in changed.items()}


def run(cmd, cwd, log):
    t = time.time()
    env = {**os.environ, "PYTHONIOENCODING": "utf-8", "FF6_VANILLA_ROM": P.VANILLA_ROM}
    if ROMFREE:
        env.update(WC_ROMFREE="1", WC_BASE=BASE)
    # cmd = [sys.executable, script, ...]: a new process, or in the game the same interpreter (wc_pyrun)
    p = wc_pyrun.run(cmd[1:], cwd=cwd, env=env)
    log.write(f"$ {' '.join(cmd)}\n{p.stdout}{p.stderr}\n({time.time() - t:.1f} s, exit {p.returncode})\n")
    log.flush()
    if p.returncode != 0:
        # WC's argparse errors end in "wc.py: error: ..."; show the useful last line
        lines = [x for x in (p.stderr or p.stdout).strip().splitlines() if x.strip()]
        reason = lines[-1] if lines else f"exit {p.returncode}"
        say(f"error: {reason}")
        raise SystemExit(1)
    return p.stdout


# WC's "setup and start game" sequence (event/start.py: Reserve 0xc9a4f): calls to event
# bits, characters, party, espers, gold, items, start map. The esper/gold/items routines are
# plain event code: 86 xx add esper (xx = esper + 0x36), 84 lo hi add GP, 80 xx add item,
# B0 n 80 xx B1 add n of an item, F4 xx sound effect, FE return.
START_CALLS = 0x0C9A4F


# WC gives some of an event's like fights a pack of their own (fixed_battles_mod of event/burning_house.py,
# opera_house_wob.py and serpent_trench.py, unless the fixed encounters stay vanilla): {its pack: (the SNES battle
# command, [(the PR's script, the first two parties its Encount lists)])}. Who of the flames and rats is who: by place.
OWN_PACKS = {
    415: (0x0BE6FF, [(f"sc_e_{n:04d}", 159, 160) for n in (526, 528, 530, 533, 535, 536)]),
    414: (0x0AC37B, [("sc_e_0337", 113, 114), ("sc_e_0340", 113, 114)]),
    411: (0x0A8C25, [("sc_e_0246_3", 87, 87)]),
    413: (0x0A8C6C, [("sc_e_0246_6", 84, 84), ("sc_e_1501_1", 84, 84)]),
    410: (0x0A8BB7, [("sc_e_0246_6", 87, 0), ("sc_e_1501_1", 87, 0)]),
    412: (0x0A8BD0, [("sc_e_1501_3", 84, 84)]),
}


def battle_remap(p, parties, vanilla, seeded):
    """WC's event battles that changed, as PR monster parties (idmap.party): {party: [parties]}.

    Boss / dragon / statue shuffles (-bbs -bbr -drloc -stloc -bmbd -srp3): the event that fought
    pack A now fights pack B (WC's get_boss), so A's formations become B's. Random fixed
    encounters (-fer): the pack keeps its place, its formations change. The PR's events name the
    party directly, so the plugin swaps it where they start the battle (External.Misc.CallEncount);
    several candidates = one at random (a party shared by two changed packs, or a 2-formation pack).
    Return the remap, the SNES formation IDs of any parties built here, and OWN_PACKS' battles in this seed:
    {pack: [parties]}.
    """
    import idmap as M
    import port_encounters as E
    van, fin = p["vanilla"], p["final"]
    out = {}
    added = {}
    porter = None

    def target(formation, source):
        nonlocal porter
        party = M.party(formation)
        if party in parties.rows:
            return party
        ported = E.party_ids(formation, parties.rows)
        if ported:
            return ported[0]
        if not E.formation(seeded, formation):
            return source
        if porter is None:
            porter = E.EncounterPorter(vanilla, seeded, {"monster_party": parties}, print)
        # WC can draw SNES formations for which PR has no row, such as in the Moogle Defense.
        # Build them with the shared formation porter before putting their IDs in the seed.
        party = E.next_party_id(formation, parties.rows, porter.vmp.rows)
        template = dict(parties[source], script_name="0")
        parties.rows[party] = porter.party_row(formation, template, party)
        added[party] = formation
        return party

    def add(old, new):
        if not any(van[old]):
            return    # an unused pack (WC pads them with random formations for its own events)
        for k, f in enumerate(van[old]):
            g = fin[new][k % len(fin[new])]
            if f == g and old == new:
                continue
            source = M.party(f)
            if source in parties.rows:
                out.setdefault(source, set()).add(target(g, source))

    for old, new in p.get("replacements", {}).items():
        old, new = int(old), int(new)
        if old != new or van[old] != fin[old]:
            add(old, new)
    replaced = {int(k) for k in p.get("replacements", {})}
    for pack in p.get("fixed", []):
        if pack not in replaced and van[pack] != fin[pack]:
            add(pack, pack)
    own = {pack: sorted({target(g, places[0][1]) for g in fin[pack]})
           for pack, (at, places) in OWN_PACKS.items() if seeded.data[at + 1] == pack - 256}
    # a party mapped to itself among others stays a candidate; one mapped only to itself is dropped
    return {str(k): sorted(v) for k, v in sorted(out.items()) if v != {k}}, added, own


EVENT_LOOK_BASE = 20000  # parties for swapped event battles fought on the event's own background
                         # (past port_encounters' per-look parties: 4000 + 600 k + f)
# The Cultists' Tower's battle script (script 9024 = sc_b_2024): its SysCall puts the tower's
# magic-only status (ConditionType TowerOfZealots) on the party, then the usual battle loop. The
# PR gives it to the tower's parties (MagiMaster 355, the White Dragon 482, the tower's
# encounters); the SNES's rule is the tower's (battle event bit $3EBB bit 0, set by the tower's
# events: C2/534E), whatever is fought there. Script 0 is the game's default loop (sc_b_none).
TOWER_SCRIPT, DEFAULT_SCRIPT = "9024", "0"


def place_script(src, row):
    """The battle script a swapped event battle runs: the target's own, except the tower's,
    which goes with the place (the user's Deck seed gaadl68ix7j4, 2026-11-12: MagiMaster at
    Tritoch's cliff, "i was unable to use attack"). A target with a script of its own at the
    tower (Air Force, Chadarnook... their routines stay) gets the status from the plugin
    (WcBattles.TowerStart, at the battle's start)."""
    own, here = row.get("script_name", DEFAULT_SCRIPT), src.get("script_name", DEFAULT_SCRIPT)
    if own == TOWER_SCRIPT and here != TOWER_SCRIPT:
        return DEFAULT_SCRIPT
    if own == DEFAULT_SCRIPT and here == TOWER_SCRIPT:
        return TOWER_SCRIPT
    return own


def event_looks(remap, mp, port_dir, sources=None):
    """WC's swapped event battles (battle_remap) fought where the event is: in the SNES the
    background is the map's, in the PR the party's, so a target whose background isn't the event
    party's gets a copy with it (its music stays the formation's, as the SNES plays it: a boss
    keeps its theme). The same for the Cultists' Tower's magic-only script (place_script). Not
    for a party an enemy's AI asks for by id (IsCheckMonsterPTId: the copy would fail the check).
    The copies go into `mp` (the seed's full monster_party table, ids from EVENT_LOOK_BASE), and
    into `sources` as copy -> the party copied (the plugin's Veldt counts a copy as its party:
    WcVeldt); returns (the remap with them, how many)."""
    import glob
    checked = set()
    for path in glob.glob(os.path.join(port_dir, "**", "*.json"), recursive=True):
        text = open(path, encoding="utf-8").read()
        if "IsCheckMonsterPTId" not in text:
            continue
        for m in json.loads(text).get("Mnemonics") or []:
            if m.get("mnemonic") == "IsCheckMonsterPTId":
                checked.add(m["operands"]["iValues"][0])
    bg = "battle_background_asset_id"
    copies, out = {}, {}
    for old, targets in sorted(remap.items(), key=lambda kv: int(kv[0])):
        src = mp.rows.get(int(old))
        new = []
        for t in targets:
            row = mp.rows.get(t)
            if src is None or row is None or t in checked:
                new.append(t)
                continue
            script = place_script(src, row)
            if row[bg] == src[bg] and row.get("script_name", DEFAULT_SCRIPT) == script:
                new.append(t)
                continue
            key = (t, src[bg], script)
            if key not in copies:
                pid = max([EVENT_LOOK_BASE - 1] + list(copies.values())) + 1
                while pid in mp.rows:
                    pid += 1
                mp.rows[pid] = dict(row, id=str(pid), **{bg: src[bg], "script_name": script})
                copies[key] = pid
                if sources is not None:
                    sources[str(pid)] = t
            new.append(copies[key])
        out[old] = sorted(set(new))
    return out, len(copies)


def coliseum(van_path, wc_path):
    """WC's Coliseum next to vanilla's, in PR ids (the kit's seed_info.coliseum)."""
    import seed_info
    return seed_info.coliseum(van_path, wc_path)


def start_state(rom_path):
    import idmap as M
    d = S.rom_bytes(rom_path)
    calls, i = [], START_CALLS
    while d[i] == 0xB2 and len(calls) < 10:
        calls.append((d[i + 1] | d[i + 2] << 8 | d[i + 3] << 16) + 0x0A0000)
        i += 4
    out = {"gold": 0, "items": {}, "espers": []}
    if len(calls) < 6:
        return out
    for a in calls[3:6]:  # espers, gold, items
        n = 0
        while a < len(d) and n < 400:
            op = d[a]
            n += 1
            if op == 0xFE:
                break
            if op == 0x84:
                out["gold"] += d[a + 1] | d[a + 2] << 8
                a += 3
            elif op == 0x86:
                c = M.esper_content(d[a + 1] - 0x36)
                if c:
                    out["espers"].append(c)
                a += 2
            elif op == 0x80:
                c = M.item_content(d[a + 1])
                if c:
                    out["items"][c] = out["items"].get(c, 0) + 1
                a += 2
            elif op == 0xB0 and d[a + 2] == 0x80 and d[a + 4] == 0xB1:
                c = M.item_content(d[a + 3])
                if c:
                    out["items"][c] = out["items"].get(c, 0) + d[a + 1]
                a += 5
            elif op == 0xF4:
                a += 2
            else:
                break  # something else: stop reading this routine
    out["items"] = [[c, k] for c, k in sorted(out["items"].items())]
    return out


def pr_reward(r):
    """WC reward (SNES ids) -> [kind, PR id]: character status id (Terra 1 .. Umaro 14),
    esper / item content id."""
    import idmap as M
    if r["type"] == "character":
        return ["character", r["id"] + 1]
    if r["type"] == "esper":
        return ["esper", M.esper_content(r["id"])]
    return ["item", M.item_content(r["id"])]


def event_rewards(dump):
    """(start party as character status ids, [{event, module, gate, rewards}]) from wc_run.py's dump."""
    events = json.load(open(dump, encoding="utf-8"))
    start, checks = [], []
    for e in events:
        raw = [r for r in e["rewards"] if r["id"] is not None]
        # in WC's reward1, reward2... order (the Auction House adds them the other way round)
        import re
        slots = [re.fullmatch(r"reward(\d+)", r.get("slot") or "") for r in raw]
        if raw and all(slots):
            raw = [r for _, r in sorted(zip((int(m.group(1)) for m in slots), raw), key=lambda t: t[0])]
        rewards = [pr_reward(r) for r in raw]
        if e["module"] == "start":
            start = [i for k, i in rewards if k == "character"]
            continue
        entry = {"event": e["event"], "module": e["module"],
                 "gate": None if e["gate"] is None else e["gate"] + 1, "rewards": rewards}
        if e["module"] == "tzen":
            # WC logs "Seraph (1,234 WOB, 5,678 WOR)": the seller's random price in each world
            import re
            m = re.search(r"\(([\d,]+) WOB, ([\d,]+) WOR\)", " ".join(e.get("log", [])))
            if m:
                entry["prices"] = [int(m.group(1).replace(",", "")), int(m.group(2).replace(",", ""))]
        elif e.get("prices"):
            entry["prices"] = e["prices"]
        checks.append(entry)
    return start, checks


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--seed", required=True)
    ap.add_argument("--flags", default="")
    ap.add_argument("--preset", default="")
    ap.add_argument("--out", required=True)
    ap.add_argument("--ap", default="", help="an Archipelago .apff6wc patch: its flags and placements (tools/wc_ap.py)")
    a = ap.parse_args()
    flags = a.flags
    if a.preset:
        flags = json.load(open(PRESETS, encoding="utf-8"))[a.preset] + " " + flags
    multi = None
    if a.ap:
        import wc_ap
        try:
            manifest, ap_flags, locations = wc_ap.read_patch(a.ap)
            wc_ap.check_supported(locations)
        except wc_ap.ApError as e:
            say(f"error: {e}")
            raise SystemExit(1)
        flags, sen = wc_ap.split_flags(ap_flags)
        multi = (manifest, locations, sen)
        say(f"Archipelago: slot {manifest.get('player_name')} ({len(locations)} locations in the patch)")
    try:
        given = wc_options.split(flags)[0]
        for flag, why in TURNED_OFF.items():
            if flag in given:
                raise ValueError(f"{why}. Take {flag} out of the flags to make this seed.")
    except ValueError as e:
        say(f"error: {e}")
        raise SystemExit(1)
    out = os.path.abspath(a.out)
    lock = lock_seed(out)
    try:
        generate(a, flags, out)
        if multi:
            import wc_ap
            where, missing = wc_ap.finish(out, a.ap, multi[0], multi[1], multi[2], WC)
            say(f"Archipelago: {len(where)} check rewards from the multiworld"
                + (f" ({len(missing)} not in the patch: {', '.join(missing[:4])})" if missing else ""))
    finally:
        import port
        port.unlock_out(lock)


def box_pools():
    """WC's -chrm monster-in-a-box pools by tier, as data/chests.py chest_random_monsters makes them: {"noboss": every
    event pack (0-255) not avoided and unnamed, "boss": the boss packs but Phunbaba 3}. Its dragons test reads
    args.mix_bosses_dragons, which args/bosses.py has already cleared, so dragons never join. WC's
    data/enemy_battle_groups.py (no imports) is loaded by its path: pr/ has a data folder of its own."""
    import importlib.util
    spec = importlib.util.spec_from_file_location("wc_enemy_battle_groups", os.path.join(WC, "data", "enemy_battle_groups.py"))
    g = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(g)
    noboss = [a for a in range(256) if a not in g.event_battle_groups_to_avoid and a not in g.event_battle_group_name]
    boss = [a for a in range(256) if a in g.boss_event_battle_groups and a != g.name_event_battle_group["Phunbaba 3"]]
    return {"boss": boss, "noboss": noboss}


# The port's own flags (wc_flags_export.PORT_SECTIONS): taken out before WC runs (its argparse doesn't know
# them), kept in the seed's flags (the plugin reads them there). -bnw: BNW's combat (tools/wc_bnw_overlay.py).
# -prc: the PR's combat rules (the plugin's WcPrCombat; nothing to generate).
# The Extra Options pages' flags (tools/wc_options.py): what the seed's players may use; the plugin and Extra Options act on them.
# The text beside a flag: why it is turned off for now ("": it isn't). A flag that is off has no row on the flag screen
# (wc_flags_export.py) and makes no new seed. To offer it again, empty its text and run wc_flags_export.py; -bnw also needs
# its rules, data and scripts in the package, which are left out unless SharedRules=true. (The user, 2027-01-01.)
PORT_FLAGS = {"-bnw": "Brave New World rules are turned off for now", "-prc": ""}
TURNED_OFF = {flag: why for flag, why in PORT_FLAGS.items() if why}
# BNW's data for -bnw: WC_BNW_DIR, else the WC data folder's bnw/ beside the generator bundle (a player's game:
# BepInEx/WorldsCollide/bnw), else the development PC's build/wc-bnw/bnw (tools/wc_bnw_overlay.py build)
BNW_DIR = os.environ.get("WC_BNW_DIR") or next(
    (d for d in (os.path.join(os.path.dirname(ROOT), "bnw"), os.path.join(ROOT, "build", "wc-bnw", "bnw"))
     if os.path.exists(os.path.join(d, "overlay.json"))), os.path.join(os.path.dirname(ROOT), "bnw"))


def wc_flags_only(flags):
    """The flags WC itself takes (the port's own taken out)."""
    return " ".join(f for f in wc_options.split(flags)[0] if f not in PORT_FLAGS)


def port_flags_of(flags):
    """The port's own flags in these flags, in a fixed order (whatever order they were typed in)."""
    rest, options = wc_options.split(flags)
    given = {f: "" for f in PORT_FLAGS if f in rest} | options
    return " ".join(f"{f} {given[f]}".rstrip() for f in sorted(given))


def generate(a, flags, out):
    """The seed folder `out` (main() holds its lock): WC and the port in out.work, packed into out.
    Everything this run writes is in those two: generations into other folders run side by side."""
    work = out + ".work"
    shutil.rmtree(work, ignore_errors=True)
    os.makedirs(work)
    log = open(os.path.join(work, "generate.log"), "w", encoding="utf-8")
    log.write(f"WC {WC}\nROM {'none: the shipped data (ROM-free) ' + BASE if ROMFREE else P.VANILLA_ROM}\nPython {sys.version}\n")
    if not os.path.exists(P.VANILLA_ROM):
        say(f"error: vanilla ROM not found ({P.VANILLA_ROM})")
        raise SystemExit(1)
    t0 = time.time()

    say("randomizing (Worlds Collide)")
    rom = os.path.join(work, "wc_out.bin" if ROMFREE else "wc.sfc")
    dump = os.path.join(work, "wc_events.json")
    # the port's flags go into WC's seeding and hash (wc_run.py): -bnw / -prc seeds get their own hash
    os.environ["WC_PORT_FLAGS"] = port_flags_of(flags)
    # BNW left some of vanilla's items empty: WC deals others for them (tools/wc_absent_items.py)
    bnw = "-bnw" in shlex.split(flags)
    import wc_absent_items
    # (a package without the rules doesn't have these two: wc_bundle.RULES_TOOLS)
    if bnw: import wc_bnw_overlay, wc_bnw_random  # noqa: E401,E701
    os.environ[wc_absent_items.ENV] = " ".join(map(str, wc_bnw_random.ABSENT if bnw else ()))
    wc_out = run([sys.executable, os.path.join(HERE, "wc_run.py"), dump, "-i", P.VANILLA_ROM, "-o", rom, "-s", a.seed]
                 + shlex.split(wc_flags_only(flags)), WC, log)
    if ROMFREE:
        S.MEMORY[os.path.abspath(rom)] = S.rom_bytes(rom)   # WC's working bytes, for the port
    elif os.environ.get("FFPR_KEEP_ROM"):       # tools/wc_audit.py: its damage audit runs this seed's battle code
        shutil.copyfile(rom, os.environ["FFPR_KEEP_ROM"])
    # natural_lv1: a Terra learner's level-1 spell has its learning row (port_spells.py; WcSpells
    # keeps the PR's built-in Cure for a learner Terra only in seeds made before that)
    info = {"seed": a.seed, "flags": flags.strip(), "preset": a.preset, "hash": "", "natural_lv1": True}
    # what the seed's flags allow (tools/wc_options.py). Not in a multiworld seed: its flags come from a YAML that doesn't
    # know these, so its players keep their own settings, as in the seeds made before there were any
    if not getattr(a, "ap", ""):
        info["options"] = wc_options.seed_options(flags)
    for line in wc_out.splitlines():
        if line.startswith("Hash"):
            info["hash"] = line.split(None, 1)[1].strip()
    sys.path.insert(0, WC)
    try:
        import version
        info["wc_version"] = version.__version__
    except ImportError:
        info["wc_version"] = ""

    say("porting to the Pixel Remaster")
    name = "WCSeed"
    # WC's ability scaling: the porter's AI compiler reads the tiers (tools/ai_compile.py SCALED)
    tiers = os.path.join(work, "wc_events_tiers.json")
    tiers = json.load(open(tiers, encoding="utf-8")) if os.path.exists(tiers) else None
    # this run's own port folder (it was the shared mods/WCSeed: two generations at once ported into
    # one folder and the first to finish deleted it under the other); same drive as out: files move
    port_dir = os.path.join(work, "port")
    port_in_process(rom, name, log, port_dir, status_links=[] if bnw else None, flags=flags, tiers=tiers)
    import port_ai
    snes_ai = getattr(port_ai.port, "snes_ai", None)
    # WC's check NPCs show their reward (tools/wc_npcs.py), in the port's copies of their maps
    import wc_events
    import wc_npcs
    npc_dump = os.path.splitext(dump)[0] + "_npcs.json"
    wc_npcs.apply(npc_dump, shlex.split(wc_flags_only(flags)), port_dir, lambda m: log.write(m + "\n"))
    if bnw:
        say("laying Brave New World's rules over the seed")
        if not os.path.exists(os.path.join(BNW_DIR, "overlay.json")):
            say(f"error: BNW's data for -bnw isn't installed ({BNW_DIR})")
            raise SystemExit(1)
        info["bnw"] = wc_bnw_overlay.apply(port_dir, BNW_DIR, lambda m: log.write(m + "\n"))
        # BNW is the base game: WC's flags randomize BNW's version of what they randomize (tools/wc_bnw_random.py);
        # the espers go to the plugin as the seed's own esper section (BNW's rules load it while the seed is active)
        say("randomizing Brave New World's espers, magic and gear")
        wcdata = os.path.splitext(dump)[0] + "_args.json"
        if not os.path.exists(wcdata):
            say("error: WC's flags weren't recorded (wc_run.py), needed for -bnw")
            raise SystemExit(1)
        rb = wc_bnw_random.apply(port_dir, BNW_DIR, S.rom_bytes(rom), wcdata, flags, lambda m: log.write(m + "\n"))
        info["bnw_random"] = rb["summary"]
        info["bnw_espers"] = rb["espers"]
        bnw_spoiler = rb["spoiler"] if json.load(open(wcdata, encoding="utf-8"))["args"].get("spoiler_log") else []
        bnw_weapons = rb.get("command_weapons")   # BNW's Runic / Bushido weapons (-stra: all), for start data below
        info["bnw_links"] = link_statuses(port_dir, lambda m: log.write(m + "\n"))
    else:
        bnw_spoiler, bnw_weapons = [], None
    info["ghost_shop"] = wc_events.ghost_shop_seed(npc_dump, port_dir)

    say("packing the seed")
    shutil.rmtree(out, ignore_errors=True)
    os.makedirs(out)
    port_master = os.path.join(port_dir, *L.MASTER_PATH.split("/"))
    port_tables = sorted(f[:-4] for f in os.listdir(port_master) if f.endswith(".csv")) if os.path.isdir(port_master) else []
    # -bnw's monster_asset (BNW's pictures), monster_flag_group and battle_effect_asset rows are new ids that only this
    # seed's rows name: nothing to undo
    extra = [t for t in port_tables if t not in L.MANAGED_TABLES and
             t not in ("monster_asset", "monster_flag_group", "battle_effect_asset")]
    if extra:
        log.write(f"WARNING: tables outside wc_live.MANAGED_TABLES: {extra} (a later seed won't undo them)\n")
    tables = {}
    # WC's swapped event battles (the plugin swaps the party where an event starts its battle);
    # the parties they fight on the event's own background are added to monster_party below
    packs = os.path.splitext(dump)[0] + "_packs.json"
    pk = json.load(open(packs, encoding="utf-8")) if os.path.exists(packs) else None
    remap, event_formations, own_battles = {}, {}, []
    look_sources = {}
    parties_final = None
    for t in sorted(set(L.MANAGED_TABLES) | set(port_tables)):
        table, changed = L.full_table(t, os.path.join(port_master, t + ".csv"))
        if t == "monster_party":
            parties_final = table
        if t == "monster_party" and pk:
            remap, event_formations, own = battle_remap(pk, table, S.Rom(P.VANILLA_ROM), S.Rom(rom))
            remap, looks = event_looks(remap, table, port_dir, look_sources)
            for pack, to in own.items():
                places = OWN_PACKS[pack][1]
                to = event_looks({str(places[0][1]): to}, table, port_dir, look_sources)[0][str(places[0][1])]
                own_battles += [{"script": script, "listed": [first, second], "parties": to} for script, first, second in places]
            changed.update(event_formations)
            log.write(f"swapped event battles: {len(remap)} parties, {len(event_formations)} new formations, "
                      f"{looks} fought on their event's background\n")
        dest = os.path.join(out, *L.MASTER_PATH.split("/"), t + ".csv")
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        with open(dest, "w", encoding="utf-8", newline="") as f:
            f.write(table.to_csv(table.rows.keys()))
        tables[t] = len(changed)
    texts = {}
    for m in L.MESSAGE_FILES:
        text, changed = L.full_messages(os.path.join(port_dir, *L.MESSAGE_PATH.split("/"), m + ".txt"), m)
        dest = os.path.join(out, *L.MESSAGE_PATH.split("/"), m + ".txt")
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        with open(dest, "w", encoding="utf-8", newline="") as f:
            for k, v in text.items():
                f.write(f"{k}\t{v}\r\n")
        texts[m] = len(changed)
    managed = set(L.managed_files())
    files, unmanaged = [], []
    for r, _, fs in os.walk(port_dir):
        for fn in fs:
            rel = os.path.relpath(os.path.join(r, fn), port_dir).replace("\\", "/")
            if rel.startswith(("master/", "message/")) or "/keys/" in rel or "/" not in rel:
                continue
            if rel in managed:
                dest = os.path.join(out, "files", *rel.split("/"))
                os.makedirs(os.path.dirname(dest), exist_ok=True)
                try:
                    os.replace(os.path.join(r, fn), dest)   # port.py clears its folder every run
                except OSError:
                    shutil.copyfile(os.path.join(r, fn), dest)   # another drive (a move can't cross one)
                files.append(rel)
            else:
                unmanaged.append(rel)
    if unmanaged:
        log.write(f"WARNING: {len(unmanaged)} port files no seed can change live (left out): {unmanaged[:20]}\n")
    for fn in os.listdir(work):
        if fn.endswith(".txt") and fn.startswith("wc"):
            shutil.copyfile(os.path.join(work, fn), os.path.join(out, "wc_log.txt"))
    if bnw_spoiler and os.path.exists(os.path.join(out, "wc_log.txt")):
        # -bnw with -sl: what the BNW randomizer made, after WC's own sections
        nl = "\r\n" if b"\r\n" in open(os.path.join(out, "wc_log.txt"), "rb").read(4096) else "\n"
        with open(os.path.join(out, "wc_log.txt"), "a", encoding="utf-8", newline="") as f:
            f.write("".join(line + nl for line in bnw_spoiler))
    try:
        info["start"] = start_state(rom)
        # the characters WC dealt MagiTek (SNES command 29) as a command: the plugin lists and
        # allows the PR's Magitek (26) for them anywhere (WcMagitek); the port gave them one slot
        import seed_info
        info["magitek"] = seed_info.magitek(rom)
        try:
            # WC's event timers (-etr randomizes them), seconds, by the script the PR's countdown runs
            # at zero: collapsing house, opera, Floating Continent (WC writes frames: x60)
            d = S.rom_bytes(rom)
            # WC's esper level-up bonuses (-ebs / -ebr): SNES esper byte 10 (0-16, 0xFF none), each
            # esper's PR magicite content id; the plugin answers the PR's bonus lookups from them
            import idmap as M
            info["esper_bonus"] = seed_info.esper_bonus(P.VANILLA_ROM, rom)
            # the weapons that allow Runic / Bushido (SNES weapon byte 19 bit 7 / bit 1; -stra: all):
            # PR weapon content ids, vanilla's and the seed's (the plugin sets the PR's two lists)
            info["command_weapons"] = seed_info.command_weapons(P.VANILLA_ROM, rom)
            if bnw_weapons:
                info["command_weapons"] = bnw_weapons     # -bnw: BNW's weapons (tools/wc_bnw_random.py)
            # WC's -ari (the auction's normal items random): its GetItem item in each sale (Cherub Down,
            # Cure Ring, Hero Ring, Zephyr Cape: the PR's content ids 287 288 300 291) -> the seed's
            # (WC calls its own routine there: Call (B2) addr - A0000 -> AddItem (80) item)
            def sale_item(a):
                if d[a] == 0xB2:
                    a = (d[a + 1] | d[a + 2] << 8 | d[a + 3] << 16) + 0x0A0000
                return M.item_content(d[a + 1]) if d[a] == 0x80 else 0
            info["auction_items"] = {str(van_c): sale_item(a) for van_c, a in
                                     ((287, 0xB5012), (288, 0xB55A4), (300, 0xB56FF), (291, 0xB5C9F),
                                      (328, 0xC6883))       # ...and what Mobliz's soldier gives for the letters
                                     if sale_item(a) not in (0, van_c)}
            info["timers"] = {name: int.from_bytes(d[at:at + 2], "little") // 60
                              for name, at in (("sc_e_0638", 0xC5925), ("sc_e_0341", 0xABA03), ("sc_e_1059", 0xAE3F6))}
        except Exception as e:  # noqa: BLE001
            log.write(f"timers: {e}" + chr(10))
        try:
            info["coliseum"] = coliseum(P.VANILLA_ROM, rom)
        except Exception as e:  # noqa: BLE001 - the seed plays with the vanilla Coliseum
            log.write(f"coliseum: {e}" + chr(10))
    except Exception as e:  # noqa: BLE001 - a seed without start data still plays
        log.write(f"start state: {e}" + chr(10))
        info["start"] = {"gold": 0, "items": [], "espers": []}
    try:
        info["start"]["characters"], info["checks"] = event_rewards(dump)
    except Exception as e:  # noqa: BLE001
        log.write(f"event rewards: {e}" + chr(10))
        info["start"]["characters"], info["checks"] = [], []
    objectives = os.path.splitext(dump)[0] + "_objectives.json"
    if os.path.exists(objectives):
        import idmap as M
        objs = json.load(open(objectives, encoding="utf-8"))
        for o in objs:
            o["items"] = [[M.item_content(i), n] for i, n in o.get("items", [])]   # PR content ids
            for c in o["conditions"]:
                if "character" in c:
                    c["status"] = c["character"] + 1                 # PR character status id
                if "esper" in c:
                    c["content"] = M.esper_content(c["esper"])       # PR magicite content id
        info["objectives"] = objs
    for suffix, key in (("_spells.json", "spell_table"), ("_forget.json", "forget_table")):
        spells = os.path.splitext(dump)[0] + suffix
        if os.path.exists(spells):
            import idmap as M
            info[key] = [a for a in (M.spell(i) for i in json.load(open(spells, encoding="utf-8"))) if a is not None]
    import idmap as M
    if pk:
        info["battles"] = remap
        info["own_battles"] = own_battles
        info["look_sources"] = look_sources    # event battles' copies -> their party (WcVeldt)
        # battle quests: the PR parties the quest's event starts (its vanilla formations)
        info["quests"] = {name: sorted({M.party(f) for f in pk["vanilla"][pack] if f or any(pk["vanilla"][pack])})
                          for name, pack in pk.get("quests", {}).items()}
    skills = os.path.splitext(dump)[0] + "_skills.json"
    if os.path.exists(skills):
        # WC's random start skills as PR abilities: Rage 800 + rage, Lore 140 + lore, Dance 164 + dance
        sk = json.load(open(skills, encoding="utf-8"))
        info["start_skills"] = {"rages": [800 + r for r in sk.get("rages", [])], "lores": [140 + i for i in sk.get("lores", [])],
                                "dances": [164 + i for i in sk.get("dances", [])]}
    ccrs = os.path.splitext(dump)[0] + "_ccrs.json"
    if os.path.exists(ccrs):
        import idmap as M
        import port_chests
        sc = json.load(open(ccrs, encoding="utf-8"))
        # the PR's item and gil chests as the port left them (flag ids), the plugin counts the
        # opened ones; the n-th opened gives WC's n-th
        item_flags, gil_flags, seen = [], [], set()
        for e in port_chests._flags(port_chests.pr_chests()):
            if e["script"] or e["flag"] is None:
                continue
            rel_ = os.path.relpath(e["file"], P.VANILLA)
            ported = os.path.join(port_dir, rel_)
            cid, num = e["key"][1] if e["key"][0] == "content" else 1, e["key"][1] if e["key"][0] == "gil" else 1
            flag = e["flag"]
            if os.path.exists(ported):
                for layer in json.load(open(ported, encoding="utf-8")).get("layers", []):
                    for o in layer.get("objects", []) or []:
                        if o["id"] == e["obj"]:
                            pp = {x["name"]: x["value"] for x in o.get("properties", [])}
                            cid, num = pp.get("content_id", cid), pp.get("content_num", num)
                            flag = pp.get("flag_id", flag)     # a copy on its own flag (port_chests.split_flags)
            if flag in seen:
                continue
            seen.add(flag)
            if cid == 1 and num > 0:
                gil_flags.append(flag)
            elif cid > 1:
                item_flags.append(flag)
        info["scaled_chests"] = {"items": [M.item_content(i) for i in sc["items"]], "gold": [g * 100 for g in sc["gold"]],
                                 "item_flags": item_flags, "gold_flags": gil_flags}
    try:
        # WC's new monster-in-a-box chests (-chrm): the PR chest (flag id) -> the PR party it fights
        # (the plugin empties the chest and starts the battle; a PR chest can't without a script)
        # the SNES boxes' PR scripts: the port decides their battles (port_chests.box_scripts)
        import seed_info
        # with the seed folder: no box fights a party with a story battle script (seed_info.BOX_SCRIPTS; -chrm > 0);
        # a box whose formation has no PR party fights one made from its monsters, or, for WC's "Empty" packs and
        # the other blank ones, another pack of its pool (box_pools)
        info.update(seed_info.monster_chests(P.VANILLA_ROM, rom, out, lambda m: log.write(m + chr(10)),
                                             make_missing=True, pools=box_pools()))
    except Exception as e:  # noqa: BLE001
        log.write(f"monster chests: {e}" + chr(10))
    clock = os.path.splitext(dump)[0] + "_clock.json"
    if os.path.exists(clock):
        # WC's Zozo clock: the answer as the PR menu's option indices (its options are WC's order:
        # hours 2..12 by 2, minutes and seconds 10..50 by 10) and the clues for the PR's NPC lines
        import wc_events as E
        ck = json.load(open(clock, encoding="utf-8"))
        h, m, sec = (int(x) for x in ck["time"].split(":"))
        info["clock"] = {"time": ck["time"], "answer": [(h - 2) // 2, m // 10 - 1, sec // 10 - 1],
                         "texts": {E.ZOZO_CLUES[int(i)]: E.wc_text(t) for i, t in ck["texts"].items() if int(i) in E.ZOZO_CLUES}}
        # the clues as the seed's story text (the plugin lays every *_en.txt of a seed over the
        # game's messages; the baseline's vanilla_data has these keys' vanilla lines)
        dest = os.path.join(out, *L.MESSAGE_PATH.split("/"), "story_mes_en.txt")
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        with open(dest, "w", encoding="utf-8", newline="") as f:
            for k, v in info["clock"]["texts"].items():
                f.write(f"{k}\t{v}\r\n")
    csb = os.path.splitext(dump)[0] + "_csb.json"
    if os.path.exists(csb):
        info["cursed_shield_battles"] = json.load(open(csb, encoding="utf-8"))
    equip = os.path.splitext(dump)[0] + "_esper_equip.json"
    if os.path.exists(equip):
        # -eer / -eebr: magicite content id -> the character status ids who may equip it
        import idmap as M
        info["esper_equip"] = {str(M.esper_content(e)): [c + 1 for c in range(14) if bits >> c & 1]
                               for e, bits in enumerate(json.load(open(equip, encoding="utf-8")))}
    rages = os.path.splitext(dump)[0] + "_rages.json"
    if os.path.exists(rages):
        # "Learn Rages": WC's random rage order (rage r = enemy r) as PR Rage abilities (799 + monster r + 1)
        info["rage_table"] = [800 + r for r in json.load(open(rages, encoding="utf-8"))]
    bosses = os.path.splitext(dump)[0] + "_bosses.json"
    if os.path.exists(bosses):
        info["bosses"] = [{"name": b["name"], "party": M.party(b["formation"])} for b in json.load(open(bosses, encoding="utf-8"))]
    import ai_compile
    scaling = ai_compile.plugin_table()   # -ase / -asr: the spells WC picks from when a monster acts
    if scaling:
        info["ability_scaling"] = scaling
    if snes_ai:
        # New formations and event-background copies have their own slot layouts.
        if (look_sources or event_formations) and parties_final is not None:
            form = snes_ai["formations"]
            formations = form | event_formations
            extra = event_formations | {int(p): formations[src] for p, src in look_sources.items()
                                        if src in formations and int(p) not in formations}
            form.update(extra)
            snes_ai["party_slots"].update(port_ai.party_slots(S.Rom(rom), parties_final, extra,
                                                             snes_ai.setdefault("party_members", {})))
        info["snes_ai"] = snes_ai   # the plugin runs these scripts (WcEnemyAi.cs)
    info.update(tables=tables, messages=texts, files=sorted(files), unmanaged=len(unmanaged),
                created=time.strftime("%Y-%m-%d %H:%M:%S"), seconds=round(time.time() - t0, 1))
    with open(os.path.join(out, "wc_seed.json"), "w", encoding="utf-8") as f:
        json.dump(info, f, indent=1)
    log.close()
    shutil.copyfile(os.path.join(work, "generate.log"), os.path.join(out, "generate.log"))
    # WC's SNES ROM stays in the work folder and goes with it (the port's folder too): the mod is
    # distributed and never hands out a ROM (testing only: tools/dev, outside the bundle)
    shutil.rmtree(work, ignore_errors=True)
    changed_rows = sum(tables.values())
    say(f"done: seed {a.seed} ({info['hash']}): {changed_rows} rows in {sum(1 for v in tables.values() if v)} tables, "
        f"{sum(texts.values())} texts, {len(files)} files, {info['seconds']} s")


if __name__ == "__main__":
    main()
