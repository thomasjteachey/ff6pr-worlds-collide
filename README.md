# Worlds Collide for FINAL FANTASY VI Pixel Remaster

[Worlds Collide](https://github.com/ff6wc/WorldsCollide) 1.4.3, the FF6 open-world randomizer,
played in the Steam Pixel Remaster: make seeds in the game with every option of the website
(presets, pasted flag strings, a seed field), play them, switch between them. Each seed has its
own saves, autosave and quick save (`WorldsCollide/<seed>/` in the game's save folder; Steam Cloud
doesn't sync them). Seeds match the website's for the same seed and flags.

## Play

Download `WorldsCollide-PR.zip` from the [latest release](../../releases/latest) and follow its
README. Install these two first, once, into the game folder (the one with `FINAL FANTASY VI.exe`):

1. BepInEx 6 for Unity IL2CPP, the **win-x64** build, on Steam Deck and Linux too (the game is a Windows
   program there as well, and the linux-x64 build can't load into it). The mod is made with
   [6.0.0-be.697 win-x64](https://builds.bepinex.dev/projects/bepinex_be/697/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.697%2B5362580.zip).
2. [Magicite](https://github.com/Silvris/Magicite/releases), the Pixel Remaster mod loader: extract its
   zip into the game folder, so `Magicite.dll` ends up in `BepInEx/plugins`. **Don't skip it:**
   without Magicite seeds still generate but change nothing in the game (the Worlds Collide screen
   says "Magicite isn't installed").

Then extract `WorldsCollide-PR.zip` into the game folder. Steam Deck / Linux: add
`WINEDLLOVERRIDES="winhttp=n,b" %command%` to the game's launch options. The first start takes about ten seconds longer: the mod makes the game data it
works from out of your own copy of the game (no game files are distributed).

On the title screen choose **Worlds Collide**, pick a preset or paste flags, then
**Generate and play this seed** and start a New Game.

[Extra Options](https://github.com/thomasjteachey/ffpr-battle-options) comes with it: **Config > Extra Options** has SNES
party and enemy sprites, map tiles, battle backgrounds, menus and fonts, each with its own switch (they start off), next to
extras such as Cast Bars and Combat Log. How it looks and reads is up to you. What changes how a run plays is up to the
seed, so everyone on a seed plays the same game:

- The flag screen's **Extra Options** page allows Quick Save, Retry Battle, Turn Order, Tag In, Smart Auto-Battle, the
  Guide, and Enemy HP, MP, ATB, Weaknesses and Steal/Drop, each with its own flag. It can also lift the damage, healing, HP
  and MP caps and change what a level-up heals and who earns EXP. The **Multipliers** page sets HP, MP, damage and ATB
  speed for the party and the enemies, battle speed and random battles.
- Without its flag a setting is off, or at the game's own value, and its row in the Config menu can't be changed. EXP,
  Magic AP and Gil Gain stay at 100%: Worlds Collide has `-xpm`, `-mpm` and `-gpm`. Smooth Walking is always on.
- **Quick Save is off** unless the seed has `-eoqs`: it leaves the main menu, so you save at save points and on the world
  map, as on the SNES. The autosave stays.
- **The Pixel Remaster's boosters are locked**: Boost leaves the Config menu, and the button that turns random battles off
  does nothing. No flag allows them.
- **Brave New World's XP Gain is locked on** in a `-bnw` seed: the row leaves the Config menu.
- These flags change the seed and its hash. A seed with none of them is still the website's.
- Seeds made before this, and Archipelago seeds, leave every setting, Quick Save, the boosters and XP Gain to the player.

A separately installed Extra Options works too, from version 0.5.125. With an older one Worlds Collide makes no seed and
starts none that has these rules, and its screen says so: extract `WorldsCollide-PR.zip` again.

Brave New World randomizer: the flag screen's last page, **Combat Rules > Brave New World** (`-bnw`),
makes Brave New World the seed's base game: Esper Levels and Spell Points, BNW's monsters with their
AI and spells, its items, statuses, formulas, commands and ATB. WC's flags then randomize BNW's version
of what they randomize: esper spells and SP costs, EL and equip bonuses, who may equip each esper,
natural magic, character stats, spell, Lore and summon MP, dances, who equips what (BNW's command relics
and shield rules kept) and prices. A flag that's off leaves BNW's. Characters, commands, checks, rewards,
shops, bosses and scaling are WC's. With the spoiler log on, the BNW espers, natural magic and dances are
listed after WC's sections. Seeds without the flag play exactly as before.

Pixel Remaster combat: **Combat Rules > Pixel Remaster** (`-prc`) fights by the Pixel Remaster's
own battle rules instead of the SNES rules Worlds Collide puts back: the PR's ATB and command waits,
status timers, auto-battle and Bushido charge, Umaro's attack odds, Charm in the hit-rate statuses, the
Offering and Genji Glove penalties on Attack only, and Suplex never missing. The seed itself is the
same: its monsters, their scripts, steals and rewards are WC's. Combat Rules takes one of the two; left at
**SNES (Worlds Collide)**, the seed plays by WC's SNES rules.

Racing: the field menu's **Track** has a **Timer** page with the run's load-free time (map and
save loads don't count, so a PC and a Steam Deck race on equal terms), its splits, and options:
the timer in the screen's corner, what splits (objectives, bosses, checks), and LiveSplit. With
LiveSplit's TCP server on (right-click > Control > Start TCP Server) the mod starts LiveSplit's
timer at a New Game, splits for you, stops it when final Kefka falls and sets its Game Time to
the load-free time.

Race a friend's run: finish a seed and send your friend the file from `BepInEx/WorldsCollide/races`
(`worlds-collide_<seed>_<time>.run.json`: the seed and your times, no rewards). They make the same seed
with the same flags, put the file in their own `races` folder (or leave it in Downloads or on the
Desktop), and pick it in Track > **Race a friend**. From then on the timer in the corner shows how far
ahead or behind they are at each split, and the summary compares the whole run. Both times are
load-free. A file from another seed, other flags or another hash is refused with the reason.

More for runners: an autotracker (`BepInEx/WorldsCollide/tracker.json`, and with `[Tracker]
Server` on, `http://127.0.0.1:16840/tracker.json` plus an OBS overlay page at `/`) with the
seed, time, checks, characters, espers and objectives; an end-of-run summary (Track > Summary:
checks, characters and espers in the order found, battles, party KOs, Copy for Discord, a
`run_summary.txt`) and the seed's spoiler log (Track > Spoilers) once the run is over; soft
reset (hold L1+R1+Start+Select, or F8, for half a second: back to the title); a seed of the day
and of the week on the Seed page (`daily-YYYY-MM-DD` / `weekly-YYYY-Www` with a fixed preset,
so anyone can race them and compare the hash); and a practice mode (Track > Practice: warps,
World of Ruin, checks done / not done, boss refights; it marks the run as practice).

The world map names every place from the start, in the map menu's list and as bright points on both maps, so you can see
where to go. Figaro Castle is named where it stands.

Checks on the map: turn on **Track > Checks > Show checks on the map** to get a yellow dot on the
world map, on the minimap and on the map menu, at each place with a check you can do now. It follows
the Track menu's own rules: with character gating, a character's checks get dots once you find that
character. A town or dungeon has one dot, which goes when its last open check is done, and each world
shows its own. Checks you do from an airship (Search The Skies, the Floating Continent) are marked on
that airship while it's parked. Off by default, remembered between games, and no part of the seed or
its hash.

Archipelago (multiworld): create your YAML for **Final Fantasy 6 Worlds Collide** with
Treasuresanity off. For an archipelago.gg room, open **Worlds Collide → Seed → Archipelago
(multiworld) → Join from room link** at the title screen. Enter the room URL and select your slot
if the room has several WC players. WC downloads the patch, applies the seed and connects.
The last URL is prefilled after restarting. On Steam Deck, **Steam + X** opens the keyboard.
For password-protected rooms, fill in **Password** first.

You can also put a host-provided .apff6wc patch in the Archipelago folder at
BepInEx/WorldsCollide/archipelago, Downloads or Desktop. Select **Generate from the patch**
and enter the connection details, then select **Connect**. Track > Checks shows the
connection. Choose **New Game** for a fresh run, or load a save for the same seed.

## How it works

- `pr/plugin/WcPlugin`: the BepInEx plugin (the in-game seed screen, live data apply, WC's
  events, objectives, the track menu, WC's battle rules and the monster AI WC writes).
- `pr/tools`: the generator, run in the game with a bundled Python: WC's own code (the
  `mods/worlds-collide` submodule, untouched) on the ROM's data tables, then the kit's porter
  that turns its output into Pixel Remaster data.
- `kit/`: the [modding kit](https://github.com/thomasjteachey/ffpr-kit) this mod builds on (a
  submodule): the porter, the build/package/deploy tools, the harnesses. `kit/pr/PORTING.md`
  is the project's status and index, `kit/pr/MODDING.md` the tooling guide.
- `bnw-rules/`: Brave New World's rules, for seeds made with "Use BNW rules" (`-bnw`): a
  [submodule](https://github.com/thomasjteachey/ff6pr-bnw-rules). To leave them out, set the environment variable
  `SharedRules=false`, or add `-p:SharedRules=false` to the plugin's build. Everything else works the same.
- `pr/docs/wc.md`: this port's development log (what was built, tested and decided, by date).
- No ROM and no game files: `pr/tools/wc_gamedata.py` + the kit's `pr_bundle.py` make the copies
  the mod works from on the player's machine at first start.

## Build

Needs Windows, FF6 PR with BepInEx 6 and Magicite installed, the .NET SDK (8 or newer), Python 3.12, and the US
v1.0 SNES ROM (`rom/vanilla/Final Fantasy III (USA).sfc`, for WC's data tables; never shipped).

The plugin runs on .NET 6 (BepInEx's runtime), but its source and the kit's are C# 12, so the .NET 6 and 7
SDKs can't build it: use the .NET 8 SDK or newer.

    git clone --recurse-submodules <this repo>
    cd pr && python -m venv .venv && .venv/Scripts/pip install -r requirements.txt
    .venv/Scripts/python ../kit/pr/tools/extract.py --game "<your FF6 PR folder>"   # pr/vanilla
    .venv/Scripts/python ../kit/pr/tools/kit.py deploy wc --pc                                       # build + install
    .venv/Scripts/python ../kit/pr/tools/package_mod.py wc                         # build/dist zip
    .venv/Scripts/python -m unittest tests.test_wc                                 # offline tests

The plugin builds against your game's BepInEx (`-p:GameDir=<folder>` if it isn't
`D:\SteamLibrary\steamapps\common\FINAL FANTASY VI PR`).

The data behind `-bnw` isn't made from this repository alone. Before `deploy` or `package_mod`, download
`WorldsCollide-PR.zip` from this repository's [latest release](https://github.com/thomasjteachey/ff6pr-worlds-collide/releases/latest)
and set `BNW_PACKAGE` to its path: the data is taken from there.

What another mod could use belongs in the kit. This repository holds only what is Worlds Collide's own, and never uses another
mod's code: see the kit's [three levels](https://github.com/thomasjteachey/ffpr-kit/blob/main/pr/docs/layers.md). CI checks it, and so
does `python kit/pr/tools/layer_check.py --repo . --base origin/main`.

## Credits

Worlds Collide by AtmaTek and its contributors (MIT). Brave New World by Synchysi and its
contributors (the rules behind `-bnw`). BepInEx, Il2CppInterop, HarmonyX,
Magicite by Silvris. FINAL FANTASY VI is Square Enix's; this is an unofficial fan mod.
