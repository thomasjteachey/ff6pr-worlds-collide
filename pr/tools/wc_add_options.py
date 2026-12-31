"""Put Extra Options into the player zip: one download has both (issue 133).

    python tools/wc_add_options.py build/dist/WorldsCollide-PR.zip ExtraOptions-PR-<v>.zip [--out ZIP]

The second zip is Extra Options' own FF VI release (github.com/thomasjteachey/ffpr-battle-options), its files unchanged and in
their own places, so a standalone install and this one are the same install: whichever is extracted last is the one that
runs. Its README goes beside its art, because Nexus's check (publish-nexus.yml) wants ours alone at the top.

It must be a version that follows a seed's rules (WcOptions.cs; data/wc_companion.json has the first): an older one is refused here, as the
plugin refuses to start a seed beside one. Run it on the packed zip, before the release gate tests that zip.
"""
import argparse
import json
import os
import re
import shutil
import sys
import zipfile

import kitpath  # the modding kit (this repository's kit/ submodule)
import wc_options

with open(os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "data", "wc_companion.json"), encoding="utf-8") as _f:
    IT = json.load(_f)
NAME, DLL, PLACES, README = IT["name"], IT["dll"], tuple(IT["places"]), IT["readme"]
OURS = "BepInEx/plugins/WorldsCollide/WorldsCollide.PR.dll"
with open(os.path.join(kitpath.TOOLS, "..", "plugin", "PrKit", "OptionRules.cs"), encoding="utf-8") as _f:      # what a DLL that follows rules has in it
    FOLLOWS = re.search(r'VersionKey = "([^"]+)"', _f.read()).group(1).encode("utf-16-le")
PROGRAMS = (".exe", ".bat", ".cmd", ".ps1", ".msi")                  # Nexus quarantines a zip with one


def add(wc_zip, options_zip, out):
    """Write `out`: wc_zip's files, then Extra Options'. Returns how many of the second there are. ValueError when they don't fit."""
    with zipfile.ZipFile(wc_zip) as wc, zipfile.ZipFile(options_zip) as eo:
        ours = set(wc.namelist())
        if OURS not in ours:
            raise ValueError(f"{wc_zip} isn't Worlds Collide's player zip")
        theirs = [i for i in eo.infolist() if not i.is_dir()]
        if DLL not in {i.filename for i in theirs}:
            raise ValueError(f"{options_zip} isn't {NAME}'s player zip for FF VI")
        if FOLLOWS not in eo.read(DLL):
            raise ValueError(f"{options_zip} is too old: it doesn't follow a seed's rules ({IT['first_version']} or later does)")
        unknown = [s for s in wc_options.SETTINGS if s.encode("utf-16-le") not in eo.read(DLL)]
        if unknown:
            raise ValueError(f"{options_zip} doesn't have the settings our flags decide: {unknown}")
        put = {i.filename: PLACES[1] + README if i.filename == README else i.filename for i in theirs}
        odd = sorted(p for p in put.values() if not p.startswith(PLACES) or ".." in p.split("/") or p.lower().endswith(PROGRAMS))
        if odd:
            raise ValueError(f"{options_zip} has files of another place or kind: {odd[:5]}")
        # a zip that has them already gets this version's instead
        keep = [i for i in wc.infolist() if not i.filename.startswith(PLACES)]
        tmp = out + ".new"
        with zipfile.ZipFile(tmp, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
            for source, infos in ((wc, keep), (eo, theirs)):
                for i in infos:
                    name = i.filename if source is wc else put[i.filename]
                    copy = zipfile.ZipInfo(name, i.date_time)
                    copy.compress_type, copy.external_attr = i.compress_type, i.external_attr
                    with source.open(i) as src, z.open(copy, "w", force_zip64=False) as dst:
                        shutil.copyfileobj(src, dst, 1 << 20)
    os.replace(tmp, out)
    return len(theirs)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("wc_zip")
    ap.add_argument("options_zip")
    ap.add_argument("--out", help="default: wc_zip itself")
    a = ap.parse_args()
    out = a.out or a.wc_zip
    try:
        n = add(a.wc_zip, a.options_zip, out)
    except (ValueError, OSError, zipfile.BadZipFile) as e:
        print(f"error: {e}")
        return 1
    print(f"{out}: {n} files of {os.path.basename(a.options_zip)} added ({os.path.getsize(out) // 1024} KB)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
