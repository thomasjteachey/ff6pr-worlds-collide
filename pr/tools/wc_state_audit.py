"""Leftover field state in a Worlds Collide game (static audit, dev tool).

A streamer's run, 2026-12-17: Cyan's dream mounts the party on Magitek armor (sc_e_0933: SetVehicle 6,
SysCall "ride: Magitek", AddCondition 607) and only sc_e_0935 takes it off. The party left the dream
still riding, and at Mobliz WoR Terra-in-armor stalled sc_e_0709_2's puppets on the white flash (a soft
lock until a reload). WC skips and reorders the story, so state that vanilla sets and clears within one
sequence can stay set when WC cuts the sequence. This lists every such state, systematically.

For every instruction that sets a piece of state (see KINDS: vehicles, field conditions, party splits,
temporary members, timers, screen filters, field gimmicks, BGM pause, ScenarioFlags vanilla also
resets) this follows the script's control flow from it, as a WC game runs it (WC's copy of the script
over vanilla's, WC_GAME and WC's start flags set, every other flag either way), through the scripts it
hands on to (ChangeMap's arrival script, ChangeScript, a battle's after-script, Call'd subroutines),
until the matching undo. Each path that ends first is an "open end":
  * control: the script ends and the player walks with the state still set (on that map);
  * arrive: a ChangeMap with no arrival script (the map's own script, then the player).
The same is done on vanilla's copy (no WC flags). Then each set is graded:
  * WC-CUT  : vanilla's copy always reaches the undo and WC's doesn't (a hook, skip or jump that
              misses it). tests/test_wc.py fails on any for the lasting kinds (PERSISTENT);
  * WINDOW  : the player walks with the state set in vanilla too; the undo is a later trigger. Listed
              with where it ends, whether Warp / Warp Stones work there (map.csv moving_availability,
              unless the map's own script runs InvalidateTelepo, which turns the field menu's Warp
              off), the maps walkable from there (GotoMap exits and touch events' ChangeMap, --depth
              maps; vanilla's blocking events are not modelled), and whether the undo is on them;
  * NO-UNDO : nothing in the game undoes it (the engine or a map change does, or it's meant to last).
Field effects (filters, gimmicks, UI, a hidden player, paused BGM) count only on the map that set them:
a map change ends them. Only instructions a WC game can run count (WC's hooks keep vanilla's code
behind "WC_GAME = 0" branches). --reach (tools/wc_scene_audit.py --json: its triggers' "chain"
scripts) marks scripts a WC game never starts; that list only has triggers with lines, battles or
joins, so a script missing from it isn't proof.
2026-12-17 (WC 0.6.75): WC-CUT 0. The windows a WC game can reach end where Warp is off and the
undo is the only way on (Cyan's dream: sc_e_0933 -> maps 528/529 -> sc_e_0935), or Warp's own
script handles them (Kefka's Tower's three parties: sc_tlp).

  .venv/Scripts/python tools/wc_state_audit.py [--kinds vehicle,condition,...] [--grades WC-CUT,WINDOW]
                                              [--reach SCENE_AUDIT.json] [--json OUT] [--depth N]
"""
import argparse
import collections
import json
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import kitpath  # noqa: E402,F401
import prdata as P  # noqa: E402
import wc_events as W  # noqa: E402
import wc_scene_audit as A  # noqa: E402

RIDE = "乗り物に乗る："
DISMOUNT = "乗り物から降りる"
RIDE_VEHICLE = {"魔導アーマー": 6, "チョコボ": 3, "チョコボ(アニメ・BGMなし)": 3}
# transportation.csv: 3 chocobo, 4 Blackjack, 5 Falcon, 6 Magitek armor, 7/8 the rafts/boats of single
# scenes. Chocobos and airships are ordinary travel (their own landing scripts end them).
EVENT_VEHICLES = (6, 7, 8)
JOIN, LEAVE = "メンバー加入：", "メンバー離脱："
# members that join for one sequence only (never a party member of the game's own)
TEMP_MEMBERS = ("ゆうれい-１", "ゆうれい-２", "バナン", "マディン", "レオ", "モーグリたち", "モグ（ナルシェSIM）",
                "ケフカ", "ガストラ", "ビックス", "ウェッジ")
# SysCall pairs: name -> (key, +1 set / -1 undo)
SYSCALL_PAIRS = {
    "セピア中めまい開始": ("filter:sepia", 1), "セピア中めまい再生中": ("filter:sepia", 1), "セピア中めまい終了": ("filter:sepia", -1),
    "モノクロフィルターかける": ("filter:mono", 1), "モノクロフィルターはずす": ("filter:mono", -1),
    "タイルカラー変更：白色": ("filter:tiles-white", 1), "タイルカラー変更：原色": ("filter:tiles-white", -1),
    "ラストバトルの崖カラー変更：白色": ("filter:cliff-white", 1), "ラストバトルの崖カラー変更：元に戻す": ("filter:cliff-white", -1),
    "幻獣界フィルターをかける": ("filter:esper-world", 1),
    "帝国軍陣地マスクあり": ("filter:camp-mask", 1), "帝国軍陣地マスクなし": ("filter:camp-mask", -1),
    "甲板で常時爆発：開始": ("gimmick:deck-explosions", 1), "甲板で常時爆発：終了": ("gimmick:deck-explosions", -1),
    "オペラシステム開始": ("gimmick:opera", 1), "オペラシステム終了": ("gimmick:opera", -1),
    "シャドウタイマー設定": ("timer:shadow", 1), "シャドウタイマー解除": ("timer:shadow", -1),
    "シドタイマー：一時停止": ("timer:cid-paused", 1), "シドタイマー：再開": ("timer:cid-paused", -1),
    "背景変更：飛空艇（特殊）": ("filter:airship-bg", 1), "背景変更：飛空艇（黒）": ("filter:airship-bg", 1),
    "背景変更：飛空艇（通常）": ("filter:airship-bg", -1),
    "パーティ編成：２パーティ": ("party:split", 1), "パーティ編成：３パーティ": ("party:split", 1),
    "パーティ編成：オペラ入場": ("party:split", 1), "パーティ編成：ラストバトル": ("party:split", 1),
    "パーティ編成：１パーティ": ("party:split", -1),
    "夢のダンジョン：分離": ("party:dream-split", 1), "夢のダンジョン：２人目合流": ("party:dream-split", -1),
    "UI非表示": ("ui:hidden", 1), "マップUI全て表示": ("ui:hidden", -1),
    "煙エフェクト追従On": ("filter:smoke-follow", 1), "煙エフェクト追従Off": ("filter:smoke-follow", -1),
    "プレイヤーZ値変更：0036": ("player:z", 1), "プレイヤーサイドZ値戻す": ("player:z", -1),
}
for _who in ("sc_e_0443", "sc_e_0444", "アウザーの館"):
    SYSCALL_PAIRS["ギミック開始：" + _who] = ("gimmick:" + _who, 1)
    SYSCALL_PAIRS["ギミック解除：" + _who] = ("gimmick:" + _who, -1)

KINDS = ("vehicle", "condition", "party", "member", "timer", "filter", "gimmick", "ui", "player", "bgm", "flag")
# what survives a map change (and a save): the kinds a player can carry out of the sequence
PERSISTENT = {"vehicle", "condition", "party", "member", "timer", "flag"}
FLAG_CATS = A.FLAG_CATS
MAPS = A.MAPS


def ops_state(m):
    """[(key, +1 set / -1 undo)] an instruction changes. Keys are tuples; ("vehicle", "*") undoes any vehicle."""
    op = m["mnemonic"]
    o = m.get("operands") or {}
    iv = (o.get("iValues") or []) + [0] * 8
    sv = (o.get("sValues") or []) + [""] * 8
    if op == "SetVehicle" and iv[0] in EVENT_VEHICLES:
        return [(("vehicle", iv[0]), 1)]
    if op == "LoseVehicle":
        return [(("vehicle", iv[0]), -1)]
    if op == "AddCondition":
        return [(("condition", iv[0], iv[1]), 1)]
    if op == "RemoveCondition" and iv[0]:
        return [(("condition", iv[0], iv[1]), -1)]
    if op == "SetTimer":
        return [(("timer", "event"), 1)]
    if op == "FinishTimer":
        return [(("timer", "event"), -1)]
    if op == "PauseBGM":
        return [(("bgm", "paused"), 1 if iv[1] else -1)]
    if op == "ReplayBgm":
        return [(("bgm", "paused"), -1)]
    if op == "HidePlayer":
        return [(("player", "hidden"), 1)]
    if op == "ShowPlayer":
        return [(("player", "hidden"), -1)]
    if op == "SwitchVehicleActive":
        return [(("vehicle", "inactive"), 1 if iv[0] else -1)]
    if op in ("SetFlag", "ResetFlag") and sv[0] in FLAG_CATS:
        return [(("flag", sv[0], iv[0]), 1 if op == "SetFlag" else -1)]
    if op == "SysCall":
        s = sv[0]
        if s.startswith(RIDE):
            v = RIDE_VEHICLE.get(s[len(RIDE):])
            return [(("vehicle", v), 1)] if v in EVENT_VEHICLES else []
        if s.startswith(DISMOUNT):
            return [(("vehicle", "*"), -1)]
        if s.startswith(JOIN) and s[len(JOIN):] in TEMP_MEMBERS:
            return [(("member", s[len(JOIN):]), 1)]
        if s.startswith(LEAVE) and s[len(LEAVE):] in TEMP_MEMBERS:
            return [(("member", s[len(LEAVE):]), -1)]
        if s in SYSCALL_PAIRS:
            k, d = SYSCALL_PAIRS[s]
            kind, _, name = k.partition(":")
            return [((kind, name), d)]
    return []


def undoes(change, key):
    k, d = change
    return d < 0 and (k == key or (k[0] == key[0] == "vehicle" and k[1] == "*" and key[1] != "inactive"))


class Maps:
    def __init__(self):
        self.rows = {int(r["id"]): r for r in A.master("map")}
        self.folders = A.map_folders()
        self.folder_of = {mid: f for mid, _, f in self.folders}
        self.id_of = {os.path.normcase(f): mid for mid, _, f in self.folders}
        self._exits = {}

    def mid(self, folder):
        return self.id_of.get(os.path.normcase(folder))

    def warp(self, mid):
        """Warp / Warp Stones work here: map.csv moving_availability, unless the map's own script
        turns them off (InvalidateTelepo: Narshe's battle maps, the moogle defense's cliffs)."""
        r = self.rows.get(mid)
        if r is None or r["moving_availability"] != "1":
            return False
        folder = self.folder_of.get(mid)
        if folder:
            main = os.path.join(folder, "sc_" + os.path.basename(folder).lower() + ".json")
            for f in os.listdir(folder):
                if f.lower() == os.path.basename(main):
                    ms = json.load(open(os.path.join(folder, f), encoding="utf-8"))["Mnemonics"]
                    if any(m["mnemonic"] == "InvalidateTelepo" for m in ms):
                        return False
        return True

    def save(self, mid):
        r = self.rows.get(mid)
        return r is not None and r["save_availability"] == "1"

    def exits(self, mid, scripts):
        """{map id} the party can walk to from a map: GotoMap objects and ChangeMap in its touch scripts."""
        if mid in self._exits:
            return self._exits[mid]
        out = set()
        folder = self.folder_of.get(mid)
        if folder:
            for f in os.listdir(folder):
                if not (f.startswith("entity_default") or f.startswith("ev_")):
                    continue

                def walk(o):
                    if isinstance(o, dict):
                        for ob in o.get("objects") or []:
                            p = {x["name"]: x["value"] for x in ob.get("properties", [])}
                            if p.get("object_type") == 3 and p.get("map_id"):
                                out.add(p["map_id"])
                            elif p.get("object_type") == 2 and p.get("script_id"):
                                name = scripts.names.get(p["script_id"])
                                sc = scripts.load(name, folder)[0] if name else None
                                for m in (sc or {}).get("Mnemonics", []):
                                    if m["mnemonic"] == "ChangeMap":
                                        out.add(m["operands"]["iValues"][0])
                        for v in o.values():
                            walk(v)
                    elif isinstance(o, list):
                        for v in o:
                            walk(v)
                walk(json.load(open(os.path.join(folder, f), encoding="utf-8")))
        self._exits[mid] = out
        return out


class Vanilla(A.Scripts):
    """Vanilla's scripts only (the same loader with an empty WC folder)."""

    def __init__(self):
        super().__init__(os.path.join(tempfile.gettempdir(), "wc_state_audit_no_wc"))


KNOWN = {(W.WC_FLAGS, W.WC_GAME): 1, **{f: 1 for f in W.START_FLAGS}}


# map-local values the plugin sets in one script: the opening's WC_VAR is 1 once WC's start ran
KNOWN_LOCAL = {"sc_e_0001": {("MapLocalVariable", W.WC_VAR): 1}}


def flag_value(sv, iv, wc, script=""):
    if sv[2] != "imm" or sv[1] not in A.OPS or not wc:
        return None
    return KNOWN_LOCAL.get(script.lower(), {}).get((sv[0], iv[0]), KNOWN.get((sv[0], iv[0])))


def open_ends(scripts, maps, name, folder, start, key, wc, depth=0, seen=None):
    """Paths from ms[start] (WC's copy if `wc`) that end before the undo of `key`:
    [(end, map id, script, pc, saved)] with end "control" / "arrive" / "missing" / "deep"."""
    seen = set() if seen is None else seen
    sc, f = scripts.load(name, folder)
    if sc is None:
        return [("missing", None, name, start, False)]
    folder = os.path.dirname(f)
    mid = maps.mid(folder)
    if (f, start, key) in seen:
        return []
    seen.add((f, start, key))
    if depth > 24:
        return [("deep", mid, name, start, False)]
    ms = sc["Mnemonics"]
    targets = A.labels(ms)
    ends = []
    todo = [(start, False)]
    visited = set()
    while todo:
        pc, saved = todo.pop()
        while 0 <= pc < len(ms):
            if (pc, saved) in visited:
                break
            visited.add((pc, saved))
            m = ms[pc]
            o = m.get("operands") or {}
            iv = (o.get("iValues") or []) + [0] * 8
            sv = (o.get("sValues") or []) + [""] * 8
            op = m["mnemonic"]
            if pc != start and any(undoes(c, key) for c in ops_state(m)):
                break                                      # undone on this path
            if op in ("AutoSave", "OpenSaveWindow"):
                saved = True
            nxt = [pc + 1]
            if op in ("Exit", "Return"):
                ends.append(("control", mid, name, pc, saved))
                break
            elif op == "Jump":
                nxt = [iv[0] + 1]
            elif op == "Call":
                if sub_undoes(ms, iv[0] + 1, key):
                    break
            elif op == "Branch":
                v = flag_value(sv, iv, wc, name)
                if v is None:
                    nxt = [pc + 1, iv[2] + 1]
                else:
                    nxt = [iv[2] + 1] if A.OPS[sv[1]](v, iv[1]) else [pc + 1]
            elif op.startswith("BranchBy") or op == "JumpIfSpecificLanguage":
                nxt = [pc + 1] + [t + 1 for t in iv if t > pc and t in targets]
            elif op == "ChangeMap":
                if sv[0]:
                    sub_folder = maps.folder_of.get(iv[0], folder)
                    sub = open_ends(scripts, maps, sv[0], sub_folder, 0, key, wc, depth + 1, seen)
                    ends += [(e, mm, n, p, s or saved) for e, mm, n, p, s in sub]
                else:
                    ends.append(("arrive", iv[0], name, pc, saved))
                break
            elif op == "ChangeScript" and sv[0]:
                sub = open_ends(scripts, maps, sv[0], folder, 0, key, wc, depth + 1, seen)
                ends += [(e, mm, n, p, s or saved) for e, mm, n, p, s in sub]
                break
            elif op in ("Encount", "EncountBoss") and sv[0]:
                sub = open_ends(scripts, maps, sv[0], folder, 0, key, wc, depth + 1, seen)
                ends += [(e, mm, n, p, s or saved) for e, mm, n, p, s in sub]
                break
            todo += [(t, saved) for t in nxt[1:]]
            pc = nxt[0]
        else:
            ends.append(("control", mid, name, pc, saved))
    return ends


def reachable(sc, wc, name=""):
    """Instruction indices a script can run from its segments' entry points (WC's flags known if `wc`),
    with its Call'd routines and puppet routines (SetPuppet's label)."""
    ms = sc["Mnemonics"]
    targets = A.labels(ms)
    todo = [s.get("EntryPoint", 0) for s in sc.get("Segments") or [{"EntryPoint": 0}]]
    seen = set()
    while todo:
        pc = todo.pop()
        while 0 <= pc < len(ms) and pc not in seen:
            seen.add(pc)
            m = ms[pc]
            o = m.get("operands") or {}
            iv = (o.get("iValues") or []) + [0] * 8
            sv = (o.get("sValues") or []) + [""] * 8
            op = m["mnemonic"]
            nxt = [pc + 1]
            if op in ("Exit", "Return") or (op == "ChangeScript" and sv[0]):
                nxt = []
            elif op == "Jump":
                nxt = [iv[0] + 1]
            elif op == "Call":
                todo.append(iv[0] + 1)
            elif op == "SetPuppet":
                todo.append(iv[2] + 1)
            elif op == "Branch":
                v = flag_value(sv, iv, wc, name)
                if v is None:
                    nxt = [pc + 1, iv[2] + 1]
                else:
                    nxt = [iv[2] + 1] if A.OPS[sv[1]](v, iv[1]) else [pc + 1]
            elif op.startswith("BranchBy") or op == "JumpIfSpecificLanguage":
                nxt = [pc + 1] + [t + 1 for t in iv if t > pc and t in targets]
            todo += nxt[1:]
            pc = nxt[0] if nxt else -1
    return seen


def sub_undoes(ms, pc, key):
    """A Call'd routine (straight line to its Return) undoes `key`."""
    seen = set()
    while 0 <= pc < len(ms) and pc not in seen:
        seen.add(pc)
        m = ms[pc]
        if any(undoes(c, key) for c in ops_state(m)):
            return True
        if m["mnemonic"] in ("Return", "Exit"):
            return False
        pc = m["operands"]["iValues"][0] + 1 if m["mnemonic"] == "Jump" else pc + 1
    return False


def every_script(maps):
    """[(name, folder)] of every script file in every map folder."""
    out = []
    for mid, _, folder in maps.folders:
        for f in os.listdir(folder):
            if f.lower().startswith("sc_") and f.endswith(".json"):
                out.append((f[:-5], folder))
    return out


def region(maps, scripts, mid, depth):
    """Maps walkable from `mid` (breadth-first over exits, world maps not expanded): {map: hops}."""
    seen = {mid: 0}
    frontier = [mid]
    for d in range(1, depth + 1):
        nxt = []
        for m in frontier:
            if m in (W.WOB_MAP, W.WOR_MAP):
                continue
            for x in maps.exits(m, scripts):
                if x not in seen:
                    seen[x] = d
                    nxt.append(x)
        frontier = nxt
    return seen


def audit(kinds=None, reach=None, depth=4, unreached=False, wc_root=None):
    """[row] for every graded set (see the module doc). `kinds`: KINDS to look at (default all but
    "flag"); `reach`: script names a WC game reaches (None: all); `wc_root`: WC's built scripts
    (default: build them to a temp folder)."""
    kinds = set(kinds or [k for k in KINDS if k != "flag"])
    built = None
    if wc_root is None:
        wc_root = tempfile.mkdtemp(prefix="wc_state_audit_")
        built = W.build(wc_root)
    else:
        built = [os.path.relpath(os.path.join(d, f), wc_root) for d, _, fs in os.walk(wc_root) for f in fs]
    built = {os.path.normcase(os.path.join(P.VANILLA, r)) for r in built}
    wc = A.Scripts(wc_root)
    van = Vanilla()
    maps = Maps()
    names = every_script(maps)

    # every set and undo, by key (WC's copies: what the game runs)
    sets, undos = [], collections.defaultdict(list)
    for name, folder in names:
        sc, f = wc.load(name, folder)
        live = reachable(sc, True, name)
        for pc, m in enumerate(sc["Mnemonics"]):
            if pc not in live:
                continue
            for k, d in ops_state(m):
                if k[0] not in kinds and not (k[0] == "flag" and "flag" in kinds):
                    continue
                if d > 0:
                    sets.append((k, name, folder, pc, os.path.normcase(f) in built))
                else:
                    undos[k].append((name, maps.mid(folder), pc))
    if "flag" in kinds:
        # only flags vanilla both sets and resets (a sequence's own state), and that some other
        # script tests (a later scene branches on it)
        tested = collections.defaultdict(set)
        for name, folder in names:
            sc, _ = van.load(name, folder)
            for m in sc["Mnemonics"]:
                o = m.get("operands") or {}
                sv = (o.get("sValues") or []) + [""] * 3
                if m["mnemonic"] == "Branch" and sv[0] in FLAG_CATS:
                    tested[(sv[0], o["iValues"][0])].add(name)
        sets = [s for s in sets if s[0][0] != "flag" or (s[0] in undos and tested.get(s[0][1:], set()) - {s[1]})]

    def undo_list(k):
        u = list(undos.get(k, []))
        if k[0] == "vehicle" and k[1] != "inactive":
            u += undos.get(("vehicle", "*"), [])
        return u

    rows = []
    for k, name, folder, pc, is_wc in sets:
        mid = maps.mid(folder)
        ends_wc = open_ends(wc, maps, name, folder, pc, k, True)
        ends_v = open_ends(van, maps, name, folder, pc, k, False)
        sig = lambda e: (e[0], e[1], e[2].lower())  # noqa: E731
        new = sorted({sig(e) for e in ends_wc if e[0] != "deep"} - {sig(e) for e in ends_v})
        if k[0] not in PERSISTENT:
            # a map change ends a field effect: only open ends on the map that set it count
            ends_wc = [e for e in ends_wc if e[0] == "control" and e[1] == mid]
            new = [e for e in new if e[0] == "control" and e[1] == mid]
        u = undo_list(k)
        if not u:
            grade = "NO-UNDO"
        elif new and not [e for e in ends_v if e[0] != "deep"]:
            grade = "WC-CUT"
        elif [e for e in ends_wc if e[0] != "deep"]:
            grade = "WINDOW"
        else:
            continue
        reached = reach is None or name.lower() in reach or is_wc
        if not reached and not unreached:
            continue
        undo_maps = {um for _, um, _ in u}
        walk = {}
        for e in ends_wc:
            if e[0] in ("control", "arrive") and e[1] is not None and e[1] not in walk:
                walk[e[1]] = region(maps, wc, e[1], depth)
        reg = set().union(*walk.values()) if walk else set()
        rows.append(dict(
            grade=grade, key=":".join(str(x) for x in k), script=name, map=mid, at=pc, wc_copy=is_wc, reached=reached,
            open_ends=sorted({f"{e[0]}@{e[1]}({e[2]}[{e[3]}]{' saved' if e[4] else ''})" for e in ends_wc}),
            wc_new_ends=[f"{e}@{m}({s})" for e, m, s in new],
            vanilla_ends=sorted({f"{e[0]}@{e[1]}({e[2]}[{e[3]}])" for e in ends_v})[:8],
            undo=sorted({f"{n}[{p}]@{m}" for n, m, p in u})[:12],
            walk_maps=sorted(reg)[:40], warp=sorted(m for m in reg if maps.warp(m)),
            world=sorted(m for m in reg if m in (W.WOB_MAP, W.WOR_MAP)),
            undo_on_walk=sorted(undo_maps & reg),
            end_maps=sorted({e[1] for e in ends_wc if e[0] in ("control", "arrive") and e[1] is not None}),
            end_warp=sorted({e[1] for e in ends_wc if e[0] in ("control", "arrive") and maps.warp(e[1])}),
        ))
    order = {"WC-CUT": 0, "WINDOW": 1, "NO-UNDO": 2}
    rows.sort(key=lambda r: (order[r["grade"]], r["key"].split(":")[0] not in PERSISTENT, r["key"], r["script"]))
    return rows


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--kinds", default=",".join(k for k in KINDS if k != "flag"))
    ap.add_argument("--grades", default="WC-CUT,WINDOW,NO-UNDO")
    ap.add_argument("--reach", help="wc_scene_audit.py --json output: mark sets a WC game can't reach")
    ap.add_argument("--depth", type=int, default=4, help="maps walked from an open end")
    ap.add_argument("--json")
    ap.add_argument("--all", action="store_true", help="list unreached sets too")
    a = ap.parse_args()
    reach = None
    if a.reach:
        reach = set()
        for e in json.load(open(a.reach, encoding="utf-8")):
            reach |= {c.lower() for c in e.get("chain", [])}
    grades = set(a.grades.split(","))
    rows = [r for r in audit(a.kinds.split(","), reach, a.depth, a.all) if r["grade"] in grades]
    for r in rows:
        print(f"{r['grade']:7} {r['key']:28} {r['script']}[{r['at']}] map {r['map']}{' (WC copy)' if r['wc_copy'] else ''}"
              f"{'' if r['reached'] else ' UNREACHED'}")
        if r["wc_new_ends"]:
            print("    WC's new open ends:", ", ".join(r["wc_new_ends"]), "| vanilla's:", ", ".join(r["vanilla_ends"]) or "none")
        print("    open ends:", ", ".join(r["open_ends"][:8]) + (" ..." if len(r["open_ends"]) > 8 else ""))
        if r["grade"] != "NO-UNDO":
            print("    undo:", ", ".join(r["undo"]))
        if r["end_warp"] or r["world"]:
            print(f"    Warp works where it ends: {r['end_warp']}; walkable world map {r['world']}; "
                  f"undo trigger on walk maps {r['undo_on_walk']}")
    print(f"\n{len(rows)} sets: " + ", ".join(f"{g} {sum(1 for r in rows if r['grade'] == g)}" for g in ("WC-CUT", "WINDOW", "NO-UNDO")))
    if a.json:
        json.dump(rows, open(a.json, "w", encoding="utf-8"), ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
