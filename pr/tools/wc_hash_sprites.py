"""Worlds Collide's seed hash sprites -> one small PNG the plugin embeds (dev PC: reads the vanilla ROM).

A WC seed's hash is four of WC's 43 hash sprites ("Leo, Chancellor, Figaro Guard, Vargas"), which the
SNES game shows as pictures on its save/load screen. The plugin's Worlds Collide screen draws the same
pictures: each sprite's standing pose (16x24) in its WC palette, one cell per sprite, left to right in
WC's order (sprite_hash.py's hash_sprites). The names and order come from WC's own sprite_hash.py, so
the plugin finds a name's cell by its index there (hash_sprites.txt, embedded beside the PNG).

    python tools/wc_hash_sprites.py [--wc <WorldsCollide source>] [--out <plugin folder>]
"""
import argparse
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kitpath  # noqa: E402,F401
import prdata as P  # noqa: E402
import pr_images  # noqa: E402
import snes_charsprites as C  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
SHEET = 0x5C0          # bytes WC's hash table steps by: 46 4bpp tiles, more than the standing pose needs
CELL_W, CELL_H = 16, 24


def hash_table(path):
    """[(name, file offset, palette)] from WC's sprite_hash.py (read as text: it imports WC's constants)"""
    text = open(path, encoding="utf-8").read()
    rows = re.findall(r'HashSprite\("([^"]+)",\s*0x([0-9a-fA-F]+),\s*(\d+),\s*(\d+)\)', text)
    if not rows:
        sys.exit(f"no hash sprites in {path}")
    return [(n, int(a, 16) - 0xC00000, int(p)) for n, a, p, _ in rows]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--wc", default=os.path.join(HERE, "..", "..", "mods", "worlds-collide"))
    ap.add_argument("--out", default=os.path.join(HERE, "..", "plugin", "WcPlugin"))
    a = ap.parse_args()
    table = hash_table(os.path.join(a.wc, "sprite_hash.py"))
    rom = open(P.VANILLA_ROM, "rb").read()
    rom = rom[len(rom) % 0x8000:]                       # a copier header, if any
    standing = C.data()["poses"][str(C.data()["frames"]["Default_01"]["pose"])]
    w = CELL_W * len(table)
    out = bytearray(w * CELL_H * 4)
    for i, (name, at, pal) in enumerate(table):
        tl = C.tiles(rom[at:at + SHEET])
        colors = C.palette(rom[C.PALETTES + pal * 0x20:C.PALETTES + pal * 0x20 + 0x20])
        px = C.pose(tl, standing)
        for y in range(CELL_H):
            for x in range(CELL_W):
                v = px[y][x]
                if v:
                    o = (y * w + i * CELL_W + x) * 4
                    out[o:o + 4] = bytes(colors[v]) + b"\xff"
    os.makedirs(a.out, exist_ok=True)
    png = os.path.join(a.out, "hash_sprites.png")
    open(png, "wb").write(pr_images.png(w, CELL_H, bytes(out)))
    open(os.path.join(a.out, "hash_sprites.txt"), "w", encoding="utf-8", newline="\n").write(
        "\n".join(n for n, _, _ in table) + "\n")
    print(f"{png}: {len(table)} sprites, {os.path.getsize(png)} bytes")


if __name__ == "__main__":
    main()
