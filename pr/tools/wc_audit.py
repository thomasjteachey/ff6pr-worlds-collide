"""Worlds Collide's offline audit: a set of seeds made once and kept, every offline check run on each, and a verdict
against the known findings (data/audit/baseline.json). No game is started.

    python -B tools/wc_audit.py run [--only NAME ...] [--audit A ...] [--all]
    python -B tools/wc_audit.py seeds | list | accept KEY "why" ...        (the kit's tools/audit/gate.py)

A seed as a player has it is three layers: the game's files, WC's static part (wc_live.write_baseline: the event
scripts every seed shares) and the seed's own folder (tools/wc_seed.py). The audits read them laid over each other.

  lint       the kit's: a script, room object or line a file names that nothing holds
  generator  the generator's log: a step that failed while the run still ended "done"
  xref       tests/test_wc_xref.py on this seed: the SNES game WC makes against the PR seed (rewards, commands,
             shops, chests, espers, the start)
  tests      tests/test_wc.py, tests/test_wc_romfree.py (the base: once)
  state      tools/wc_state_audit.py: state a cut scene leaves set (WC-CUT gates; the rest is listed)
  scenes     tools/wc_scene_audit.py: story scenes a WC game can still start
  damage     the kit's (rom-judge.md): what every attack deals in the port against what the seed's own SNES ROM makes of
             it, run from its battle code. On the seeds marked "rom", which are made from the ROM and keep the result
  npc-anim   tools/wc_npc_anim_audit.py: an animation a re-skinned check NPC can't play
"""
import json
import os
import re
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PR = os.path.dirname(HERE)
sys.path.insert(0, HERE)
import kitpath  # noqa: E402,F401  (the modding kit's tools, when it's this repository's kit/ submodule)
from audit import checks, ff6, gate, lint, model  # noqa: E402

SEEDS = [
    {"name": "cup-a", "seed": "audit-a", "preset": "moogle cup", "flags": "-sl", "rom": True},
    {"name": "cup-b", "seed": "audit-b", "preset": "moogle cup", "flags": "-sl"},
    {"name": "atma-a", "seed": "audit-c", "preset": "atma series s1", "flags": "-sl", "rom": True},
    {"name": "atma-b", "seed": "audit-d", "preset": "atma series s1", "flags": "-sl"},
]
STATIC = ("wc_events.py", "wc_live.py", "wc_npcs.py")      # what the static part is made from
WORK = os.path.join(PR, "build", "audit")


def make(spec, dest):
    """One seed folder, as the in-game generator makes it (ROM-free when the shipped base data is there)."""
    env = dict(os.environ, PYTHONIOENCODING="utf-8")
    put_rom = None
    if spec.get("rom"):
        env["FF6_WC_ROMFREE"], put_rom = "0", ff6.keep_rom(dest, env)
    elif os.path.exists(os.path.join(PR, "data", "wc_base.bin")):
        env["FF6_WC_ROMFREE"] = "1"
    p = subprocess.run([sys.executable, "-B", "-X", "utf8", os.path.join(HERE, "wc_seed.py"), "--seed", spec["seed"],
                        "--preset", spec["preset"], "--flags=" + spec["flags"], "--out", dest], cwd=PR, env=env)
    if p.returncode:
        raise SystemExit(f"wc_seed.py: exit {p.returncode}")
    if put_rom:
        put_rom()


def static_part():
    """WC's static part (the scripts every seed shares), made once per version of the tools that write it."""
    out = os.path.join(WORK, "static")
    key = gate.digest([(os.path.join(HERE, f), None) for f in STATIC])
    mark = os.path.join(out, ".key")
    if not (os.path.exists(mark) and open(mark).read().strip() == key):
        shutil.rmtree(out, ignore_errors=True)
        os.makedirs(out)
        p = subprocess.run([sys.executable, "-B", "-X", "utf8", "-c",
                            "import sys; sys.path.insert(0, 'tools'); import kitpath, wc_live; wc_live.write_baseline(sys.argv[1])",
                            out], cwd=PR, capture_output=True, text=True, encoding="utf-8", errors="replace")
        if p.returncode:
            raise SystemExit("wc audit: the static part failed:\n" + (p.stdout + p.stderr)[-2000:])
        with open(mark, "w") as f:
            f.write(key)
    return out


def open_port(folder):
    import prdata as P
    return model.Port(folder, P.VANILLA, under=[static_part()])


# --- WC's own audits, read as findings ---

def _rows(port, name):
    path = os.path.join(port.dir, name)
    if not os.path.exists(path):
        return []
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def state(_out, port):
    sev = {"WC-CUT": "high", "WINDOW": "low", "NO-UNDO": "info"}
    return [model.finding("state", r["grade"].lower(), f"{r['script']}:{r['key']}", sev.get(r["grade"], "medium"),
                          f"{r['script']} command {r['at']} sets {r['key']} (map {r['map']}): {r['grade']}, "
                          f"open ends {r['open_ends']}, undone by {r["undo"][:3]}", row=r)
            for r in _rows(port, "state.json")]


def scenes(_out, port):
    out = []
    for r in _rows(port, "scenes.json"):
        big = bool(r["joins"]) or len(r["msgs"]) >= 4
        what = [f"{len(r['msgs'])} lines"] + ([f"{len(r['battles'])} battles"] if r["battles"] else []) \
            + (["joins " + ",".join(map(str, r["joins"]))] if r["joins"] else [])
        out.append(model.finding("scenes", "join" if r["joins"] else "scene", f"{r['name']}:{r['kind']}:{r['script']}",
                                 "medium" if big else "low",
                                 f"{r['name']} {r['kind']} ({'/'.join(r['worlds'])}): {r['script']} can still play "
                                 f"({', '.join(what)}; then {'>'.join(r['chain'][1:3]) or 'nothing'})",
                                 script=r["script"], map=r["map"], chain=r["chain"]))
    return out


LACK = re.compile(r"^LACKING\s+(\S+)\[(\d+)\] (\w+) '([^']*)' .*? on entity (\d+) \((.*?)\): (.*)$", re.M)


def npc_anim(out, _port):
    return [model.finding("npc-anim", "lacking", f"{script}:{entity}:{name}", "medium",
                          f"{script} command {at}: {op} '{name}' on re-skinned entity {entity} ({what}): {rest}")
            for script, at, op, name, entity, what, rest in LACK.findall(out)]


PY = checks.PY
PROFILE = gate.Profile(
    "worlds-collide", __file__, PR, SEEDS, make, open_port,
    audits={
        "lint": lint.run,
        "damage": ff6.seed_damage(),
        "generator": checks.log_clean("generator", "generate.log"),
        "xref": checks.unittests("xref", "tests.test_wc_xref", cwd=PR,
                                 env={"FF6_XREF_SEED": "{seed}", "FF6_XREF_FLAGS": "{flags}"}),
        "tests": checks.unittests("tests", "tests.test_wc", cwd=PR, once=True),
        "romfree": checks.unittests("romfree", "tests.test_wc_romfree", cwd=PR, once=True),
        "state": checks.command("state", PY + ["tools/wc_state_audit.py", "--json", "{dir}/state.json"], cwd=PR,
                                parse=state, once=True),
        "scenes": checks.command("scenes", PY + ["tools/wc_scene_audit.py", "--json", "{dir}/scenes.json"], cwd=PR,
                                 parse=scenes, once=True),
        "npc-anim": checks.command("npc-anim", PY + ["tools/wc_npc_anim_audit.py"], cwd=PR, parse=npc_anim, once=True),
    },
    depends=[(os.path.join(PR, "..", "kit", "pr", "tools"), lambda f: f.endswith(".py")),
             (os.path.join(PR, "..", "kit", "pr", "data"), lambda f: f.endswith(".json")),
             (HERE, lambda f: f.endswith((".py", ".json")) and not f.startswith("wc_audit")),
             (os.path.join(PR, "..", "mods", "worlds-collide"), lambda f: f.endswith(".py")),
             (os.path.join(PR, "..", "mods", "worlds-collide-presets.json"), None)],
    jobs=2)

def prepare():
    """The generator's shipped base data (data/wc_base.bin, built from the ROM; not in git): the ROM-free generator,
    the ROM-free tests and the SNES cross-check all read it."""
    base = os.path.join(PR, "data", "wc_base.bin")
    if not os.path.exists(base):
        p = subprocess.run([sys.executable, "-B", "-X", "utf8", os.path.join(HERE, "wc_basedata.py"), "build"], cwd=PR,
                           capture_output=True, text=True, encoding="utf-8", errors="replace")
        if p.returncode:
            raise SystemExit("wc audit: tools/wc_basedata.py build failed:\n" + (p.stdout + p.stderr)[-2000:])


if __name__ == "__main__":
    prepare()
    sys.exit(gate.main(PROFILE))
