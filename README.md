# Worlds Collide for FINAL FANTASY VI Pixel Remaster

[Worlds Collide](https://github.com/ff6wc/WorldsCollide) 1.4.3, the FF6 open-world randomizer,
played in the Steam Pixel Remaster: make seeds in the game with every option of the website
(presets, pasted flag strings, a seed field), play them, switch between them; saves remember
their seed. Seeds match the website's for the same seed and flags.

## Play

Download `WorldsCollide-PR.zip` from the [latest release](../../releases/latest) and follow its
README: BepInEx 6 (IL2CPP, bleeding edge) and Magicite first, then extract the zip into the
game folder. Steam Deck / Linux: add `WINEDLLOVERRIDES="winhttp=n,b" %command%` to the game's
launch options. The first start takes about ten seconds longer: the mod makes the game data it
works from out of your own copy of the game (no game files are distributed).

On the title screen choose **Worlds Collide**, pick a preset or paste flags, then
**Generate and play this seed** and start a New Game.

Racing: the field menu's **Track** has a **Timer** page with the run's load-free time (map and
save loads don't count, so a PC and a Steam Deck race on equal terms), its splits, and options:
the timer in the screen's corner, what splits (objectives, bosses, checks), and LiveSplit. With
LiveSplit's TCP server on (right-click > Control > Start TCP Server) the mod starts LiveSplit's
timer at a New Game, splits for you, stops it when final Kefka falls and sets its Game Time to
the load-free time.

## How it works

- `pr/plugin/WcPlugin`: the BepInEx plugin (the in-game seed screen, live data apply, WC's
  events, objectives, the track menu, WC's battle rules and the monster AI WC writes).
- `pr/tools`: the generator, run in the game with a bundled Python: WC's own code (the
  `mods/worlds-collide` submodule, untouched) on the ROM's data tables, then the kit's porter
  that turns its output into Pixel Remaster data.
- `kit/`: the [modding kit](https://github.com/thomasjteachey/ff6pr-kit) this mod builds on (a
  submodule): the porter, the build/package/deploy tools, the harnesses. `kit/pr/PORTING.md`
  is the project's status and index, `kit/pr/MODDING.md` the tooling guide.
- `pr/docs/wc.md`: this port's development log (what was built, tested and decided, by date).
- No ROM and no game files: `pr/tools/wc_gamedata.py` + the kit's `pr_bundle.py` make the copies
  the mod works from on the player's machine at first start.

## Build

Needs Windows, FF6 PR with BepInEx 6 and Magicite installed, .NET 6 SDK, Python 3.12, and the US
v1.0 SNES ROM (`rom/vanilla/Final Fantasy III (USA).sfc`, for WC's data tables; never shipped).

    git clone --recurse-submodules <this repo>
    cd pr && python -m venv .venv && .venv/Scripts/pip install -r requirements.txt
    .venv/Scripts/python ../kit/pr/tools/extract.py --game "<your FF6 PR folder>"   # pr/vanilla
    bash ../kit/pr/tools/deploy.sh --wc --pc                                       # build + install
    .venv/Scripts/python ../kit/pr/tools/package_mod.py wc                         # build/dist zip
    .venv/Scripts/python -m unittest tests.test_wc                                 # offline tests

The plugin builds against your game's BepInEx (`-p:GameDir=<folder>` if it isn't
`D:\SteamLibrary\steamapps\common\FINAL FANTASY VI PR`).

## Credits

Worlds Collide by AtmaTek and its contributors (MIT). BepInEx, Il2CppInterop, HarmonyX,
Magicite by Silvris. FINAL FANTASY VI is Square Enix's; this is an unofficial fan mod.
