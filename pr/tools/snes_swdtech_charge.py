"""SwdTech's charge per technique on the SNES, measured in the windowless harness (snes_harness.py),
for the port's Bushido (WcTest check bushido_charge; players, 2026-12-03: "swdtek 7 though is much
slower" in the PR port than in SNES WC with -fst).

    python tools/snes_swdtech_charge.py [ROM] [--json]

The gauge (C1/7D80): `LDA $0E : AND #mask : BNE + : INC $7B82`; technique = $7B82 / 32 (wraps after
the last one known, $2020 + 1). The mask is $03 in vanilla (a step every 4 frames), $00 with WC's -fst
(swdtechs.py enable_fast_swdtech, ROM 0x17D87: every frame). After the pick, the act waits the SwdTech
command's $10 (C2/067B) on the wait timer ($322C, C2/1193).

New Game (the ROM is only read), A mashed and up held until the first battle; then in battle RAM:
monsters held with Stop and full HP, the other party members' gauges held at 0, slot 0's first
command SwdTech ($07), all eight techniques known ($1CF7 = FF before the battle). For techniques 1-8:
A on the command menu, the gauge's first step, A once $7B82 / 32 reaches the technique, then the frame
the wait is set ($322C = $10) and the frame it's ready (C2/11B2: $322C back to $FF/$FE).
Charge = ready - the A press that opened the gauge (SwdTech chosen on the command menu): the soonest a
player can have technique N.
"""
import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import prdata as P  # noqa: E402
from snes_harness import Snes  # noqa: E402

FPS = 60.0988
MASK = 0x17D87          # the gauge's frame mask (ROM offset)


def run(rom, frames=60000):
    s = Snes(rom)
    rd, rd16, wr = s.rd, s.rd16, s.wr

    def wr16(a, v):
        wr(a, v & 0xFF)
        wr(a + 1, v >> 8 & 0xFF)
    with open(rom, "rb") as f:
        f.seek(MASK)
        mask = f.read(1)[0]
    step = mask + 1
    try:
        while rd(0x1503) != 0xC1:              # to the first battle (NMI jump bank C1)
            wr(0x1CF7, 0xFF)                     # every SwdTech known
            k = s.frame % 40
            if k < 2:
                s.press("a")
            elif 10 <= k < 30 and (s.frame // 2000) % 2:
                s.press("up")
            else:
                s.release()
            s.run(1)
            if s.frame > 200000:
                raise RuntimeError("no battle by frame 200000")
        s.release()
        while not rd(0x3AA0) & 1:
            s.run(1)
        s.run(240)
        monsters = [x for x in range(8, 20, 2) if rd(0x3AA0 + x) & 1]
        wr(0x202E, 0x07)                         # slot 0's first command: SwdTech
        out = {"rom": os.path.basename(rom), "mask": mask, "known": rd(0x2020), "speed": rd(0x3B19),
               "atb": rd16(0x3AC8), "techs": []}
        order = [1, 1, 2, 3, 4, 5, 6, 7, 8]   # the first turn a warm-up (its wait timer reads oddly)
        k, tech, state, t_open, t_step, t_pick, t_set, c_step, t_inc = 0, 1, "menu", None, None, None, None, None, None
        last_c, last_w = rd(0x7B82), rd(0x322C)
        for _ in range(frames):
            for x in monsters:
                wr(0x3EF8 + x, rd(0x3EF8 + x) | 0x10)
                wr(0x3AF1 + x, 0x12)
                wr16(0x3BF4 + x, 20000)
            for x in (2, 4, 6):
                wr16(0x3218 + x, 0)
            wr16(0x3BF4, rd16(0x3C1C))
            press = False
            if state == "menu":                  # A every 24 frames until the gauge moves
                press = s.frame % 24 < 2
            elif state == "gauge" and t_inc is not None and rd(0x7B82) >> 5 == tech - 1:
                press = True
                state, t_pick = "picked", s.frame
            s.press("a") if press else s.release()
            if state == "menu" and press and s.frame % 24 == 0:
                t_open = s.frame                 # the press that opens the gauge (its first frame)
            s.run(1)
            c, w = rd(0x7B82), rd(0x322C)
            if state == "menu" and c != last_c:
                state, t_step, c_step, t_inc = "gauge", s.frame, c, None
                s.release()
            elif state == "gauge" and t_inc is None and c == (last_c + 1) & 0xFF:
                t_inc = s.frame                  # the gauge's first step up
            if w != last_w:
                if w not in (0xFF, 0xFE) and state == "picked":
                    t_set, state = s.frame, "wait"
                elif w in (0xFF, 0xFE) and state == "wait":
                    start = t_open
                    rec = {"tech": tech, "a_press": start, "gauge_reset": t_step, "first_step": t_inc,
                           "picked": t_pick, "wait_set": t_set, "ready": s.frame,
                           "gauge_frames": t_pick - start, "wait_frames": s.frame - t_set,
                           "charge_frames": s.frame - start, "charge_s": round((s.frame - start) / FPS, 3),
                           "first_count": c_step, "act_wait": last_w}
                    if k > 0:
                        out["techs"].append(rec)
                    k += 1
                    state = "rest"
                    rest_until = s.frame + 90
                    if k >= len(order):
                        break
                    tech = order[k]
            if state == "rest" and s.frame >= rest_until:
                state, t_step = "menu", None
            last_c, last_w = c, w
        return out
    finally:
        s.close()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("rom", nargs="?", default=P.VANILLA_ROM)
    ap.add_argument("--json", action="store_true")
    a = ap.parse_args()
    r = run(a.rom)
    if a.json:
        print(json.dumps(r, indent=1))
        return
    print(f"{r['rom']}: gauge mask ${r['mask']:02X} (a step every {r['mask'] + 1} frames), techs known index {r['known']}, "
          f"Speed {r['speed']}, $3AC8 {r['atb']}")
    for t in r["techs"]:
        print(f"  tech {t['tech']}: gauge {t['gauge_frames']} frames, wait {t['wait_frames']} (${t['act_wait']:02X}), "
              f"first step +{t['first_step'] - t['a_press']}, charge {t['charge_frames']} frames = {t['charge_s']:.2f} s (first count {t['first_count']})")


if __name__ == "__main__":
    main()
