"""Brave New World's rules runtime in Worlds Collide (-bnw, "Use BNW rules"): one source, BNW's repository.

  python pr/tools/wc_bnw_sync.py [--ref origin/main | --bnw-dir DIR]   sync pr/plugin/BnwRules from BNW
  python pr/tools/wc_bnw_sync.py --verify                               the copy is exactly what a sync wrote
  python pr/tools/wc_bnw_sync.py --check [--ref REF | --bnw-dir DIR]    the copy matches BNW at REF (drift)

The source is github.com/thomasjteachey/ff6pr-brave-new-world: every .cs file of pr/plugin/BnwPlugin but Plugin.cs
(BNW's own BepInEx entry; WcPlugin/WcBnwShim.cs stands in for it) and of pr/plugin/Rules (-> BnwRules/Rules). BNW's
BnwHost installs the rules for a host (Options.Standalone = false); WcPlugin/WcBnwRules.cs calls it and switches the
rules per seed (BnwHost.SetActive). WC compiles the copy with BNW_RULES_SWITCH, where BnwGate.Active is a field.

What a sync writes besides BNW's text: the gate. At the top of every Harmony patch method (a method a patch call
names, or one with Harmony's injected arguments) and of every callback handed to one of the kit's policy registries
(BattleCalcs, StatusChanges, Counters, ... : REGISTRIES below) it puts `if (!BnwGate.Active) return ...;` with the
neutral answer (a prefix lets the game's method run, a policy abstains with null, an observer does nothing). A
registration the tool doesn't know, a callback it can't gate, or a `+=` on a kit event it doesn't know stops the sync:
classify it here (REGISTRIES, UNGATED, EVENTS) so a new BNW rule never runs ungated in WC's other games.
BnwHost.cs, which wires the rules up, gets no method gates; there the gate goes into each on/off predicate handed to a
kit module (`() => damageRules.Value` -> `() => BnwGate.Active && (damageRules.Value)`), outside the Standalone parts.

pr/plugin/BnwRules/SOURCE.json records BNW's commit and each written file's SHA-256 (line endings ignored).
--verify needs no BNW checkout (WC's own CI: .github/workflows/bnw-rules.yml): it fails when a file was edited by
hand. --check rebuilds the copy from BNW in memory and fails when it differs (BNW's CI runs it against WC's main:
a BNW change that hasn't reached WC). Never edit the copy: change BNW, merge it there, then sync here.
"""
import argparse
import hashlib
import io
import json
import os
import re
import subprocess
import sys
import tarfile

HERE = os.path.dirname(os.path.abspath(__file__))
WC_ROOT = os.path.dirname(os.path.dirname(HERE))
REPO = "thomasjteachey/ff6pr-brave-new-world"
CLONE_NAME = "ff6pr-brave-new-world"
SRC_PLUGIN, SRC_RULES = "pr/plugin/BnwPlugin", "pr/plugin/Rules"
SKIP = {"Plugin.cs"}
HOST = "BnwHost.cs"          # wires the rules up: gate_host
NO_GATE = {"BnwGate.cs", HOST}   # the switch itself, and the host's entry (it runs whether the rules are on or not)
GATE = "BnwGate.Active"
GATED = re.compile(rf"\b{GATE[:-6]}(Active|On)\b")

# The kit's policy registries: Class.Method -> the registration's callbacks are BNW rules. A method group or a lambda
# that calls one BNW method is gated in that method.
REGISTRIES = {
    "BattleCalcs.RegisterBase", "BattleCalcs.RegisterMultiplier", "BattleCalcs.RegisterOverride",
    "BattleCalcs.RegisterClamp", "BattleCalcs.Observe",
    "StatusChanges.RegisterForcedMiss", "StatusChanges.ObserveAttempts", "StatusChanges.Observe",
    "Counters.RegisterEligibility", "Counters.ObserveFiled",
    "SnesCommandAvailability.Register", "SnesCommandAvailability.RegisterRelease",
    "BattleActionEnd.Observe", "BattleActCreation.Observe", "BattleActQueue.ObserveSubmission",
    "BattleCover.RegisterGuard", "BattleCover.ObserveCovered", "BattleCover.ObserveHits",
    "BlackBeltCounters.RegisterChance",
    "StatusTickHooks.RegisterDamage", "StatusTickHooks.RegisterRegen", "StatusTickHooks.RegisterInterval",
    "BattleOpening.RegisterType", "BattleOpening.RegisterGauges",
    "BattleReflect.ObserveReflected", "BattleLifecycle.ObserveVictory", "FieldCellEntry.Observe",
    "SnesEquipmentAccess.Register", "SnesSteal.Apply", "SnesCharacterJoin.Apply", "SnesRecruitLevels.Apply",
    "SnesVeldtReturn.Apply",
}
# Registrations whose callbacks stay ungated: test and harness commands, BNW's own event SysCall names (only BNW's
# events call them), the AI rule set (BnwEnemyAi's mod answers Active), BNW's own test registries.
UNGATED = {
    "Harness.Register", "EventSystemCalls.RegisterNamespace", "EventSystemCalls.RegisterExact", "SnesAiRules.Register",
}
UNGATED_SUFFIX = (".RegisterHarness",)
# kit events BNW may subscribe to with `+=`: bookkeeping only (a rule goes through a registry)
EVENTS = {"BattleLifecycle.Entered", "BattleLifecycle.FormationReady", "BattleLifecycle.Exited"}
# kit modules switched as a whole instead of by a callback: who turns them off when the rules are off
SWITCH = "WcPlugin/WcBnwRules.cs"
SWITCHED = {
    "EffectLooks.Install": SWITCH,   # Mana Battery's look (WcBnwRules.Update: EffectLooks.Use)
    "SnesStatusClock.Use": HOST,     # BnwHost.SetActive
}
UNCOVERED = "the gate can't cover every rule:\n  "
# files of tests and probes: their inline lambdas run only in BNW's harness runs
TEST_FILES = re.compile(r"(Tests?|Probe|Harness|AiFights|DreamTest)\.cs$")

INJECTED = re.compile(r"\b__(instance|result|state|originalMethod|args|\d)\b")
PATCH_LINE = re.compile(r"prefix\s*:|postfix\s*:|finalizer\s*:|transpiler\s*:|HarmonyMethod|Hooks\.Patch|PatchFirst|\.Patch\(")
NAMEOF = re.compile(r"nameof\(\s*(?:[A-Za-z_][A-Za-z_0-9]*\.)*([A-Za-z_][A-Za-z_0-9]*)\s*\)")
DECL = re.compile(r"^(?P<ind>[ \t]*)(?P<mods>(?:(?:public|internal|private|protected|unsafe)\s+)*)static\s+"
                  r"(?P<mods2>(?:(?:public|internal|private|protected|unsafe)\s+)*)"
                  r"(?P<ret>[A-Za-z_][A-Za-z_0-9<>\[\],.?]*(?:\s*\?)?|\([^()]*\)\??)\s+(?P<name>[A-Za-z_][A-Za-z_0-9]*)\s*\(", re.M)
CALL = re.compile(r"\b((?:[A-Za-z_][A-Za-z_0-9]*\.)*)([A-Z][A-Za-z0-9_]*)\.((?:Register|Observe)[A-Za-z]*|Apply)\s*\(")
SWITCH_CALL = re.compile(r"\b([A-Z][A-Za-z0-9_]*)\.(Install|Use)\s*\(")
STANDALONE_IF = re.compile(r"\bif\s*\(\s*(?:\w+\.)?Standalone\s*\)\s*")
EVENT_ADD = re.compile(r"\b(?:[A-Za-z_][A-Za-z_0-9]*\.)*([A-Z][A-Za-z0-9_]*)\.([A-Z][A-Za-z0-9_]*)\s*\+=\s*"
                       r"(?:\(?\s*[A-Za-z_][A-Za-z_0-9, ]*\)?\s*=>|[A-Z][A-Za-z_0-9.]*\s*;)")


class SyncError(Exception):
    pass


# ---------------------------------------------------------------- C# text helpers

def match_paren(text, i, open_c="(", close_c=")"):
    """index just past the bracket matching text[i]"""
    depth, j = 0, i
    while j < len(text):
        c = text[j]
        if c == open_c:
            depth += 1
        elif c == close_c:
            depth -= 1
            if depth == 0:
                return j + 1
        elif c == '"':
            j += 1
            while j < len(text) and text[j] != '"':
                j += 2 if text[j] == "\\" else 1
        elif c == "'":
            j += 1
            while j < len(text) and text[j] != "'":
                j += 2 if text[j] == "\\" else 1
        elif text.startswith("//", j):
            j = text.find("\n", j)
            if j < 0:
                return -1
        j += 1
    return -1


def split_args(argtext):
    """top-level comma split of the text between a call's parentheses"""
    out, depth, cur, j = [], 0, [], 0
    while j < len(argtext):
        c = argtext[j]
        if c in "([{":
            depth += 1
        if c in ")]}":
            depth -= 1
        if c == '"':
            k = j + 1
            while k < len(argtext) and argtext[k] != '"':
                k += 2 if argtext[k] == "\\" else 1
            cur.append(argtext[j:k + 1])
            j = k + 1
            continue
        if c == "," and depth == 0:
            out.append("".join(cur).strip())
            cur = []
        else:
            cur.append(c)
        j += 1
    if "".join(cur).strip():
        out.append("".join(cur).strip())
    return out


def strip_comments(t):
    """the text with // comments blanked (same length), so a commented-out call is not read"""
    out, j = [], 0
    while j < len(t):
        if t[j] == '"':
            k = j + 1
            while k < len(t) and t[k] != '"':
                k += 2 if t[k] == "\\" else 1
            out.append(t[j:k + 1])
            j = k + 1
        elif t.startswith("//", j):
            k = t.find("\n", j)
            k = len(t) if k < 0 else k
            out.append(" " * (k - j))
            j = k
        else:
            out.append(t[j])
            j += 1
    return "".join(out)


def patch_names(text):
    """names a Harmony patch call names (nameof(X) / "X" on a patch line, (method, nameof(X)) lists)"""
    out = set()
    lines = text.splitlines()
    for i, ln in enumerate(lines):
        window = " ".join(lines[i:i + 3])
        if PATCH_LINE.search(ln) or PATCH_LINE.search(window):
            out.update(m.group(1) for m in NAMEOF.finditer(ln))
            out.update(re.findall(r"(?:prefix|postfix|finalizer)\s*:\s*\"([A-Za-z_][A-Za-z_0-9]*)\"", ln))
    out.update(re.findall(r"\(\s*[A-Za-z_][A-Za-z_0-9.]*\s*,\s*nameof\(([A-Za-z_][A-Za-z_0-9]*)\)\s*\)", text))
    return out


def static_methods(files):
    return {m.group("name") for text in files.values() for m in DECL.finditer(text.replace("\r\n", "\n"))}


def callbacks(files):
    """{method name: reason} of BNW methods the kit calls back through its registries; raises on what it can't place"""
    names, problems = {}, []   # names: {file: {method: registry}}
    methods = static_methods(files)
    for rel, text in files.items():
        if rel in NO_GATE:
            continue
        t = strip_comments(text)
        for m in CALL.finditer(t):
            cls, meth = m.group(2), m.group(3)
            key = f"{cls}.{meth}"
            po = m.end() - 1
            pe = match_paren(t, po)
            if pe < 0:
                continue
            args = [re.sub(r"^[a-z][A-Za-z0-9_]*\s*:\s*", "", a) for a in split_args(t[po + 1:pe - 1])]   # named args
            fns = []
            for a in args:
                if "=>" in a:
                    fns.append(a)
                elif re.fullmatch(r"[A-Z][A-Za-z0-9_]*", a):
                    if a in methods:
                        fns.append(a)
                    elif re.search(r"\b(?:Func|Action)<[^;=]*>\s+" + a + r"\b", t):
                        problems.append(f"{rel}: {key} gets the delegate field {a}: hand it a method the gate can reach")
            if not fns:
                continue
            if key in UNGATED or key.endswith(UNGATED_SUFFIX):
                continue
            line = t[t.rfind("\n", 0, m.start()) + 1:t.find("\n", m.start())]
            if ".Standalone" in line:
                continue   # BNW's own game only: a host installs its own (and asks BNW's policy while the rules are on)
            if meth == "Apply" and key not in REGISTRIES:
                # a kit module's Apply with a delegate: a rule the gate can't reach (give the module an on predicate)
                if any("=>" in a or re.fullmatch(r"[A-Z][A-Za-z0-9_]*", a) and a not in ("Config",) for a in fns):
                    if not re.match(r"(Snes|Equip|Battle|Status|Leap|Flag|Float|Ordinary|Cursed|Airborne|Auto|Throw|Grid|Ability)", cls):
                        continue   # BNW's own classes (CoverRules.Apply(h) ...) take no delegates the kit calls
                    if all(GATED.search(a) or not ("=>" in a or a[:1].isupper()) for a in fns):
                        continue
                    problems.append(f"{rel}: {key}(... {', '.join(fns)}) hands the kit a delegate: gate it in BNW's source "
                                    f"(BnwGate.On / BnwGate.Active) or list {key} in REGISTRIES")
                continue
            if meth != "Apply" and key not in REGISTRIES:
                if cls.endswith(("Tests", "Probe")) or cls in ("PartyEvents", "HarnessItems", "HarnessBattle", "AiFights",
                                                               "DreamTest", "SceneTests", "EngineTests", "AuditTests", "AtbTests"):
                    continue   # BNW's own registries of tests (they take the Harmony only)
                problems.append(f"{rel}: unknown registration {key}: list it in REGISTRIES (gate its callbacks) or UNGATED")
                continue
            for a in fns:
                if "=>" not in a:
                    names.setdefault(rel, {})[a] = key
                    continue
                body = a.split("=>", 1)[1].strip()
                cm = re.fullmatch(r"([A-Z][A-Za-z0-9_]*)\s*\(.*\)\s*;?", body, re.S)
                if cm:
                    names.setdefault(rel, {})[cm.group(1)] = key
                elif TEST_FILES.search(rel) or re.search(r'"[^"]*\btest\b[^"]*"', t[po:pe]):
                    continue
                elif re.search(r"BnwGate\.Active", body):
                    continue
                else:
                    problems.append(f"{rel}: {key} gets an inline lambda ({body[:60]}...): make it call a BNW method, "
                                    "or test BnwGate.Active in it")
        for m in EVENT_ADD.finditer(t):
            key = f"{m.group(1)}.{m.group(2)}"
            if key not in EVENTS and not TEST_FILES.search(rel):
                problems.append(f"{rel}: `{key} +=`: list the event in EVENTS (bookkeeping) or move the rule to a registry")
    if problems:
        raise SyncError("the gate can't cover every BNW rule:\n  " + "\n  ".join(problems))
    return names


def gate_text(t, patch, calls, rel):
    """t with the gate at the top of each patch method (patch: names) and kit callback (calls: names)"""
    out, pos, done, odd = [], 0, set(), []
    for m in DECL.finditer(t):
        name, ret = m.group("name"), re.sub(r"\s+", "", m.group("ret"))
        po = m.end() - 1
        pe = match_paren(t, po)
        if pe < 0:
            continue
        params = t[po:pe]
        is_patch = name in patch or bool(INJECTED.search(params))
        is_call = name in calls
        if not is_patch and not is_call:
            continue
        outs = re.findall(r"\bout\s+(?:\([^)]*\)|[^,()]+?)\s+(\w+)\s*(?=,|\)$)", params)
        sets = "".join(f"{o} = default; " for o in outs)
        if ret == "void":
            value = ""
        elif is_patch and ret == "Exception" and "__exception" in params:
            value = " __exception"   # a finalizer passes the exception on
        elif ret == "bool" and is_patch:
            value = " true"
        elif ret.endswith("?") or ret in ("string", "object") or (ret[:1].isupper() and not is_patch and ret not in ("Boolean", "Int32")):
            value = " null"
        else:
            odd.append(f"{rel}: {name} returns {ret}: no neutral answer to gate it with")
            continue
        stmt = f"if (!{GATE}) {{ {sets}return{value}; }}" if outs else f"if (!{GATE}) return{value};"
        rest = t[pe:]
        after = pe + (len(rest) - len(rest.lstrip()))
        ind = m.group("ind")
        if t.startswith("{", after):
            body_start = after + 1
            if t[body_start:body_start + 200].lstrip().startswith(f"if (!{GATE})"):
                done.add(name)
                continue
            out.append(t[pos:body_start])
            out.append(f"\n{ind}    {stmt}")
            pos = body_start
            done.add(name)
        elif t.startswith("=>", after):
            semi = t.find(";\n", after)
            if semi < 0:
                odd.append(f"{rel}: {name}: expression body without an end")
                continue
            expr = t[after + 2:semi].strip()
            out.append(t[pos:pe])
            out.append(f"\n{ind}{{\n{ind}    {stmt}\n{ind}    {'' if ret == 'void' else 'return '}{expr};\n{ind}}}")
            pos = semi + 1
            done.add(name)
        else:
            continue   # a declaration without a body (abstract/extern): not a hook
    out.append(t[pos:])
    return "".join(out), done, odd


def standalone_spans(t):
    """[(start, end)] of the statements under `if (o.Standalone)`: BNW's own game only, never a host's (t: no comments)"""
    out = []
    for m in STANDALONE_IF.finditer(t):
        end = match_paren(t, m.end(), "{", "}") if t.startswith("{", m.end()) else t.find(";", m.end()) + 1
        if end > m.end():
            out.append((m.start(), end))
    return out


def gate_host(text, rel):
    """BnwHost.cs with the gate in every on/off predicate (`() => ...`) it hands a kit module. Raises on a callback that
    is neither a predicate nor a log line."""
    t = strip_comments(text)   # same length: the positions are the text's
    own = standalone_spans(t)
    edits, odd = [], []
    for m in CALL.finditer(t):
        if any(a <= m.start() < b for a, b in own):
            continue
        po = m.end() - 1
        pe = match_paren(t, po)
        if pe < 0:
            continue
        at = po + 1
        for arg in split_args(t[po + 1:pe - 1]):
            start = t.index(arg, at)
            at = start + len(arg)
            if "=>" not in arg or GATED.search(arg):
                continue
            on = re.fullmatch(r"((?:[a-z]\w*\s*:\s*)?\(\s*\)\s*=>\s*)([^{].*)", arg, re.S)
            if on:
                edits.append((start, at, f"{on.group(1)}{GATE} && ({on.group(2)})"))
            elif not re.fullmatch(r"\w+\s*=>\s*(?:Plugin\.)?L\.Log\w+\(.*\)", arg, re.S):
                odd.append(f"{rel}: {m.group(2)}.{m.group(3)} gets {arg[:60]}: no on/off predicate to gate")
    if odd:
        raise SyncError(UNCOVERED + "\n  ".join(odd))
    for start, end, new in sorted(edits, reverse=True):
        text = text[:start] + new + text[end:]
    return text


def check_switched(files):
    """raises on a kit module installed as a whole (X.Install / X.Use) that nobody is known to switch off"""
    classes = {n for text in files.values() for n in re.findall(r"\bclass\s+([A-Z][A-Za-z0-9_]*)", text)}
    odd = []
    for rel, text in files.items():
        t = strip_comments(text)
        own = standalone_spans(t)
        for m in SWITCH_CALL.finditer(t):
            key = f"{m.group(1)}.{m.group(2)}"
            if m.group(1) in classes or key in SWITCHED or any(a <= m.start() < b for a, b in own):
                continue
            odd.append(f"{rel}: {key} has no on/off predicate: switch it with the rules and list it in SWITCHED")
    if odd:
        raise SyncError(UNCOVERED + "\n  ".join(odd))


# ---------------------------------------------------------------- the copy

def read_bnw(bnw_dir=None, clone=None, ref="origin/main"):
    """({path in BnwRules: text}, BNW commit) from a BNW checkout folder or a clone's ref (git archive)"""
    files = {}
    if bnw_dir:
        commit = git_out(bnw_dir, "rev-parse", "HEAD") or "unknown"
        for sub, dest in ((SRC_PLUGIN, ""), (SRC_RULES, "Rules/")):
            d = os.path.join(bnw_dir, *sub.split("/"))
            for f in sorted(os.listdir(d)):
                if f.endswith(".cs") and not (dest == "" and f in SKIP):
                    with open(os.path.join(d, f), "rb") as fh:
                        files[dest + f] = fh.read().decode("utf-8-sig")
        return files, commit
    commit = git_out(clone, "rev-parse", "--verify", ref + "^{commit}")
    if not commit:
        raise SyncError(f"{clone}: no commit {ref} (git fetch?)")
    data = subprocess.run(["git", "-C", clone, "archive", "--format=tar", commit, SRC_PLUGIN, SRC_RULES],
                          capture_output=True, check=True).stdout
    with tarfile.open(fileobj=io.BytesIO(data)) as tf:
        for m in tf.getmembers():
            if not m.isfile() or not m.name.endswith(".cs"):
                continue
            base = os.path.basename(m.name)
            if m.name.startswith(SRC_PLUGIN + "/") and m.name.count("/") == SRC_PLUGIN.count("/") + 1 and base not in SKIP:
                files[base] = tf.extractfile(m).read().decode("utf-8-sig")
            elif m.name.startswith(SRC_RULES + "/") and m.name.count("/") == SRC_RULES.count("/") + 1:
                files["Rules/" + base] = tf.extractfile(m).read().decode("utf-8-sig")
    return files, commit


def git_out(repo, *args):
    r = subprocess.run(["git", "-C", repo, *args], capture_output=True, text=True)
    return r.stdout.strip() if r.returncode == 0 else None


def build_copy(src):
    """{path: gated text (LF)} from BNW's sources; raises SyncError on what the gate can't cover"""
    src = {k: v.replace("\r\n", "\n") for k, v in src.items()}
    patch = {rel: patch_names(text) for rel, text in src.items()}   # a patch call names its own class's methods
    per_file = callbacks(src)
    # a callback named in one file and declared in another (a qualified method group's last name) is gated there
    declared = {rel: {m.group("name") for m in DECL.finditer(text)} for rel, text in src.items()}
    calls = {rel: set() for rel in src}
    for rel, names in per_file.items():
        for n in names:
            home = [rel] if n in declared[rel] else [r for r in src if n in declared[r] and r not in NO_GATE]
            for h in home or [rel]:
                calls[h].add(n)
    check_switched(src)
    out, odd = {}, []
    missing = []
    for rel, text in sorted(src.items()):
        if rel in NO_GATE:
            out[rel] = gate_host(text, rel) if rel == HOST else text
            continue
        new, done, bad = gate_text(text, patch[rel], calls[rel], rel)
        out[rel] = new
        odd += bad
        missing += [f"{rel}: {n}" for n in sorted(calls[rel] - done)]
    if missing:
        odd.append(f"kit callbacks with no static method to gate: {missing}")
    if odd:
        raise SyncError(UNCOVERED + "\n  ".join(odd))
    return out


def digest(text):
    return hashlib.sha256(text.replace("\r\n", "\n").encode("utf-8")).hexdigest()


def manifest(copy, commit):
    return {
        "source": f"github.com/{REPO}",
        "commit": commit,
        "from": [SRC_PLUGIN + " (all but Plugin.cs)", SRC_RULES + " -> Rules/"],
        "written_by": "pr/tools/wc_bnw_sync.py (BNW's text, the gate lines added): never edit these files by hand",
        "files": {rel: digest(text) for rel, text in sorted(copy.items())},
    }


README = """# BNW's rules runtime (generated)

Brave New World's own source (github.com/thomasjteachey/ff6pr-brave-new-world, `pr/plugin/BnwPlugin` but `Plugin.cs`,
and `pr/plugin/Rules`) at the commit in `SOURCE.json`, with a `BnwGate.Active` check at the top of every hook and kit
callback, and in the on/off predicates `BnwHost.cs` hands the kit. WC compiles it with `BNW_RULES_SWITCH` for its -bnw flag (Use BNW rules); `WcPlugin/WcBnwRules.cs` calls
`BnwHost.Install` and turns the rules on per seed.

Never edit these files. Change BNW's repository, merge there, then run `python pr/tools/wc_bnw_sync.py` here.
WC's CI (`.github/workflows/bnw-rules.yml`) fails on a hand edit; BNW's CI fails when this copy is behind BNW's main.
"""


def dest_dir(wc):
    return os.path.join(wc, "pr", "plugin", "BnwRules")


def read_copy(dest):
    have = {}
    for r, _, fs in os.walk(dest):
        for f in fs:
            if f.endswith(".cs"):
                p = os.path.join(r, f)
                with open(p, "rb") as fh:
                    have[os.path.relpath(p, dest).replace("\\", "/")] = fh.read().decode("utf-8-sig")
    return have


def find_clone():
    for base in (os.environ.get("FFPR_REPOS"), os.path.join(WC_ROOT, "..", "..", "repos"), os.path.join(WC_ROOT, "..")):
        if base and os.path.isdir(os.path.join(base, CLONE_NAME, ".git")):
            return os.path.abspath(os.path.join(base, CLONE_NAME))
    return None


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--wc", default=WC_ROOT, help="the Worlds Collide checkout (default: this one)")
    ap.add_argument("--bnw-dir", help="a BNW checkout folder to read (CI); default: the BNW clone's --ref")
    ap.add_argument("--clone", help="the BNW clone (default: <FF PR folder>/repos/ff6pr-brave-new-world)")
    ap.add_argument("--ref", default="origin/main")
    g = ap.add_mutually_exclusive_group()
    g.add_argument("--verify", action="store_true", help="the copy matches SOURCE.json (no BNW needed)")
    g.add_argument("--check", action="store_true", help="the copy matches BNW at --ref / --bnw-dir")
    a = ap.parse_args()
    dest = dest_dir(a.wc)
    have = read_copy(dest) if os.path.isdir(dest) else {}
    try:
        if a.verify:
            with open(os.path.join(dest, "SOURCE.json"), encoding="utf-8") as f:
                m = json.load(f)
            want = m["files"]
            bad = sorted(r for r in want if r not in have or digest(have[r]) != want[r])
            extra = sorted(set(have) - set(want))
            print(f"wc_bnw_sync --verify: BNW {m['commit'][:10]}, {len(want)} files, "
                  f"{len(bad)} edited or missing, {len(extra)} not from BNW" +
                  (f": {(bad + extra)[:10]}" if bad or extra else ""))
            if bad or extra:
                print("  pr/plugin/BnwRules is generated from BNW's repository: make the change there and sync "
                      "(python pr/tools/wc_bnw_sync.py)")
            return 1 if bad or extra else 0
        clone = None if a.bnw_dir else (a.clone or find_clone())
        if not a.bnw_dir and not clone:
            raise SyncError("no BNW clone found: give --clone or --bnw-dir")
        src, commit = read_bnw(a.bnw_dir, clone, a.ref)
        copy = build_copy(src)
        if a.check:
            changed = sorted(r for r in copy if r not in have or digest(have[r]) != digest(copy[r]))
            stale = sorted(set(have) - set(copy))
            print(f"wc_bnw_sync --check: BNW {commit[:10]} vs WC's copy: {len(changed)} differ, {len(stale)} only in WC" +
                  (f": {(changed + stale)[:12]}" if changed or stale else ""))
            if changed or stale:
                print("  BNW's rules changed since WC's last sync: run python pr/tools/wc_bnw_sync.py in Worlds Collide")
            return 1 if changed or stale else 0
        os.makedirs(os.path.join(dest, "Rules"), exist_ok=True)
        for rel, text in copy.items():
            p = os.path.join(dest, *rel.split("/"))
            with open(p, "w", encoding="utf-8", newline="\n") as f:
                f.write(text)
        for rel in set(have) - set(copy):
            os.remove(os.path.join(dest, *rel.split("/")))
        with open(os.path.join(dest, "SOURCE.json"), "w", encoding="utf-8", newline="\n") as f:
            json.dump(manifest(copy, commit), f, indent=1)
            f.write("\n")
        with open(os.path.join(dest, "README.md"), "w", encoding="utf-8", newline="\n") as f:
            f.write(README)
        changed = sum(1 for r in copy if r not in have or digest(have[r]) != digest(copy[r]))
        print(f"wc_bnw_sync: BNW {commit[:10]} -> {dest}: {len(copy)} files, {changed} changed, "
              f"{len(set(have) - set(copy))} removed")
        return 0
    except SyncError as e:
        print(f"wc_bnw_sync: {e}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
