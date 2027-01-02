# Worlds Collide on the Pixel Remaster

Owner: the Cross-mod coordinator. Moved verbatim from `pr/PORTING.md` on 2026-11-20 (roadmap item 5); `git log --follow` / the split commit trace any paragraph. Status rows stay in `pr/PORTING.md`.

## Live progress (newest first)

- 2027-01-01: **`-bnw` is turned off, and `ff6pr-bnw-rules` is private again**, until the user says otherwise.
  - The text beside the flag in `wc_seed.PORT_FLAGS` is the switch. A flag with one (`TURNED_OFF`) has no row
    (`wc_flags_export.py`) and makes no seed (`wc_seed.py` stops with the reason, whatever wrote the flags: a paste, a patch, the harness's `wcseed`). The screen takes `-bnw` out of
    flags that are pasted, typed or copied from an earlier seed, and says so.
  - **Since 0.6.88 the rules aren't in the download either** (the user: "ensure the release to nexus doesn't have the bnw rules").
    `SharedRules` is now `false` unless the environment says `true`, and one variable decides all three parts: the rules in the
    plugin (`WcPlugin.csproj`), their data (`wc_bnw_overlay.py make`) and their scripts in the generator (`wc_bundle.RULES_TOOLS`).
    `publish-nexus.yml` refuses a zip that has any of them.
  - A seed made with `-bnw` before that isn't played: New Game and Load are held back and the screen says why
    (`WcOptions.Problem`). Its monster pictures are made by the rules, so it would be a broken game, not a plain one.
  - To offer it again: empty that text, run `wc_flags_export.py`, build with `SharedRules=true`, take the check out of
    `publish-nexus.yml`, and put the README's section back.
  - A clone skips `bnw-rules/` (`update = none`). Ours needs `git submodule update --init --checkout bnw-rules`.
  - Batches that make a `-bnw` seed (`wc-bnw-*`, `wc-shared-rules*`, `wc-xp-gain-new`, the gate's) can't until then.
- 2027-01-01: **Brave New World's XP Gain is locked on in a `-bnw` seed** (the user: "New -bnw seeds fix XP Gain at its normal
  setting; no seed flag for it"). Off gave no EXP and twice the gil, so two racers on one seed could play by different rules.
  - `wc_seed.json` "options" has `"xp_gain_off": false`; a seed without it (made before, or multiworld) leaves it to the player.
  - `WcOptions.HoldXpGain` answers the rules' `BnwHost.Options.HoldXpGain`: no XP Gain row, and EXP and gil as with it on. The
    player's own choice isn't touched, so it still holds in their other seeds.
- 2026-12-31: **The Pixel Remaster's own boosters are locked in a seed** (issue 133: asked, and the reporter said yes). The EXP,
  Magic AP and gil multipliers stay at 1x and random battles on. There is no flag to allow them: `-xpm`, `-mpm`, `-gpm` and
  `-eoef` are the seed's own.
  - `wc_seed.json` "options" has `"boosters": false`; a seed without it (made before, or multiworld) leaves them to the player.
  - `WcOptions.NoBoosters` turns on the kit's `BoosterLock`: no Boost entry in the Config menu, no random battle button on the
    field, and values a save brings are put back.
- 2026-12-31: **The seed decides Extra Options' gameplay settings, and Quick Save** (issue 133; the user: "One WC download; seed
  flags lock the options; old standalone versions blocked").
  - `tools/wc_options.py` has the flags (`-eo..`), in two pages of the flag screen, Extra Options and Multipliers. Port flags like
    `-bnw`: taken out before WC runs, put back into what it seeds its dice with and hashes. No flags: the website's seed.
  - `wc_seed.json` "options": `quick_save`, and `settings`, which `WcOptions.cs` gives to Extra Options through the kit's
    `OptionRules` (the one place that knows the keys and the text; the user: "so i only have to change in one place"): `player` leaves a setting to the player, a value holds it
    there, and a gameplay setting that isn't named is at the game's own value. So one that Extra Options gets later is off in a
    seed until it has a flag here. Neither mod has the other's code; Extra Options' name and
    files are in `data/wc_companion.json`.
  - Quick Save (menu entry 8) leaves the main menu without `-eoqs`, as Save does with `-nosaves` (WcTrack). `-nosaves` also keeps
    Retry Battle off whatever the flags say: before, it worked in such a seed.
  - Seeds made before this have no "options" and change nothing; multiworld seeds don't get them (their YAML can't say them).
  - Extra Options is in the player zip: `tools/wc_add_options.py <our zip> <its release zip>`, after packing and before the gate.
    An Extra Options that doesn't follow rules (before `first_version` in that file) is refused there; with one installed the screen says so, makes no seed,
    and New Game and Load are held back in a seed with rules. A seed whose flags need it isn't started without it either.
- 2026-12-31: **`ff6pr-bnw-rules` is public** (issue 132: nobody else could build Worlds Collide). A plain
  `--recurse-submodules` clone brings it (no `update = none` any more). Not everyone can read the releases the `-bnw`
  data is made from, so `wc_bnw_overlay.py make` also takes a Worlds Collide release as `BNW_PACKAGE` and copies its finished
  data. That is for others' builds: a release of ours is packed without `BNW_PACKAGE`, from BNW's newest release.
- 2026-12-27: **`-bnw` compiles BNW's own source; nothing is synced any more.** BNW's rules moved to a repository of their own,
  `ff6pr-bnw-rules` (private), which Brave New World and Worlds Collide both have as their `bnw-rules/` submodule. The
  generated copy (`pr/plugin/BnwRules`) and its sync tool are gone. This brings `-bnw` from the sync of 01f9224 to BNW main
  9114dee, everything in the entry below and what BNW has merged since included.
  - The gate each hook needs (`if (!BnwGate.Active) return`) is in that source, and its `tools/gates.py` (its CI) fails on a
    rule without one.
  - Check it out with `git submodule update --init --checkout bnw-rules` (`update = none`: a plain `--recurse-submodules`
    clone of this public repository skips it). `-p:SharedRules=false` builds without the rules (`WcNoRules.cs`); without that
    switch an empty `bnw-rules/` stops the build, so a release can't leave them out unnoticed.
  - The rest of WC reaches BNW's rules through `WcBnwRules` alone.
  - **The -bnw data comes with it:** packing WC (`pr/modkit.json`, `post_plugin_build`) runs `tools/wc_bnw_overlay.py make`,
    which builds `build/wc-bnw/bnw` from Brave New World's newest GitHub release and the two ROMs. `BNW_PACKAGE` names another
    package (a zip or an installed copy), `BNW_ROM` the ROM. `test_wc_bnw_random.Overlay`, run with `WC_BNW_DIR` on that
    folder, fails on data older than the rules.
- 2026-12-27: **The Coliseum's menu as in SNES WC** (issue 109). With `-crm` the wager list has one item to bet a line and its
  prize beside it (`menus/coliseum.py`), a prize `-crvr` hides as question marks. It replaces the description's "Prize:" line of
  2026-12-17. With or without `-crm`, a bet is final, as on the SNES: the fighter screen, where the opponent shows, has no way
  back (C3/AE0F reads only the A button), and the party can't run from the match, which in the remaster keeps the wager. The
  remaster's own "bet this?" question comes before the opponent is shown and can still be declined. All of it is the kit's
  (`SnesColiseumMod.PrizeColumn`, `FinalWager`, `CanRun`; kit `pr/docs/hooks.md`, "FF6 Coliseum").
- 2026-12-27: **Zozo Tower is the World of Balance's only**, as in SNES WC. Its `event/mt_zozo.py` (entrance_event_mod) moves
  the drunk on Zozo's entrance: before the rusted door in the World of Balance, on (38, 58) in the World of Ruin, the one cell
  the pub's door (38, 57) is reached from. The port had only the first half, so its tower could be climbed in both worlds.
  - **Measured on the SNES** (a real `-cg` seed in an emulator, every cell the party can walk to from the world map, window
    jumps included): in the World of Ruin 958 cells, none in the tower's top (0xE2); in the World of Balance 1867, 276 of them
    there; in the World of Ruin with only the drunk moved off, the same 1867 and 276. He just talks, and never leaves.
  - **The port:** `mt_zozo_way_in` and `zozo_drunk_files` lay a drunk of our own on that cell in the World of Ruin (layer
    `ev_wc_zozo_drunk`, `pushed` off: the party shoves vanilla's aside) and hide vanilla's meanwhile. Still open there, as on
    the SNES: the street with the Rust-Rid's seller, and maps 384-388, the clock's (386) among them. Shut: the pub (389) and
    all past it (390-395).
  - `wc_places.py` marks Zozo Tower in the World of Balance only. The seed's logic and hints never named a world for it.
  - A layer the mod adds needs a source in `wc_npcs.BASES`, or the bundle isn't built: now an offline test too.
  - In the game (laptop, headless; workshop batches `wc-zozo-wor.json` and `-before`, `wc-zozo-marks.json` and `-before`):
    10 of 10. The old build walks into the pub in the World of Ruin; now ten seconds of walking at the door, and two from
    either side, end at the drunk. The door in the World of Balance (after a trip to the other world too), the seller and the
    clock's room are open, an old save in the pub walks out past the drunk, and one at the tower's top gets the reward.
- 2026-12-27: **`-bnw`: the espers' physical bonus and the left hand's strikes, fixed as in BNW** (BNW 01f9224; found on the user's Deck in
  BNW, same lines here). A `-bnw` seed's espers are copies of BNW's with their equip bonuses, so both faults were in WC too:
  - An esper's +25% physical (Alexandr's in BNW, any esper's in a seed) reached the game as x0.25: its wearer did a quarter of
    the damage. Now x1.25 (laptop, seed bnwtest1, where Ifrit has it: 62 -> 77 a hit).
  - With two weapons, the left hand struck with the right hand's weapon effects and Battle Power. Now each has its own.
  - The +25% magic was right. These are rules of the plugin, not of the seed: seeds made before play right too.
  - `BnwRules` is synced from BNW 01f9224: the BNW commit of the last sync (094e44d) and this fix, nothing else.
- 2026-12-27: **`-bnw` is up to date with Brave New World 0.26.140** (ef5735e; the copy was from 12-17). Players of -bnw seeds get BNW's Morph, summed damage increments, the boss rule for fractional
  spells, the 9999 cap on HP-based hits, cured Dance/Rage cancelling the queued turn, Mana Battery's own animation and the
  readable esper menu; new seeds also get BNW's current data (Magitek, the last battle's AI, monster bits, texts).
  - **The gate had a hole:** the sync never looked at `BnwHost.cs`, so an on/off predicate BNW hands a kit module there
    (`SnesHpAmountCap`, `SnesUndeadAbsorb`) ran in normal seeds too. `gate_host` puts the gate into each, and the check fails
    on a callback it can't gate or a kit module installed as a whole that nobody switches (SWITCHED: `EffectLooks`, which
    `WcBnwRules.Switch` turns on and off with the rules).
  - **The -bnw data is made, not in git, and each release used to carry over the last one's** (`BepInEx/WorldsCollide/bnw`,
    built 12-17). New rules with the old data run on their fallbacks. Packing WC makes it now (the entry above).
  - **Only new rows in tables no seed puts back** (`battle_effect_asset`, `monster_flag_group`): BNW's go in past
    EFFECT_OFFSET / FLAG_GROUP_OFFSET, so a normal seed played next in the same session finds the game's own.
  - **Four fights keep the seed's AI** (`STAGED`): BNW ends Ultros on Esper Mountain by Sketch alone, once Relm has come, and
    WC takes her arrival out, so its script could leave a fight without an end. The others are formations WC doesn't have.
  - Tests: test_wc_bnw_random (`Overlay`, `Switched`); in game WcTest `bnw_rules` (the new rules on, off, on
    again), `rules_off` (a normal seed has none of them), `bnw_tower`; harness `wcseed <seed> <preset> -bnw` makes a seed with
    extra flags, so one session can go from a normal seed to a -bnw one and back.
- 2026-12-26: **Four places checked for the right world.** Against SNES WC's source and ROM and in the game:
  - **The auction (`auction_house.py`), fixed:** the World of Ruin's Jidoor (map 288) has its own copies of sc_e_0422/0423, byte
    for byte the World of Balance's; only map 111's were changed, so the ruined world's house said "Today's auction is over."
    for good and sold neither reward. `auction_houses` changes both. `test_every_rooms_copy_of_a_changed_script_is_changed`
    holds every script to that; WcTest `auction_1_wor` / `auction_2_wor` (the plans no longer set ScenarioFlag1 203).
  - **Mt. Zozo (`mt_zozo.py`), fixed:** WC sells the Rust-Rid in the World of Ruin only, with `-cg` once Cyan is found, and
    stands the drunk before the rusted door in the World of Balance. The port tested neither. `mt_zozo_way_in`: the seller's
    "This place is dangerous!" in the World of Balance, the door rusted shut there (also for a save that has opened it).
  - **The map menu's Figaro Castle, fixed:** WC's three one-time repairs were ScenarioFlag4 132-134, the game's own map points
    (gps_point.csv's map_flag 900-902: Narshe, Figaro Castle in its own desert, in Kohlingen's), so beating Vargas named the
    castle at Kohlingen. They are 87-89 now. The two worlds also share one pair of flags for two castles, which vanilla's
    collapse scene (never played here) resets: `castle_map_points` sets them on each world map's load from where that world's
    castle is, once the party has been to it (90).
  - **Gau's Father's House (`gau_father_house.py`), right as it is:** SNES WC changes map 0x73 (World of Balance) only; the
    World of Ruin's house is another map (0x83, the PR's Map_20470) with just the old man in it.
- 2026-12-17: **One Combat Rules page for `-bnw` and `-prc`** (the user: "bnw and pixel remaster combat are mutually
  exclusive and should be on the same page"). wc_flags_export.PORT_SECTIONS is one section, "Combat Rules", with one
  choice row (Brave New World / Pixel Remaster); its Off reads "SNES (Worlds Collide)" (WcScreen.ChoiceOff). The
  flags and seeds are unchanged: a pasted `-bnw -prc` still loads (BNW wins, as before) until the row is changed.
- 2026-12-26: **The run tools are the kit's, and a friend's run can be raced.** RunClock, LiveSplitClient, TrackerServer and
  the game side of the timer, tracker, soft reset, practice mode and Track pages moved to the kit (`PrKit/Seeds`: `RunTimer`,
  `RunTracker`, `SoftReset`, `RunPractice`, `RunPages`; kit `pr/docs/hooks.md`, "Seed runs"). `WcTimer`, `WcTracker`,
  `WcSoftReset` and `WcRunPages` keep only what is WC's: what counts, the ending's call, the JSON's lists, the warps, the preset.
  Settings, files and texts are as they were; a soft reset now also ends the scene or battle it cuts short, which could keep
  the next New Game's opening from running (seen in Career Day). New: Track > Race a friend (kit `RunRace`), the gap beside the corner's clock,
  a finished run saved to `BepInEx/WorldsCollide/races`. In game: WcTest check `race`, batch `wc-run-tools.json`.
- 2026-12-17: **Coliseum prize in the wager's description** (the user: "can we see rewards in the actual description
  like bnw"). With `-crm`, moving the cursor over a wager puts "Prize: <item>" above its description, as BNW does
  (the kit's `SnesColiseumMod.FormatPreview`); a prize `-crvr` hides reads "Prize: ???", a wager with none "Prize:
  None". Without `-crm` nothing is added. WcTest `coliseum=1` checks every wager's line against the game's own
  hidden answer and that the 5 Coliseum hooks are in.
- 2026-12-11: **Use PR Combat Rules (`-prc`)** (the user: "add a flag to revert the snes combat rules and defer to PR").
  A port flag (wc_flags_export.PORT_SECTIONS, now "Combat Rules"; wc_seed.py takes it out before WC runs, nothing to
  generate). WcPrCombat follows the active seed each frame and turns off WcParity's kit rules (SnesAtb,
  SnesStatusTicks, SnesAutobattle), WcSwdTech's gauge and WcSnesRules (SnesUmaro, the hit-rate lists via
  SnesHitRates.Set, SnesRelicPenalties, SnesSuplex). Kept: WC's data and SNES enemy scripts (WcEnemyAi), ability
  scaling, steals, rewards, and the kit fixes that aren't SNES rules (AutoTargets, ThrowRecovery, SnesEquipmentMax).
  `-bnw` wins (BNW's rules are built on the SNES engine); BNW's HostHitRates puts back the lists WcPrCombat picks.
  WcTest check `pr_combat`; batch build/batches/wc-pr-combat.json (workshop).
- 2026-12-11: **0.6.57: -bnw seeds made in game get BNW's caps** (the user's Deck: level-2 Edgar and Cyan at Attack 255
  in a -bnw seed generated in game). The seed's game_constant_int (BNW: attack 65535, level 50, stats 255) was set, but
  the game reads every cap through GameConstantIntUtility's key -> row dictionary, built once from the rows it first
  saw; LiveData sets new row objects, so the startup caps (the PR's 255 / 99 / 128) stayed until a restart. Kit
  LiveData.Caches (kit branch wc-0.6.57-constants) drops that dictionary after game_constant_int rows are set. WcTest
  bnw_rules checks the caps and a row replaced in game reaching GetValue1ByKey.
- 2026-12-10: **0.6.55: -bnw re-applies WC's monster and weapon flags to BNW's data** (follow-up of 0.6.54).
  tools/wc_bnw_random.py: -ss/-sd/-ssd shuffle BNW's steals / drops (the PR's drop_rate 100/87/12 read back as the
  SNES's common + rare slots) among BNW's named monsters, that percent random from WC's pool with get_excluded's items
  by their BNW role (-nmc: Dirty Undies; no Exp. Egg or dash item in BNW), final battle's drops kept; -escr on BNW's own
  "can't run" bits (bosses keep BNW's), and without it BNW's bits now reach WC's battle parties (the overlay never
  carried monster_party); -bnu clears BNW's undead bosses (species bit + flag group, port.flag_group_with); -rnc gives
  Nightshade's Rage BNW's special (427 Spore Pod); command_weapons in wc_seed.json = BNW's Runic/Bushido lists, -stra
  every weapon. -scan (WcItems.Flag_Postfix) and -saw (kit BattleCalcs multiplier on BNW's Atma) already work under
  BNW's rules: checked in WcTest bnw_rules. BNW's per-monster facts come from `wc_bnw_overlay.py monsters` (vanilla +
  BNW ROM on the dev PC -> bnw/monsters.json: no ROM data ships). wc_run.py dumps WC's boss / final-battle ids.
  The overlay's new rows no longer land on the port's (wc_bnw_overlay.relocate, before the paste): a real moogle cup
  port had condition_group group 2003 (rows 4202-4210), function_group 2001-2002 and job_group 70-93 under BNW's; they
  move past BNW's with their references (columns by name, function 10/12 value1 = condition group, 46 = random
  ability group). content 1885/1886 and ability 301/307 collide too but are the same relocated spells on both sides
  (BNW's whole rows and names win); ability 7600-7710 (the port's special copies) are referenced only by AI files the
  overlay replaces. attribute_group, ability_random_group and content_flag_group: the port made none. Tests:
  pr/tests/test_wc_bnw_random.py (24); WcTest bnw_rules (seed loot / escapes / undead / Rage live as generated, the
  generator's summary, BNW's undead bosses not undead, Runic/Bushido lists, -scan, -saw x2 on BNW's Atma).
- 2026-12-10: **0.6.54: -bnw is a BNW randomizer** (the user: "with the bnw flag, you still need to randomize esper shit.
  i'm trying to DESIGN a BNW randomizer based on WC basically"; every WC flag randomizes BNW's version of the same thing,
  a flag that's off leaves BNW's; the equip bonus follows the EL bonus flags; gear equipability keeps BNW's locks).
  tools/wc_bnw_random.py runs after the overlay, on WC's flags as WC's argparse read them (wc_run.py dumps
  <dump>_args.json with WC's spell / chest tier tables) and on a random stream of the seed's own: espers (-ess/-essrr/
  -esr/-esrt spells, a spell keeping its BNW SP; -elr/-elrt SP via SP_FOR_RATE; -ebs/-ebr EL bonus from BNW's 16 kinds and
  the equip bonus from BNW's 26; -eer/-eebr users, never Gogo/Umaro; -emps/-emprv/-emprp summon MP; WC's removed
  learnables), natural magic (-nm1/-nm2 move BNW's Terra/Celes lists to WC's learners read from WC's ROM; -rnl/-rns),
  Bushido/Blitz at BNW's levels for the seed's command holders (-sel/-bel: all), -csrp on BNW's stats, -mmp*/-lmp* MP
  (and -scan/-warp/-u254), -das dance steps, -ie*/-ier* + -mca (BNW's no-encounter relic) with BNW's locks (an item BNW
  gives no one stays no one's; Thief Glove / Heiji's Coin: the seed's Steal / Slot holders and Gogo; Dragoon Seal, Sage
  Stone, Soul Box, Gem Box, Daryl's Soul: BNW's characters; no shield for Cyan or Sabin), -npi/-sebr/-sesb/-sprv/-sprp
  prices. -npi prices what BNW has no price for too (PRICELESS; WC's own list is vanilla's priceless items), and the nine
  slots BNW left empty (ABSENT) are never dealt: tools/wc_absent_items.py has WC deal another item of the same kind and
  shop tier, on a random stream of its own (tests: test_wc_absent_items.py). Every equipable item's job group is found again by its character set (the overlay could replace a job_group
  row the seed's port had made). The espers go to wc_seed.json `bnw_espers` (BnwData's schema) and to learning type 2;
  the plugin loads them while the seed is active (WcSeeds.BnwEspers -> BnwHost.SetEspers -> BnwData.SetEspers; BNW's
  own for a seed made before 0.6.54). With -sl the spoiler gets BNW Espers / Natural Magic / Dances sections. Not yet
  re-applied (BNW's values stand): steal/drop shuffles (-ss/-sd/-ssd), monster flags BNW's rows replace (-escr, -bnu,
  -scan's Scan-all), -rnc, -saw, -stra. Tests: pr/tests/test_wc_bnw_random.py (14), WcTest `bnw_rules` (the seed's
  espers live, unlike BNW's, as in the spoiler, switching back and forth; stats/MP in range; the locks).
- 2026-12-10: **0.6.51: Use BNW Rules (`-bnw`)** (the user: "use BNW rules: EL/SP, enemies/spell behaviors ported
  over, all combat rules from BNW"; BNW's combat over a normal seed, BNW wins conflicts; ships publicly). The flag sits
  in its own section after WC's (wc_flags_export PORT_SECTIONS); wc_seed.py takes it out before WC runs, then
  tools/wc_bnw_overlay.py lays BNW's changed cells over the seed: monsters (not their pictures), AI scripts (327 slots),
  abilities, items, weapons, armor, statuses, groups, growth, EXP, constants, learning, character base stats (not
  for a character BNW leaves out: Gogo has 0 HP there) and 1483 system text lines (data: BepInEx/WorldsCollide/bnw,
  built from a BNW install). In the plugin, BNW's own source (the bnw-rules/ submodule) is compiled in with BNW_RULES_SWITCH: every BNW hook checks BnwGate.Active, which
  WcBnwRules sets from the active seed's flags each frame (BnwHost.SetActive: ATB numbers, status clock, hit
  rates, esper store; item effects, relic constants and command weapons stay until a restart after leaving a
  -bnw seed). WC's steal, SwdTech, relic penalty, Suplex and esper bonus/equip rules stand down while it's on, and
  WcEnemyAi doesn't run. Kit (branch wc-0.6.51-bnw-rules 0b4c5a2 on 088d11d): shared single-mod modules keep a list
  and pick the latest switched-on mod. Not in yet: BNW's monster pictures (WC keeps the PR's), BNW's formations,
  shops, starting gear and commands (WC's). WcTest `bnw_rules` (rules on, Fire 18 MP / power 25, ATB K 75, BNW's
  enemy AI, a battle logs BNW damage) and `enemy_ai` on a seed without the flag (WC's AI, BNW's rules off): ff6-mod
  pr/build/batches/wc-bnw-rules.json on the laptop with the exact zip. BNW's own build with the gates: bnw-zombie-auto
  PASS on the laptop.
- 2026-12-10: **0.6.50: no unit of an earlier battle in a new battle's act** (kit SnesAiHost, BNW 0.26.91's fix).
  Enemy AI targets (SnesAiTargets) were kept in maps keyed by act and unit addresses and cleared only when a later
  enemy act was made, so a new battle's party act at a reused address could get an earlier battle's party member back
  (12-10 BNW Deck freeze: a second strike hit the old unit and its throw waited on a missing sprite). Now `planned` and
  the kept maps clear in Create_Postfix, a kept entry applies only to the attacker it was made for, and a restored unit
  must be in this battle; a dropped entry logs `<who>'s act is at an old enemy act's address`. Harness `aikept stash
  p<N>` / `aikept plant [nocheck]`. Kit pin wc-0.6.50-ai-kept c3b63bd = 0.6.49's wc-0.6.49-learners b01d253 + a30a552.
  Gate: ff6-mod pr/build/batches/wc-0.6.50-gate.json (pr/build/ai-kept/make_gates.py) on the laptop with the exact zip:
  reuse-nocheck reproduces (`Mog -> a monster`), reuse-check drops the entry (`Celes's act is at an old enemy act's
  address`) and returns to the field; both PASS (report 20261210-141242). Zip = 0.6.49's (keeps its port_spells.py) +
  DLL f6b625b7 (reports 0.6.50), SHA-256 33bc9827...102bf6.
- 2026-12-10: **0.6.49: technique learners are the command's holders.** A Moogle Cup player (seed r8spo3v65wxh, Edgar
  holds SwdTech, WC 0.6.13-0.6.17): Bushido "still requires a katana" under -stra. Not the weapon list (90 weapons, as
  bushido_all showed): CommandUtility.IsAvailable is false for a holder who knows no technique, and the port gave the
  level rows (learning.csv type 1) to Cyan's job 3 / Sabin's job 6 only, so a holder away from Cyan learned nothing
  until Cyan joined and StartSkills.Sync shared his. SNES WC (data/swdtechs.py, blitzes.py) makes the command's holders
  the learners (each at its own level, on joining and after battles; -sel / -bel: every character). Kit
  port_spells (branch wc-0.6.49-learners b01d253 on 2817327): under WC_FLAGS each learner job gets the rows, the
  vanilla job keeps them only as a learner (generate.log `sel learners (jobs): [5]; job 3 learns none`). WcTest
  `bushido_holder` (new) and `bushido_all` (now asks the seed's Bushido holder) on r8spo3v65wxh: Edgar joins at level 3
  knowing Fang, Bushido available with his weapon and a dagger on the field and in battle; batch ff6-mod
  pr/build/batches/wc-0.6.49-gate.json on the laptop with the exact zip, PASS. Zip = 0.6.48's + DLL + generator
  tools/port_spells.py. Seeds made before 0.6.49 keep the old rows until generated again.

- 2026-12-10: **0.6.48: a second strike never hits an ally you didn't aim at.** Kit AutoTargets.RepairStale (BNW
  0.26.80's guard, here since 0.6.40) swapped any party member from an earlier battle for the same character in this
  battle; on 12-10 a BNW Deck run showed a two-strike Fight aimed at a monster handing its second strike an earlier
  battle's Mog, which the guard kept on Mog. Now Remember (CreateActFunction prefix) records each party act's side
  when its action is made (monsters / party / both); an old party member in an act made aimed only at monsters
  (attacker not confused) goes to one of this fight's monsters, while a Fight aimed at an ally, a confused attacker
  and a monster's act keep the same character. Log adds `(made aimed at <side>, target type N)`. Kit pin
  wc-0.6.48-stale-side 2817327 = 0.6.47's wc-0.6.47-abilitysort f06f6ca + the BNW 0.26.89 change
  (bnw-0.26.89-stale-side 646475d). Gate: ff6-mod pr/build/batches/wc-0.6.48-gate.json on the laptop with the exact
  zip (pr/build/stale-side/make_gates.py; formation 37, only party member 0 acting in the second battle):
  aimed-at-monsters `Mog -> a monster (made aimed at monsters)` and aimed-at-ally `Mog -> Mog (made aimed at party)`
  both PASS. Zip = 0.6.47's + DLL 11ceee42 (reports 0.6.48), SHA-256 7f6d3f47...2c80c1. No new seed needed.

- 2026-12-10: **0.6.47: Sort and rearrange Lores, Dances and Rages.** The kit's AbilitySort (PrKit/Ff6/AbilitySort.cs,
  from BNW 0.26.85/0.26.87) gives the Abilities menu's Lore, Dance and Rage lists the Sort window Magic has: ID,
  Alphabetical (the shown names), Learned, Custom, and for Lore MP up/down; battle lists read the same stored order.
  Plugin.cs AbilitySorting(), in the option-hook list, only in WcMode. Kit pin wc-0.6.47-abilitysort f06f6ca = wc-0.6.46-feet
  11cf9d9 + MenuKeys (the pin lacked it) + AbilitySort + its choices. Gate: ff6-mod pr/build/batches/wc-ability-sort-nogfx.json
  on the Deck's test copy with the exact zip (first start made the game data in game), the Deck's BNW saves copied under
  WC's names (build/save_sandbox/absort_{leap,thamasa}_WorldsCollide): Gau's Rages Alphabetical then Custom swap, Mog's
  Dances Custom swap, Strago's Lores MP-descending then Custom swap, Magic keeps the game's own choices; all PASS.
  Zip = 0.6.46's + DLL 3a645fed (reports 0.6.47), SHA-256 10b842f0...b418881a. No new seed needed.

- 2026-12-09: **0.6.42: Rage descriptions.** WC's SNES Rage menu shows each rage's second attack
  (menus/rage.py: a spell, or the monster's special as "name: effect"); the PR showed nothing. New seeds
  get that line in each Rage ability's description (the battle's Rage list and the Skills menu): kit
  `port_dances.second_attack_texts`, turned on by `rage_second_attack` (wc_seed.py, profiles.WorldsCollide).
  Names and statuses are the PR's words (Darkness, Sap, Confuse). Seeds made before 0.6.42 keep no text until
  regenerated. Check WcTest `rage_text` (batch wc-rage-text.json).

- 2026-12-09: **0.6.41: a player's report (flashing).** `-frw` / `-frm` now act in the Pixel Remaster through
  the kit's flash limiter (PrKit/FlashLimiter.cs; Extra Options 0.4.86 has the same as a Reduce Flashes
  setting for FF I-VI). The PR's white-outs are not background palette flashes but a full-screen fill
  layer in the effect prefab (Ultima's "Screen", Force Field's "screen_white": 92% white pictures);
  `-frw` hides bright fills and screen-sized glows (Ultima's), bright additive / inverted background flashes and bright white event
  flashes, `-frm` hides every fill and light burst, every background colour flash, the critical-hit
  flash and every event flash. Particles keep running, so timing is unchanged. Check WcTest `flashes`
  (batch wc-flashes.json: three rounds, seed / Off / Most, scored by the share of near-white pixels
  in pictures every 5 frames); diagnostic `flashes_scan` + pr/tools/flash_scan.py.

- 2026-12-04: **0.6.35: Join from room link for Archipelago.** The title-screen Seed page downloads
  the chosen WC slot’s patch from archipelago.gg, applies it and connects. The room link is
  remembered across game restarts. Joining the same room and slot reuses an imported seed.

- 2026-12-03: **0.6.34: Phantom Forest merchant and Burning House parity.** Newly generated seeds place
  the Phantom Train merchant in the room and at the spot selected by SNES Worlds Collide. An existing
  seed without those coordinates keeps its previous placement. Pay for a night at Thamasa's inn to
  start Burning House while the check is open. After the reward, the party wakes at the inn in its
  current world. Later stays return to ordinary inn service.

- 2026-12-03: **0.6.33: the Lone Wolf chase waits for Mog.** WC gates the chase itself
  (lone_wolf.py chase_mod, CD/3D4: ReturnIfAny Mog not recruited); the port gated only the end
  (sc_e_0438), so without Mog the thief ran and then talking at the cliff did nothing. Now
  sc_e_0436 (the cliffs' step trigger at (32, 20)) is gated too (wc_events.lone_wolf_chase).
  Check: build/batches/wc-report-1203.json lone_wolf_chase. Release zip = 0.6.32's + DLL +
  the sc_e_0436 recipe entry + its line in map_20040's key list.

- 2026-12-03: **0.6.32: playtest fixes + SwdTech charge.** From a Discord playtest (MC seed):
  WoR Figaro Castle left on the Kohlingen side stays enterable (sc_map_10020 keeps the castle while
  SF2 169 = 1 and hides the chocobo blockers 180/181 on the door cells); the KT skip sets the stairway's
  story state and goes straight to Kefka's room (the stairway waited for three leaders); Kefka at
  Narshe uses two parties like SNES WC (+ explanation); remembered parties from the Narshe battle /
  Moogle defense are forgotten afterwards (WcEvents.ForgetStrayParties); Banon moved off the Lone Wolf
  path; Mog keeps his gear after the Moogle defense (Illumina). WcSwdTech: Bushido's charge = SNES
  WC's gauge (-fst every frame, else every 4) + the SNES wait; 1.21-4.92 s vs SNES 1.20-4.91 s.
  Checks: build/batches/wc-report-1203.json, wc-bushido-charge.json. The release zip = 0.6.31's +
  the new DLL + 9 recipe entries (the WC event scripts and story messages).

- 2026-12-02: **0.6.31: -saw on the kit's battle calculator phases.** The Atma Weapon rule
  (-saw) is now a multiplier in the shared kit's battle calculator phases (55.4 average damage
  without -saw, 109.8 with it). The release changes only the plugin DLL from 0.6.30.

- 2026-12-02: **0.6.30: shared FF6 hooks.** Worlds Collide uses the shared kit for
  enemy spell scaling, battle lifecycle, roster readiness, accessory rules, encounter
  and map redirects, and auction item grants. Enemy scaling keeps the script's targeting
  order, including when a replacement spell changes how a counter chooses its target.

- 2026-12-01: **0.6.29: equipment percentage HP/MP bonuses.** The shared FF6 kit restores the
  strongest equipped wear-function bonus when the PR's passive scan misses it. WC reuses vanilla's
  HP/MP bonus function groups for six pieces of equipment. In a control run without the hook, Cyan's
  MP hat left 14 MP unchanged; the release DLL raised Mog's MP from 26 to 29 with that hat. The
  release changes only the plugin DLL from 0.6.28; existing seeds and saves need no conversion.

- 2026-11-29 (night): **0.6.22: Archipelago (multiworld)**. The FF6 Worlds Collide apworld ("Final Fantasy 6 Worlds
  Collide"; bigmalletman / Rosalie-A's Archipelago fork, https://bigmalletman.com/dl/ff6wc.apworld, SNI client) is used
  unchanged. What it gives a player: no slot_data; the patch `.apff6wc` (zip) = `archipelago.json` (player_name, server)
  + `gen_data.json` {flag_string, locations: AP location -> item name or "Archipelago Item"}. Its SNES client runs the
  apworld's modified WC (`-ap`: local items placed in the ROM, others' as item 231 "ArchplgoItem"), reads event bits ->
  LocationChecks, items_handling 7, gives our own items found by our checks only once (characters/espers idempotent),
  keeps the received count in SRAM, goal = the victory bit; ids = 6000 + table index (we use the data package by name);
  bosses/dragon statuses are events (no id); no DeathLink in the apworld (so none here).
  PR side: `tools/wc_ap.py` + `wc_seed.py --ap PATCH` (SeedGenerator extra arg `ap`): the patch's flags (its `-sen`,
  the apworld's own starting-espers flag, becomes start espers) through our WC 1.4.3, then every check's rewards
  replaced from the placements by the apworld's location_equivalences (WC event -> AP names by reward index; the port's
  45 reward events and their counts match it exactly), someone else's item = `["ap", 0]`, plus an `archipelago` section
  in wc_seed.json (slot, server, location -> module/index, our local items, every placeable name -> reward). A
  Treasuresanity patch (chest ids as keys) is refused with a message. Game side: the kit's `PrKit/Multiworld`
  (since 2026-12-26; Career Day uses it too): `ApClient.cs` (game-free:
  ClientWebSocket, RoomInfo -> GetDataPackage of every game in the room -> Connect -> Connected / ReceivedItems (index 0
  = all, a gap -> Sync) / RoomUpdate / LocationInfo / PrintJSON; checks kept until the server lists them, the goal
  resent, reconnects 5..30 s, a refusal stops; `host` alone tries wss then ws, local addresses ws first) `ApSession.cs` (checks kept in a file, items in order, the goal) and `ApWebRoom.cs` (room links); and
  `WcArchipelago.cs`, what Worlds Collide knows of them: Seed page rows (patch file from BepInEx/WorldsCollide/archipelago, Downloads, Desktop; Generate
  from the patch; server, port, slot, password (not saved); Connect/Disconnect with its status), config
  `[Archipelago] Host/Port/Slot/AutoConnect` (connects by itself once per seed when its game is loaded); a check =
  `WcEvents.Reward` -> its AP location (offline ones in the seed's `archipelago_checks.json`, tests `-test`); an "ap"
  reward's line names the item and its owner (LocationScouts at connect); items received are given on the field
  (state Player, no event, not during the moogle defense: ScenarioFlag4 130) a few a frame with a toast, characters by
  `WcEvents.Join` (not if recruited), espers / items as WC's checks give them; the count applied lives in the save,
  ScenarioFlag4 115-126 (12 bits; free in WC's 0-131), so an older save gets the later items again, as on the SNES;
  goal at the ending's first call (not in practice); Track > Checks shows the connection, last item in and out.
  Gates: Wc.Tests ApChecks (offline parsing + a real ArchipelagoServer.exe, no window, on the fixture
  `pr/tests/archipelago` = PRPlayer FF6WC + Finder ChecksFinder: both connect, scout, checks both ways, own-item echo,
  reconnect with an offline check, goal seen, wrong slot refused) 0 failures; in game `build/batches/wc-archipelago.json`
  (WcTest check=archipelago, spec `ap=<patch>`): seed from the patch in 14 s, Lete River's line "Found Finder's Map
  Bombs!" and Finder got it, Whelk gave ZoneSeek here and isn't given twice, 25 items from Finder given (11 espers, 4
  characters, 7 items), a reconnect gives nothing twice, the goal reached the other player, then the server's collect
  gave the rest; saves unchanged. Not verified: archipelago.gg over wss, the Deck (Proton) websocket, the newer
  apworld (Aug 2026) generating (the fixture came from the user's installed 2025 copy; names and the patch format
  are the same), a full playthrough. Follow-ups: Treasuresanity (chests as locations), DeathLink if the apworld adds it.

- 2026-11-29 (night): **0.6.21: tools for runners** (the user's five picks after the timer). All in `pr/plugin/WcPlugin`:
  **autotracker** `WcTracker.cs` (game side: once a second builds the JSON from what the Track pages compute, writes
  `BepInEx/WorldsCollide/tracker.json` via .tmp + File.Replace only when it changed; tests write `tracker-test.json`) +
  `TrackerServer.cs` (game-free: a plain TcpListener on 127.0.0.1, no HttpListener/http.sys so it behaves the same under
  Wine; GET /tracker.json, GET / an OBS overlay page, CORS *, OPTIONS 204), config `[Tracker] File/Server/Port` (16840),
  toggles on the Timer page. **Summary**: `RunClock` (still game-free) records Events (objective/check/character/esper/boss,
  once per kind+key, with the time), Battles, Deaths, Practice, in its JSON (0.6.20 files still read); WcTimer's 1 s poll
  feeds it (a New Game's first poll records the starting party/espers at ~0:00; a loaded save's already-done ones are not
  recorded), battles = entering SubSceneManagerMainGame Battle, KOs = a player unit's HP going >0 -> 0 (0.25 s poll in
  battle). Track > Summary page, Copy for Discord (`Summary(maxChars 1900)`: a code block, lists cut to fit), and
  `run_summary.txt` beside run_timer.json at the finish (not in tests). Track > Spoilers shows the seed's wc_log.txt only
  once the clock is finished. **Soft reset** `WcSoftReset.cs`: L1+R1+Start+Select (Input System Gamepad.current, so the
  Deck's Steam Input pad works) or F8, held 0.5 s ([SoftReset]); the game's input is blocked while L+R+Start/Select are
  down (L+R alone stays the battle's escape); refused unless the state at the hold's start was Player/Transport/Message/
  Event/Battle/... (never Menu, Shop, ChangeName, loads); then BC's/the harness's way: fade, MainGame.ChangeState(GotoTitle),
  MainGame.GotoTitle() after 3 s. From a battle it reached the title in 1.9 s with ChangeState alone. The timer keeps
  counting on that title (as after a game over). **Race seeds** (`RaceSeeds` in RunClock.cs, `WcRaceSeeds` in
  WcRunPages.cs): Seed page rows "Seed of the day: daily-YYYY-MM-DD" / "Seed of the week: weekly-YYYY-Www" (UTC, ISO
  weeks), preset `[RaceSeeds] Preset` (default moogle cup), the normal Generate; an already-made one is applied and shows
  its hash. **Practice** (Track > Practice, `WcPractice`): turning it on (A twice) sets RunClock.Practice for the run (no
  LiveSplit: Idle + disabled, no best time, corner "practice", summary "PRACTICE RUN"); warps to WcTest.TourWob/TourWor
  places, World of Ruin on/off (ScenarioFlag2 41 + 97), any ported check done / not done, boss refights
  (WcBattles.Queue(seed boss party)); warps and fights wait until the menus are closed and the state is Player.
  Gates: Wc.Tests (RunnerChecks in TimerTests.cs: record, JSON back-compat, summary + Discord cut, practice best, ISO
  weeks, the HTTP server) 0 failures; `build/batches/wc-runner.json` (WcTest check=tracker / summary (flags -sl) /
  softreset / daily / practice in WcTestChecks/runner.cs) all 5 passed (daily: two generations of daily-2026-11-29 gave the
  same hash). Not verified: a real OBS browser source or community tracker, a real LiveSplit with practice, the combo on a
  real pad / the Deck (headless runs have no pad; TestHold stands in), soft reset from the field or a cutscene (the battle
  case was tested). Released as 0.6.21: WC repo 6a588d9 (kit pin left at fbe6946, the DLL's kit), DLL clone-built, zip =
  0.6.20's + DLL (sha256 2071dc1c...604396, verified by curl), Nexus workflow run 46317130486 success.

- 2026-11-29 (evening): **0.6.20: a run timer for racers** (the user picked "Timer + LiveSplit" from a list of runner
  features). `WcTimer.cs` (game side), `RunClock.cs` + `LiveSplitClient.cs` (game-free, tested by Wc.Tests/TimerTests.cs).
  One run per seed in the seed's folder (`run_timer.json`; test runs never write it): starts when the title is left by a
  New Game (WcSeeds.UpdateNewGame -> LeftTitle), carries on across loads/restarts (an older save never takes time
  back), counts title time only after a game over from a running game, stops at the ending's first SysCall
  (`エンディング用所持キャラクタークローンを作成`, sc_e_1006 only: the script after final Kefka's EncountBoss 472 in
  sc_e_1004; WcEvents.SystemCall_Prefix). Load-free: SubSceneManagerMainGame states Init/ChangeMap/FieldReady/GotoTitle
  and no main-game sub-scene don't count; any frame counts at most 0.1 s (stalls). Splits by polling every second
  (objectives complete, WC boss list, Track checks; what's already done when a session's polling starts never splits),
  `[Timer] Splits` = Objectives (default) / Objectives,Bosses / Bosses / Checks / Kefka; final Kefka always the last.
  LiveSplit's TCP server (`[LiveSplit] Enabled` true, Port 16834): New Game = reset/starttimer/initgametime/setgametime,
  game time paused while our clock doesn't count, setgametime + split, a (re)connect mid-run asks getcurrenttimerphase
  (NotRunning: starttimer; Ended: left alone). Track menu page 5 "Timer": time, best on the seed, splits (+deltas),
  options (Timer on screen, Split on, LiveSplit + server status); `[Timer] Show` draws the time top right (WcScreen).
  Gates: Wc.Tests 0 failures (clock, json, formats, LiveSplit against a stand-in server: New Game to finish, resume
  with NotRunning/Running/Ended, no server); in game build/batches/wc-timer.json (WcTest check=timer: New Game, a
  stand-in LiveSplit in the game, a warp: 8.01 s real, 2.67 s loading, 5.33 s counted; pause/unpause around the load;
  the Timer page builds; split + finish reach LiveSplit) PASS x3. Released: WC repo 245ab0d (kit fbe6946 unchanged), DLL
  clone-built (md5 1bf9bb1a; this folder's build differs only by the kit's unpublished ArtSwap/SnesAi* edits), zip =
  0.6.19's with the DLL swapped, sha256 226add9d...cb5cc41 verified by curl; Nexus workflow 46312296182 success.
  Not covered by a test: the real ending's call (checked by the script data only), the corner drawing (headless draws
  nothing), a real LiveSplit (the stand-in speaks its protocol).

- 2026-11-29 (afternoon): **No python.exe in the player zip: the generator's Python runs inside the game** (Nexus had
  quarantined every WC file, 0.6.2-0.6.18, over the bundled python.exe; the user picked this over a download or a C# port).
  Kit `PrKit/Seeds/EmbeddedPython.cs`: loads generator/python/python312.dll (Py_SetPythonHome + isolated/no-site flags,
  no signal handlers), one worker thread, output through a ctypes callback; each job gets fresh modules (everything not
  from the Python folder is dropped before and after, also non-module objects such as WC's `sys.modules["objectives"] =
  Objectives()`), and its argv/path/meta_path/cwd/environ/recursion limit/logging handlers back. `SeedGenerator.InProcess`
  (WC on; BC still starts python.exe) and `RunScript` (game-data setup). wc_seed.py's WC run goes through
  `tools/wc_pyrun.py` (sys._prkit_sandbox in the game, subprocess elsewhere). modkit.json leaves python.exe and the one
  .bat out of the zip (it stays in build/ for wc_bundle's build/check); wc_bundle DLL_SKIP drops ssl/crypto/sqlite/msi/
  sound/asyncio (Python 35 -> 27 MB, zip 12.5 -> 9.4 MB, no .exe/.bat). publish-nexus.yml now refuses programs in the zip.
  Checked: a console host (same EmbeddedPython.cs, no game) made t1, t2, t1 in one interpreter and after an in-process
  setup from the game: all byte-identical to python.exe's seed folders (wc_parity, 0 differences); cancel mid-seed then
  a seed again: identical. In game (build/batches/inproc-wc.json): two seeds made in process (17.4 s with Python's start,
  4.7 s), applied, New Game on the Blackjack: 0 failures. Deck (Proton, build/batches/inproc-wc-deck.json; remote_batch.py
  runs WC now: `wctest` runs, install_wc = the player zip, WC_ZIP= a given one): the first start's setup in process (17 s),
  both seeds, New Game: 0 failures, with this folder's build and again with 0.6.19's own zip.
  **Released as 0.6.19** (kit fbe6946, WC repo 197570e, zip sha256 2ac7cae1...210e2 = 0.6.18's zip minus python.exe,
  the .bat and 11 unused DLLs, plus the clone-built DLL, wc_pyrun.py and its wc_seed.py patched); Nexus file 683 (main,
  primary). Its Nexus scan: GraphQL modFiles(modId:165, gameId:4335) { version scannedV2 }.

- 2026-11-28 (night): **0.6.16: MP number colours really show** (0.6.15's Image colour is ignored by the damage font
  shader; the kit now sets the digits' material _Color; Ether-type MP heals and MP drain count). WC repo after e9a1def, kit
  9fa5de7, DLL 51073d75, zip = 0.6.15's with the DLL swapped (SHA-256 9f94c9b3...943478b); Nexus workflow success. Gate:
  Wc.Tests, WcAi.Tests 62/62; on-screen check in BNW (same kit code); WC's check=mp_numbers still not run (PC busy).
- 2026-11-28 (night): **0.6.15: MP damage violet, MP recovery light blue in the battle numbers** (the user, all mods;
  the kit's SnesMpNumbers). WC repo e9a1def, kit b10eafb; DLL b6ef70b7 built from the clone; zip = 0.6.14's with the DLL
  swapped (SHA-256 c677582a...beee646); Nexus workflow success. Gate: Wc.Tests 0 failures, WcAi.Tests 62/62, the hooks
  load on the PC (`[mp numbers] Worlds Collide: 2 of 2 hooks`). New WcTest check=mp_numbers (build/batches/mp-numbers-wc.json),
  not run yet: the in-battle check was skipped (the user), BNW/BC's identical kit check passed.
- 2026-11-27 (session "Kit StartSkills"): **0.6.14: skills taken away or taught reach the Abilities menu on a loaded save.**
  A character's abilities are held twice, OwnedAbilityList and AbilityDictionary (by command, filled when a save loads);
  the menu shows an ability known in either, and WC wrote only the list's copy (found on BNW's Gau, the Deck). WC now
  un-learns and teaches through the kit's StartSkills (kit 8c62ad9: Forget / Teach / Knows / Shown / TeachNew over both
  copies): Forget Spells, RepairBuiltIns, FreshRecruit's -srr/-slr/-sdr and Terra's Magitek, Learn Spells / Rages, the
  technique objectives, Magitek Upgrade, -scan/-warp, WcSkills (Knows/Teach/Sync). Kit pin 32d767f -> 8c62ad9 (also
  brings AI-host battle-event talk, port_chests gil gifts, ArtSwap); test_wc's chest test passes the porter's tables.
  Gates: build/batches/wc-14.json 6/6 (skills, natural magic random + own, objectives, seed switch, newgame; the seed
  switch's fail pattern no longer matches "join extras"), wc-14b.json 6/6 (Whelk battle line, search_skies, atb on a
  re-run: the first lost 0.1 s of game time, snes_rules, enemy_ai, seeds/load), test_wc OK, Wc.Tests 0 failures,
  wc_gamedata selftest; on a loaded save (BNW harness `skillcopies`, sandbox deck_gau_20261127, laptop) both copies go
  to 0 and back to 100. Plugin md5 f9aaa9b1.

- 2026-11-25 (coordinator local_7324b381): **0.6.13 released (GitHub v0.6.13 Latest; Nexus file 622 main + primary, mod version 0.6.13), all without a browser.** Enemies' battle
  lines could freeze a fight: 0.6.12's generator wrote the AI shim's ExecMsg row with one integer (port_ai pad=False),
  and Message.Msg reads two, so ViewMes threw every frame (BNW's Vargas stall). Kit 892128a pads new rows and
  SnesAiHost.ViewMes_Prefix repairs old seeds' rows. WC tests never saw it: WcEvents.Msg_Prefix answers every Msg in a
  test run; the new request option msgs=1 lets battle lines run the game's own Msg. Gate wc-13 (build/batches/wc-13.py)
  10/10 PASS, test_wc OK, wc_gamedata selftest, Wc.Tests 0 failures. Source 12f9af1, kit 32d767f; zip sha256
  aee477b39085ff9deabc29db5cccedcab8cffa530d4f87d27f8ee893ec3dca5f; plugin md5 92035905 on the PC and the Deck's shelf.
  Releases now go out with gh (installed for the user) and the WC repo's publish-nexus.yml (wc_publish.py NEXUS_WORKFLOW):
  a published release uploads its zip to Nexus with the repo secret NEXUSMODS_API_KEY (sealed over from the Ivalice repo's
  secret by a one-off workflow; nobody saw it). The file must be uploaded with primary_mod_manager_download true: the
  first 0.6.13 upload (false) stayed non-primary and the mod version didn't move, so it was uploaded again (621 archived).
  Later that day (BNW 0.26.7's run): v3's changelog endpoint wants the mod's uid (game 4335 << 32 | 165), not 165; the
  workflow passes the uid now (WC repo 5fb8f0a) and has a changelog_only manual run, which posted 0.6.13's changelog.

## From the Status section

### WC without an SNES ROM (the user's goal, 2026-11-06: our own randomizer at parity with WC)

Until 2026-11-06 the in-game generator ran WC on the vanilla US ROM, which the bundle carried
(not distributable). Findings:
- WC reads 437,822 bytes of its input ROM (170 regions): data tables (characters, items,
  espers, spells, shops, chests, enemies, formations, coliseum), but also dialogue (134 KB),
  character sprites (126 KB), maps/NPCs/exits, enemy AI scripts, names and palettes.
- It needs all of them: with graphics, dialogue, maps or enemy AI blanked it stops (it decodes
  sprite sheets, dialogue, compressed tilemaps and AI scripts to rewrite them), and it only
  accepts the exact vanilla ROM (a SHA-256 check).
- So "ROM-free" means running WC's randomizing logic on data from the PR's own tables, with
  the ROM-only rewriting (sprites, dialogue, maps, AI text) stubbed out while every random
  draw stays in WC's order, so a seed still matches the website's. `test_wc_xref.py` is the
  yardstick: the same seed through WC on the SNES (testing, with a ROM) and through ours.

Started 2026-11-06:
- `tools/wc_trace.py` records a WC run: every random draw (9,000-10,000 per seed, all through
  Python's random) with the line that made it, and every input byte read, by WC module;
  `--diff` finds the first draw two runs disagree on. `tools/wc_outputs.py` compares the tables
  our port reads and wc_run.py's dumps.
- `tools/wc_romfree.py` (wc_run.py with WC_ROMFREE=1): stand-ins for what WC only rewrites
  (dialogue, maps' NPCs/events/exits, enemy AI scripts, party battle scripts, font widths,
  animation flashes, menu sprites; the SHA-256 check off). WC's AI changes draw once (Rizopas'
  timer): the stand-in makes that draw.
- Result: WC run on a ROM that is zeros except 38,966 bytes of numeric data tables (characters,
  items, spells and skills, espers, enemies and their items, formations, packs, zones, chests,
  shops, rages/sketches/controls, the Coliseum, natural magic, metamorph sets, map properties'
  random-battle bits) makes the same draws, the same tables and the same event choices as on
  the real ROM: 4 of 4 flag sets (both presets, 3 seeds, and open world + random bosses +
  permadeath + NPC tips + original names + custom sprites). No graphics, text, maps, AI, code
  or music needed.
- Done (the user chose to ship the data, 2026-11-06): the generator ships `data/wc_base.bin`
  (`tools/wc_basedata.py`: those tables, plus the names WC and the porter use and the enemy AI
  scripts, so WC's AI changes run as they are and port_ai compiles them as before; 96,576 bytes,
  45 KB compressed, made from the ROM on the dev PC). `tools/wc_seed.py` runs ROM-free wherever
  there's no ROM (FF6_WC_ROMFREE=1/0 forces it): WC's input from that file in memory, its
  output compressed in the work folder (`ff6snes.rom_bytes`), never an .sfc; the porter's
  "vanilla" side is the same input. `tools/wc_parity.py` makes a seed both ways and compares the
  folders: the same for every configuration tried. The bundle has no ROM (it refuses to build
  with one).
- Why it holds: WC only draws from Python's random, and none of the stood-in content changes a
  draw or a table the porter reads; WC's code is untouched, so a website seed is our seed. A
  new WC version needs `wc_basedata.py regions` (fresh traces) and `build`, then the parity
  and cross-reference tests.

### WC without the game's files (2026-11-12, the user asked how to distribute WC)

The player zip carried 1,804 of the Pixel Remaster's own files, byte for byte: `generator/vanilla`
(1,345: master tables, messages, monster AI, map entities), `baseline/files` and
`baseline/vanilla_data` (vanilla copies of what a seed changes) and the Magicite folder's vanilla
copies. Same rule as the ROM: they're made on the player's machine from their own game now.
- `tools/pr_bundle.py`: the PR's UnityFS bundles (LZ4/LZMA blocks, SerializedFile v21, AssetBundle
  m_Container, TextAsset) with the standard library alone, because the bundled Python has no
  UnityPy. Byte-identical to `extract.py` (UnityPy) on all 2,374 text bundles (8,173 files, 30 s;
  WC's 273 in 4 s).
- `tools/wc_gamedata.py`: first (morning) `setup` ran the porter on the player's machine: 3,009 game
  files extracted, then the baseline and the cache rebuilt in fresh processes, 35-42 s. Then (the
  user: "all copies of the game have the same game data", "sure, do that") a recipe made once by
  `wc_bundle.py` (`make_recipe`): each of the 1,633 made files is a copy (468), a game monster AI
  script renamed for its slot (384), a line patch of a game file's canonical JSON (one value a line,
  re-saved compact) or text (243 + 25), a duplicate of another (385), or ours, shipped (128: key
  lists, wc_baseline.json, the cache, which setup re-stamps for the player's folder). Setup reads
  1,584 game files and makes everything in memory: 10 s with the bundled Python (5.5 extract, 4.5
  make), every file checked against its sha1; 18 s inside a busy PC's first start. `vcache.stamp`
  now skips dot-files (`.complete` in the vanilla folder had made every cache stale). The recipe is
  4.2 MB (its patches carry WC's rewritten scripts, which the old zip shipped whole).
  `selftest` (this PC: a build without its game files, set up from the game, compared file by
  file), `status`.
- Checked: setup's output = the dev build's for every file (generator/vanilla 1,345, cache 3,
  baseline 643, Magicite folder 959), and a seed made on the set-up install (bundlecheck, Moogle
  Cup) = the project generator's (wc_parity).
- The packager refuses any file byte-identical to one in pr/vanilla (BNW's zip: none but two
  Magicite key lists, which are asset names and exempt), leaves WC's made parts out (modkit.json
  `package_leave_out`, `package_magicite: false`: 12 MB instead of 18), and refuses WC until the
  plugin runs the setup (`player_setup`). The plugin does: `WcGameData.EnsureSetUp` first thing in
  `Plugin.Load` (WC loads before Magicite, so no restart), checked headless from a removed
  `.complete` (recipe setup: 18 s in Load, startup apply ok; the next starts skip it, 0 failures,
  534/534 Magicite files).

### WC startup time (2026-11-12, the user: "the startup is incredibly slow", "the command prompt before the game is the thing taking forever")

Measured headless on the PC by timestamping the BepInEx log as it's written (a watcher; the log
has no times). Before: 15.0 s of console (BepInEx preloader 2.4, Il2CppInterop 2.8, WC's Load 6.6,
Syldra 0.6, Magicite 2.5) and 32.5 s to the title, 12.8 s of it the opening logos after the data
had loaded.
- Logos (`WcBoot.cs`): SceneSplash (decompiled: `tools/ghidra` patterns for SceneSplash and
  Last.UI.SplashController) goes to the title when Update sees loadFinished, messageIsReady and
  animFinished; OnSplashAnimationFinished sets animFinished and requests the title scene, called by
  the logos' controller after the last logo. A press can't end them early (each logo's own isSkip,
  and SplashController.IsInput is inlined into the logo loop, so hooking it does nothing). A
  SceneSplash.Update prefix calls OnSplashAnimationFinished once the game has loaded; a prefix on it
  drops the logos' own later call. **Removed the same day** (the user: "remove the skip logo stuff, it
  doesn't really do anything"): the logos play again; don't bring the skip back.
- WC's Load (`[wc] load:` line, per-step ms): 6.06 s warm, of which the screen's setup 1.25 s (its
  first touch loads Unity's GUI types), the first hook 0.7 s (Harmony's IL2CPP setup), seed hooks
  0.75, registering WcRunner 0.6, test request 0.6, the gameplay hooks ~15-130 ms per group. The
  screen's setup and every gameplay hook group now run one a frame from WcRunner's first Update
  (`[wc] first frames:` line, 2.2 s over 24 frames); Update and OnGUI wait for them. Load keeps
  config, game data, flags, the logo skip, input, seeds (Init + save hooks), tests and the runner:
  2.96 s.
- Result, warm PC start: console 15.0 -> 10.3 s, title 32.5 -> 19.5 s (with the logo skip, since
  removed: the console's 10.3 s is the deferral's alone). The first start after a
  deploy re-copies the seed's 534 Magicite files (1-4 s more), players don't redeploy. Left:
  BepInEx and Il2CppInterop (~4 s), Magicite and Syldra (~3.4 s), Harmony's setup and WcRunner's
  registration (~1.3 s). The Deck isn't measured yet.

### Deck startup (2026-11-18, the user: "it just took a REALLY long time to load", after Battle Options)

Measured on the Deck (Proton 11, Wine 11) by timestamping the BepInEx log as it's written
(a python follower over ssh, plus per-thread CPU from /proc), WC + Syldra + Battle Options + Magicite:
first frames ~123 s after the process starts. BepInEx to "Chainloader initialized" 8 s, then 24 s
before the first plugin (Il2CppInterop's delegate type registration, plugin scan), WC's Load 20 s,
Syldra ~6 s, Battle Options 0.1.0 27 s, Magicite 32 s.
- Battle Options' 20 s was `AccessTools.TypeByName`: its first call loads every type of every
  interop assembly (0.45 s on the PC). The kit's `Hooks.TypeByName` now asks each assembly by name
  (Assembly.GetType) and Battle Options uses it: its hooks take 0.1 s, its Load 6.9 s (first
  frames ~105 s). Don't use AccessTools.TypeByName in a plugin.
- What remains comes in steps of ~6.6 s at a few kinds of operation: each IL2CPP class
  registration (every mod's runner: WC 6.5 s, Battle Options 6.7, Syldra ~6, Magicite's two types
  ~20), the first Harmony patches of a plugin (WC "input", "seed hooks"), Magicite's plugin
  instantiation. The PC pays ~0.6 s for each. The main thread runs flat out through them,
  alternating with wineserver at ~50% (server round trips), so it isn't waiting. It isn't the .NET
  GC (a probe logged every collection, 0-9 ms pauses) nor the IL2CPP GC (turned off: no change).
- Found (perf on the Deck's main thread: Wine's lookup_unix_name, NtQueryDirectoryFile,
  hash_short_file_name): each step is BepInEx's resolver listing every folder under BepInEx/plugins
  after a failed assembly lookup (Il2CppInterop's Il2CppSystem.Private.CoreLib at every class
  registration). WC 0.6.4 moved its data to BepInEx/WorldsCollide: the steps went to milliseconds.
- Screenshots on the Deck: `gamescopectl screenshot <path>` captures the screen over ssh. A
  Battle Options test run's harness New Game left the field and battles rendering black there
  (the intro rendered; the fade overlay hidden didn't help); in-game shots need a real save.
- Screenshots on the PC, no window: a -Graphics probe run (or `kit.py run <game> --harness
  --graphics`) and the harness's `shot <absolute png> [width [height]] [layers]`. Batch mode draws
  no camera by itself, so shot draws the frame from the game's cameras (2026-11-20 row).

## WC worklist: everything but playtesting (2026-11-05, from a flag-by-flag review)

The user asked for everything except testing to be completed. A review of every WC option
(three research passes over WC's source, the porter and the PR's code) gave this list. Tick
items as they land; P0 first (they affect every or most seeds).

**P0: bugs / every seed**
- [x] Esper learning (port_spells LearningPorter): SNES learn rate as-is, all 5 slots, more rows when needed (was BNW's 100/cost rule, 3 slots)
- [x] Natural magic learners (-nm1/-nm2): WC moves them in assembly (JSR C0/A182); the rows go to the learner's job
- [x] Ability scaling (-ase/-asr, on in standard flags; 2026-11-11: picked when the monster acts, WC's formula and odds, WcAbilityScaling + ability rows 7600-7635; was one spell per script from the unscaled level). Left: the special-attack tiers (0x5E-0x60), bosses that keep the PR's script
- [x] Skills follow commands (Random Unique commands; WcSkills, -sel/-bel rows; headless ok): SwdTech/Blitz/Lore/Dance/Rage holders get learning rows + known skills copied; WcObjectives.Learn by command holder
- [x] Boss / dragon / statue shuffles (WcBattles: Encount/EncountBoss swap, headless ok) (-bbs/-bbr/-drloc/-bmbd/-stloc/-srp3; -fer event packs; -cms): remap by party id at Encount/EncountBoss (External.Misc.CallEncount), WC's replacements exported per seed
- [x] Starting equipment (port_characters, BNW too): PR slot 3 = body, 4 = head; empty = 93/198/199/200, not 0
- [x] -etr randomizes event timers (seconds from WC's ROM), -etn removes them (now -etr removes)
- [x] Chests: EMPTY (-cce), items in vanilla-empty chests, re-bitted chests (now matched by place), -cms monster chests (their battle scripts per seed). Left: -chrm (an item chest can't start a battle without a script), ~50 SNES chests the PR merged into one
- [x] Shops: identical-stock shops pair by their town's neighbours, PR copies (WoB/WoR) take the stock too, -ssf sell fraction
- [x] Morph: WC's double duration in the WoB (TranceConditionFunction rate 0.5 -> 1)
- [x] -escr (monster_party.not_escape from enemies' no_run), -bnu (undead: monster.species bit 0 and the Undead flag 2 in monster_flag_group_id). 2026-11-12: a battle's undead is the flag group, not the species bit (EnemyCharacterParameter's constructor sets CharacterParameterBase.undead from the flags; species only feeds killer weapons: tools/decomp/undead). With species alone, -bnu's bosses (second Behemoth King, Phantom Train, Hidon, Erebus) stayed undead in battle, and the Assassin's Dagger (ASSASIN_WEAPON: HitCalcAssasinWeapon sets an undead target's HP to max on every unresisted hit, no 25% roll) made the second Behemoth King unkillable. port.flag_group_with (2 <-> 0, 8 <-> 4) for WC and BNW (29 BNW monsters change undead); older seeds: wc_seed_upgrade.py rewrites the cell

**P1: options**
- [x] Objective quests: 15 of 15 tracked (battle ones by the event's own party, so WC's swaps still count; Coliseum, auction, Suplex, Cid x2, Injured Lad, checkpoint and Zozo clock hooks; Perform In Opera by the performance's end, wc_events.opera_performance)
- [x] Objective results: Learn Rages, Magitek Upgrade, Max Morph (MagicLearningValue 255), Auto Dog Block/Life 3/Seizure/Overcast (headless ok)
- [x] -sal (joiners at the average level: growth-curve HP/MP, exp, level skills), -stl (start level, port), -eu (Umaro's Equip menu), -sn (port), -fst (Bushido ability_wait / 4), -brl (Duncan's scene waits), -slr/-srr/-sdr (start skills to the command holders), -rnl (rages after every win, no Leap), -dns (no stumble odds), -dda (dance help lists its steps). Left: -llr (level lores' levels)
- [ ] -scis (Sketch/Control always hit, controller stats), -scia (Sketch/Control abilities: tables): the PR's hit roll is battle code not located yet
- [x] -nxppd (EXP not split), -gpm in the wallet, -mpm in the esper learning (WcRewards, 2026-11-21). Left: steal gaps (Thief Glove, empty rare)
- [x] -bmkl (the Marshal's minions: WC's formation 4 ported into parties 5/596 unless -bmkl), -dgne (ports itself: WC's no-run bit and AI)
- [x] Espers: -ebs/-ebr bonuses (WcEspers: MagicStoneData lookups answer as a vanilla esper with that bonus; Speed+2 / HP+100% scaled), -ems multi-summon. Left: -eer/-eebr restrictions
- [ ] Items: done -stra and WC's item bits (Runic/Bushido weapon lists per seed). Left: -csb (the PR counts in code), -saw divisor (the PR's Atma formula is code; WC's tier move is WC's own), item-taught spells (learning type 4), metamorph items, -ccrs scaled chests, -chrm random monster chests
- [x] Auction -ari (the four normal sales give and announce the seed's items; they also count for Win An Auction), -anca (the random pick draws from one fewer and its last value becomes the next sale: the Talkobo's and airship's share spread over the rest, as WC's re-roll, with no new loop)
- [x] -scan (monster flag 1 answers no, Libra 0 MP), flash removal (-frw/-frm: script flashes kept dark; battle animations are the PR's own art), -crm and -ahtc are the PR's own (rewards with ??? for hidden ones; heals in their own color). Left: -ond, -fbs (untested whether the PR's Kefka's Tower allows the skip)
- [x] Character sprites / portraits (-cspr/-cpor): character_asset per seed (battle, field, portrait) for WC ids with PR art (0-13, Soldier, Leo, Banon, Ghost, Kefka); WC's community sprites have no PR art
- [x] Permadeath (-pd): inns/tents/story heals skip fallen characters (FullRecoveryHpAndMp / RemoveAllCondititons / CanRecovery); WC's data (no Life spells, no Fenix Downs) ports itself
- [x] Cross-machine saves: deploy --deck syncs seeds and save-slot records both ways (tools/wc_sync_seeds.py; Steam Cloud carries only the saves)

**P2: large / low value**
- [x] -rc (Zozo clock: WC's time and clues, 2026-11-06)
- [x] -npctips, Y NPC (-y*): left out by choice (cosmetic; off the options screen, 2026-11-06)
- N/A in the PR (no work): -cpal, -cspp (SNES palettes), -emi (PR has it), -rr (deprecated), SNES bug fixes -fe/-fvd/-fs/-fedc/-fr/-fj/-fc (PR's own engine)
- -wmhc (high contrast world minimap): ported (WcMinimap = the kit's HighContrastMinimap: the minimap opaque, colours stretched, party point larger; opaque since 0.6.59)
- [x] Checks on the map (the user, 2026-12-26; our own, not WC's): a dot per place with an open check on the world map's minimap
  and map menu, Track menu > Checks, `[Track] ChecksOnMap`, off by default. The drawing is the kit's `MinimapMarks` (no hooks, no
  polling while it's off); `WcCheckMarks.cs` picks the open checks by the Track menu's rules (done flag, `-cg` + recruited). Places:
  `tools/wc_places.py` names one of the game's own map points per check (gps_point.csv), with story flags where the place moves
  (Figaro Castle, the Lone Wolf) and the airship for the four checks without an entrance; `write_track` puts the positions into
  baseline/wc_track.json (`places`). A new check needs a row there: `test_every_check_has_a_place_on_the_world_map` fails without
  one, `test_check_places_are_where_their_rewards_are` holds it to the room whose script gives the reward. In game: harness `wcmarks`.

- [x] Every place named on the world map from the start (the user, 2026-12-28; our own, not WC's): the map menu's list and the
  bright points, where the remaster waits for the first visit, and for a part of the story with a few (the Imperial Camp, the
  Cave to the Sealed Gate, the Esper Cave, Ebot's Rock). Kit `MapPlaces` (no story flag set); `WcMapPlaces.cs` leaves out the
  points with nothing there in a WC game (the Blackjack's three story stops, the Riverside, the Esper World, the Floating
  Continent, whose way in is the Blackjack's wheel) and names Figaro Castle and the way to the Ancient Castle only where the
  castle stands. `tests/test_map_places.py`; in game: harness `mapplaces`, batch `wc-known-places`.

## Worlds Collide port design (user, 2026-11-05)

The user wants WC "with options WITHIN THE GAME that let you change seed stuff as if you
were on the website", and new seeds **without restarts** (a restart-to-apply design was
rejected). Beyond Chaos and T-Edition are dropped.

- Source: `mods/worlds-collide/` (WC 1.4.3, Python, 435 files / ~50k lines, flags parsed by
  `args/`, flag metadata for a picker via `build-wc-flag-metadata.py`, presets in
  `mods/worlds-collide-presets.json`). WC turns vanilla ROM + flags + seed into a ROM.
- Generation in game: an options screen in the plugin (flag groups from WC's metadata,
  seed field, presets) runs the bundled WC generator and our porter through an embedded
  Python (Windows embeddable runtime; under Proton on the Deck it runs as a Windows
  process too) on the user's vanilla ROM, giving the same PR data our porter writes to
  `mods/WorldsCollide` (master CSV rows, messages, maps, AI scripts).
- Applying it live, no restart: master tables are `MasterManager.GetList<T>()`
  dictionaries; each changed row is rebuilt with the master type's `(string masterLine)`
  constructor (columns in the game's order, as our CSVs are) and put in place. Messages go
  into the MessageManager tables; map entity changes (chests) and AI scripts are swapped
  where they're loaded (hooks on map / monster AI loading). The seed and flags are stored
  with the save (plugin save data), so loading a save re-applies its seed.
- Done (2026-11-05): `tools/wc_seed.py --seed S --flags F [--preset P] --out DIR` runs
  WC's own wc.py (fresh Python process, seeds match the website; needs the US v1.0 ROM,
  `rom/vanilla/Final Fantasy III (USA).sfc` = WC's sha256) and our porter: **~4 s** for a
  seed (2188 rows in 16 tables + 401 map/AI files for Moogle Cup). `LiveData.cs` applies such
  a folder to the running game: every master row rebuilt with the type's own
  `CreateMaster(line)` (MasterBase.LineParse, positional columns) and set in
  `MasterManager.GetList<T>()[id]`; messages via MessageManager (headless test: 2188 rows
  applied, monster 1 HP 50 -> 40, item 1 price 500 -> 54, Terra Vigor 30 -> 33, no
  restart). `MasterBase.Parse<T>(csv)` returned nothing for our CSVs (unused).
  Magicite (strings in Magicite.dll: TextAsset_bytesPatch, ResourceManager_CheckCompleteAsset,
  ReadAllText) serves mod files when the game loads each asset, so per-seed map/AI files
  can be overwritten in the active Magicite folder (files must exist at startup).
- Done (2026-11-05, WcPlugin v0.1.0): the in-game screen, generation and live apply, see
  "Worlds Collide in game" below. Headless tests pass (two seeds made in game in 4-9 s and
  applied live, rows and files checked, vanilla restored, a save loaded through the hook).
- What data can't carry: WC's open world, objectives and recruitment are event-script
  rewrites (WC `event/`): they need PR event-script edits per map (PR events are
  per-map JSON scripts) plus plugin logic (objective tracking, unlock conditions).
  That is the bulk of the WC port.

## Worlds Collide in game (pr/plugin/WcPlugin, 2026-11-05)

How a player uses it: the title screen's menu has an entry "Mods" ("Worlds Collide" in WC
mode), between Extras and Options (F7 anywhere also opens it) -> Mod: Worlds Collide ->
restart once. (2026-11-05: the first version used a note in the screen's corner and the
Select button; the user found the note jarring, and Select isn't bound on the Deck.) Then on the title
screen: Seed page = preset, seed (type it, or left/right for a random one), the flag string
(edit as text, paste from the website with Ctrl+V or "Paste flags from clipboard"),
"Generate and play this seed"; pages 2-30 = every WC flag by WC's own sections, dropdowns
as on the website (L/R to change page). A few seconds later the seed is live: New Game.
Saves remember their seed; loading one brings its seed back. Earlier seeds are listed and
can be switched to at the title screen; "Play without a seed" = the game's own data.

- Modes (`plugin/Shared/ModMode.cs`): Magicite loads every folder in its import directory
  (`silvris.magicite.cfg` "Import Directory"), so each mode has its own: BNW =
  `StreamingAssets/Magicite`, WC = `StreamingAssets/MagiciteWC`, vanilla =
  `StreamingAssets/MagiciteVanilla`. Switching rewrites that line (takes effect at the next
  start). The BNW plugin turns itself off unless `BraveNewWorld` is in the import directory
  (the formula probe still runs in any mode).
- Flags (`tools/wc_flags_export.py` -> `plugin/WcPlugin/wc_flags.json`): read from WC's own
  argparse (sections, types, ranges, choices, nargs, help), argparse's mutually exclusive
  groups as dropdown rows (WC's own metadata script drops them), labels from long option
  names (+ a few hand names). 253 flags, 29 sections, 28 dropdowns. Model: `WcFlags.cs`
  (no Unity): parse/serialize flag strings, steps, defaults; unknown tokens kept as typed.
  `plugin/Wc.Tests` (dotnet run) + `tools/wc_flags_check.py`: presets round-trip identically
  and every flag the screen can turn on is accepted by WC's parser (442 strings, 0 problems).
- Generation (`WcGenerator.cs` -> `tools/wc_seed.py`, background process, no window): WC
  (fresh Python, its own code) on the vanilla ROM, then our porter; the seed folder
  (`plugins/WorldsCollide/seeds/<date>-<seed>/`) holds FULL tables for every table the
  porter can write (`wc_live.MANAGED_TABLES`, 20) and the full system_en text, so applying a
  seed also undoes the previous one, plus the changed chest maps / AI scripts (`files/`),
  WC's log (`wc_log.txt`: flags, spoilers with -sl) and `wc_seed.json`. ~4 MB, ~4 s.
- Bundle (`tools/wc_bundle.py`, deploy.sh runs it): `generator/` = CPython 3.12 copied from
  this PC's install (26 MB; no download), WC 1.4.3, the porter, the PR data it reads (20 MB:
  master, message, monster_ai, battle_script, battleextradata, assetspath, every map's
  entity_default.json; traced with an audit hook), the ROM, BNW's font table
  (`data/vwf.tbl`; `bnw_text` also falls back to stored table counts without BNW's asm).
  `--check` makes a seed with the bundle alone. Same Windows Python runs under Proton.
- Live apply (`WcSeeds.cs`, `Shared/LiveData.cs`): rows via each master type's
  `CreateMaster(line)` into `MasterManager.GetList<T>()`, skipping rows already set to the
  same line (first seed 15,638 rows in 0.17 s; switching seeds ~1,600 rows in 0.03 s); text
  into MessageManager, with each literal `\n` turned into `Environment.NewLine` first, as the
  game's own `MessageManager.Parse` does (seen in its disassembly; before 2026-11-12 the live
  apply skipped it and a seed showed "\n" in menu texts such as MSG_SYSTEM_183). Files: Magicite only serves files that existed at startup, so the
  WC folder ships every file a seed can change (`wc_live.write_baseline`: 156 chest maps +
  the 384 `sc_ai_bnw_NNN` AI slots, 3.8 MB) and a seed overwrites contents; the previous
  seed's files go back to `baseline/files`. Cached assets for swapped files are dropped from
  `ResourceManager.completeAssetDic`. At startup the folder is synced to the active seed
  (deploy may have mirrored the baseline over it) and its rows/text applied once data loads.
- Starting gil/items/espers (2026-11-05): `wc_seed.py` reads them from the WC ROM's start
  routines (event code called from 0xC9A4F: 84 add GP, 80 / B0 n 80 B1 add items, 86 add
  esper), as PR content ids in `wc_seed.json` "start"; the plugin grants them once on a New
  Game (leaving the title without loading a save, then the first map: WcSeeds.GrantStart).
  Headless test: granted to a loaded save in memory, gil +5000 and the 10 items.
- Reward multipliers (`WcRewards.cs`): -xpm scales EXP in BattleResultProvider.Genelate (prefix:
  Genelate pays it, each sharer's AdditionalExp), -gpm the gil in BattleAddExpPlug.GetGil (postfix,
  after WcScaling's -xg one), from the active seed's flags. 2026-11-21: -gpm used to multiply
  Genelate's gilValue too, which is only the result screen's number: BattleController.SaveGil pays
  the wallet from its own GetGil call (tools/decomp/bnw_batchc; callers.py: GetGil's only callers are
  SaveGil and StartWinResult), so the screen showed x5 and the wallet got x1. Now both calls get the
  multiplied amount, once. In-game check: check=reward_wallet. -mpm (2026-11-21): its old hook
  (BattleAddExpPlug.GetAp) had no callers and is gone. The battle's magic points are
  MonsterParty.GetValue, put by StartWinResult in BattleSkillUpInformation.MagicPoint and read by
  Genelate twice: at its start for the result's GetMp (the screen's number, after the PR's Boost),
  which it adds to each sharer's MagicLearningValue (the morph gauge), and in each sharer's
  StatusUpProvider.Execution (interface call; decompiled 2026-11-21), which adds learn rate (Learning
  type 2's value2) x MagicPoint to each spell of the equipped esper (SkillLevel, to 100). WC
  (battle/multipliers.py): magic points x -mpm, at most 255; the morph gauge gets that / -mpm. So
  WcRewards sets MagicPoint to the morph's amount for Genelate's own read (Genelate prefix), to the
  multiplied amount while each Execution runs (prefix; the postfix puts it back), restores it after
  Genelate and writes the multiplied amount (after Boost) into the result's GetMp. -mpm 0: no magic
  points, the morph gauge as without the flag. In-game check: check=reward_mp (moogle cup has -mpm 5).
  -nxppd (2026-11-06): the total times the characters it is split between.
- -eu (`WcRecruits.cs`, 2026-11-21): the PR's lock, CharacterInfomationData.IsChangeEquipmentOnlyAccessory
  ("id == 14"), shares its 7-byte machine code (RVA 0x4421B0) with three lambdas
  "v == BattleFlagType.NoARBattle" (ArBattleTopController, both LibraryInfoControllers), so its old
  Harmony postfix also answered those. Every game caller reaches it through the class's vtable
  (CharacterInfomationProvider: jmp [rax+0x1F0]), so WC points that one entry at its own function
  (as BNW's MenuRules), reading -eu per call; the shared code stays the game's. The old
  CanOpenRestrictionMenuWindow / GetDisplayRestrictionCharaIdList hooks are gone: Equipment's
  restriction list is the guests 15-32, Umaro was never in it. In-game check: check=eu_equip.
- Steal flags (`WcSteal.cs`, WC data/steal.py): -sch Level + 90 - target Level vs
  random(0..99) (fails at <= 0, sure at 128+), rare 3/8; -sca always steals, rare 3/8 when
  both. Thief Glove doubling not yet.
- Enemy scaling (`WcScaling.cs`, WC battle/scaling*.py): once a battle's monsters are up,
  level = count x F (time: minutes / F) clamped to [3, -msl], + random(-1..2) per monster;
  HP/MP = (value / master level) x HP/MP scale level; EXP/gil the same in
  BattleAddExpPlug.GetExp/GetGil. Counts: party average / highest level, characters (main
  14 owned) + espers owned, play time; dragons/bosses defeated and WC checks aren't tracked
  (0) yet. Dragons and final battles skip scaling unless -sed/-sfb (by formation, or by
  their monsters: BattlePlugManager.MonsterParty can stay null). Headless battle: Leaf
  Bunny Lv 5 / 33 HP -> Lv 3 / 18 HP under Moogle Cup's -lsced/-hmce 2.
- Saves: postfix on `SaveSlotManager.Save(int, ...)` records slot -> seed
  (`seeds/state.json`); prefix on `GotoLoadSaveData(SaveSlotData)` re-applies that slot's
  seed before the load (works, headless test). Saves made in other modes drop the mapping.
- Title menu entry (`WcTitleMenu.cs`, decompiled `tools/decomp/title`): KeyInput
  TitleMenuCommandController.Initialize(contents) puts ids < 6 in the main menu (6-11 Extra,
  12-15 Options, rest Config); picking one calls TitleWindowController.SetCommand(id, ...),
  which ignores unknown ids. We add TitleCommandContentData(id -1) before Option, set its
  label after the menu is built (its Name isn't found by the menu's text lookup), and
  SetCommand(-1) opens the screen; the Confirm press that picked it is ignored by the screen.
  Headless test: entry present, label set, choosing it opens the screen.
  2026-11-05 fix (user: "overlapping ... or pushing the menu down"): the main menu is a
  VerticalLayoutGroup (spacing 12, centred) in a fixed 313-px box sized for the game's 5 rows
  of 53; a 6th made it 378 px, ~32 px past both edges. With ours present the gaps shrink to fit
  the same box (6 rows: spacing 0, 318 px). `-WcTest "menu=1"` runs only the menu checks and
  logs the layout ("[layout]" lines; the menu is switched on just for the layout pass).
- Screen (`WcScreen.cs`): IMGUI, but this build stripped GUILayout's fields and GUI.TextField
  / Toggle (GUI.Box/Label/Button, Event, GUIStyle colours/sizes, systemCopyBuffer survive), so
  rows, cursor and text entry are our own. Input through the game's `InputListener` (its key
  config), which is switched off for the game while the screen is open (prefix on
  GetKey/GetKeyDown/GetKeyUp/AnyKey*; the screen reads with a bypass); text typed through IMGUI
  key events (the game uses the new Input System, so no legacy Input). 2026-11-05 (user: not
  navigable with a controller on the Deck): pads reach the game through Input System actions
  (KeyConfig.SetGamePadKey / InputSystemManager), and opening the screen switched the whole
  EventSystem off; now only the title canvases' GraphicRaycasters are paused (no clicks through)
  and the screen also reads `UnityEngine.InputSystem.Gamepad.current` directly (D-pad/left
  stick, A south = confirm, B east = cancel, LB/RB pages). Look: the game's own font (from its
  UI Text), FF6-style windows (blue gradient, light rounded border, 9-sliced generated
  texture), drop-shadowed text. Not seen on a screen yet (headless can't draw).
  Page list (user: "how am i supposed to navigate the left bar on controller?"): the cursor can
  sit on the page list: B from the rows (or Left on a row without a value) goes there, Up/Down
  picks a page, A/Right goes into it, B there closes; L1/R1 still step pages. Headless flow
  test (WcScreen.NavTest): "B:list p0 Down:list p1 A:rows p1 RB:rows p2 B:list p2 B:closed".
  The direct pad read switches itself off once the game's own check reports a pad press (both
  seeing one press on different frames would count it twice).
- One gamepad (`PadFix.cs`, every mod mode, config [Input] SingleGamepad; user, 2026-11-05:
  double presses on the controller in the Pixel Remaster itself, on the Deck): the game reads
  pads through Input System actions bound to any gamepad, and under Proton one controller can be
  two devices (Steam Input's XInput pad + the raw HID one). Every input device is logged ("[pad]
  input devices"); with 2+ gamepads one is kept (XInput layout first) and the rest disabled.
  Headless has no devices. Deck log (2026-11-05): ONE gamepad ("Xbox Controller",
  XInputControllerWindows, iface XInput) + Keyboard + Mouse (RawInput): not two devices.
  The game's pad layer (decompiled `tools/decomp/inputsys`, InputSystemManager.Update): per
  action a state 0 idle -> 1 down (value > 0.5) -> 2 held -> 3 up -> 0, stepped once a frame;
  GetKeyDown = state 1 (buttons or axes); only a Switch Pro processor, Xbox pads use the action
  fallback. Settings: Input System ProcessEventsInDynamicUpdate, XInput polled at 60 Hz, target
  60 fps, no vsync. Next: `InputDiag.cs` ("[press] f<frame>" lines, config [Input] LogPresses,
  600 lines a session) logs per frame the raw pad changes, keyboard keys, the game's action
  states and every InputListener.GetKeyDown that answered true, to see which layer adds the
  second press. Outcome (user: "the double press is gone" with the build that turned the direct
  pad read off once the game's own check sees the pad): the doubles were ours. WcRunner.Update
  can run before the game's InputSystemManager.Update in a frame, so the direct read
  (wasPressedThisFrame) saw a press one frame and the game's state machine the next: two steps
  per press on the WC screen. Now also a per-key debounce (a second down within 3 frames is
  the same press), which covers the first press before the switch-off. The press log stays in,
  off by default (LogPresses = false, PC and Deck configs). Laid out in virtual
  1280x720, drawn at the screen's size (rects and font sizes scaled, not GUI.matrix: crisp
  text at 1080p/4K). Generate/switch seeds only on the title screen. Each WC page says
  whether the PR port carries it (`wc_flags_export.PORT_STATUS`: yes / partly "*" / no
  = dimmed, with a note in the help line): flags of "no" pages stay in the seed's flag
  string but change nothing in the PR yet.
- Tests: `tools/probe_headless.ps1 -WcTest "seed=a;preset=moogle cup;seed2=b;load=1"` (no
  window, muted; points Magicite at MagiciteWC for that run only and restores it): makes the
  seeds through the installed bundle, checks live rows (monster HP, item prices, character
  stats) and Magicite files against each seed, restores vanilla, checks the screen's logic
  (every page and flag row stepped/toggled: 185 rows, 925 actions), loads the latest save
  through the hook, deletes its seeds. Last run: 0 failures.
- Not verified: how the screen looks and feels (drawing needs a window; first look is the
  user's), the generator under Proton on the Deck, text in other game languages (seeds only
  carry English text).
- WC events, groundwork (2026-11-05): PR event scripts are per-map JSON (`map_*/.../sc_e_NNNN.json`,
  2017 scripts, 151k instructions) on the same mnemonic VM as the AI scripts (our
  `ai_compile.py` already emits it): 111 mnemonics, the story ones being `SetFlag` /
  `ResetFlag` / `Branch` on `ScenarioFlag1..N` (+ `MapLocalVariable`), `ChangePartySlot` /
  `OrganizePartySlot` / `BranchByCharacter` (party), `SysCall` with Japanese routine names
  (recruiting, vehicles...), `GetItem` / `RemoveItem` / `RemoveGil` / `TreasureBox`,
  `Encount` / `EncountBoss`, `ChangeMap` / `ChangeScript` / `SetEntities`, `Msg` keys
  (`E0309_00_383_a_01`). WC (`mods/worlds-collide/event/`, 62 modules) instead sets SNES
  event bits at the start (`event/start.py`: story scenarios finished, Shadow's dreams seen,
  continent floating...) and rewrites each check's SNES event code into a reward.
  Plan: (1) a SNES event bit -> PR ScenarioFlag map (match each SNES event's bit writes to
  the PR script of the same event, like idmap.py did for items); (2) per check, a PR script
  template that gives WC's reward (character / esper / item, from the seed's spoiler data,
  `-sl`) and sets the same flags; (3) those scripts written per seed as managed files
  (`wc_live.managed_files` grows by the scripts WC touches: Magicite serves them like the
  chest maps); (4) objectives and the Kefka's Tower unlock tracked by the plugin (flags +
  a menu page). Start-of-game state (party, gold, items, espers) can be set by the plugin
  at New Game before any of this. Checked 2026-11-05: the PR did NOT keep SNES event bit numbers as ScenarioFlag
  indexes (WC's 201 named bits hit used ScenarioFlag1 indexes 116 times, but shifted by
  1/3/7 they hit 116-119 times: chance); flags are spread over ScenarioFlag1 (0-368),
  ScenarioFlag2 (0-259), ScenarioFlag3 (0-79), ScenarioFlag4 (132-206), TreasureFlag1/2. The
  map needs event-by-event matching (WC's start bits first).
- WC events, first milestone done (2026-11-05): **WC's start**. New Game with a seed active
  skips the opening and starts on the Blackjack's deck (Map_20170, PR map 119) in the World of
  Balance with the airship parked outside Narshe (WoB tile 84,34: PR world tiles are the SNES
  grid, Narshe's entrance object sits at pixel 1344,544 = tile 84,33), the seed's starting
  party, and WC's gil (exactly the seed's: the PR's INIT_GIL 3000 is replaced), items and
  espers. Headless test (`-WcTest "seed=..;preset=moogle cup;newgame=1"`): party [10 13 1] =
  the seed's, gil 5000, Blackjack map 1 at 84,34, deck reached in ~4 s, 0 failures.
  How it works:
  * the event VM's `SysCall` looks names up in `External.SystemCallTable` and calls them
    (`External.Misc.SystemCall`, decompiled `tools/decomp/events`); a Harmony prefix
    (`WcEvents.cs`) takes names starting "WC:" so our scripts can call into the plugin for the
    per-seed part. `WC:start` (grants, sets MapLocalVariable 6 = 1 when a seed is active),
    `WC:party` (the seed's characters join through the game's own `メンバー加入：<name>`
    calls; status ids Terra 1 .. Umaro 14 = `Current.JoinCharacter`'s);
  * `tools/wc_events.py` writes the changed scripts (static, same for every seed) into the
    WorldsCollide Magicite folder with their asset keys (`wc_live.write_baseline`).
    `sc_e_0001` (the opening) jumps from its first instruction to an appended segment: the
    attract demo and seedless New Games go back to the vanilla code; otherwise Terra/Biggs/
    Wedge leave, `WC:party`, `SetVehicle [4, 1, 84, 34, 0, 0]` (Blackjack, WoB),
    `ChangeMap [119, 1, ..] sc_e_BJinboard_1` (the game's own boarding arrival). Appending
    and jumping keeps every vanilla jump index valid (`tools/pr_script.py`: load, dump with
    indices, append, save);
  * `tools/wc_run.py` runs WC's own `wc.main()` unchanged and records what its events chose
    (patched in through an import hook: WC claims ROM space while importing, so nothing may
    be imported before it). `wc_seed.py` stores the start party and every event's rewards in
    PR ids (`wc_seed.json` start.characters, checks: 57 events with gate character and
    rewards) for the plugin;
  * self-tests never save: the deck's arrival script autosaves, and the first New Game test
    (2026-11-05 12:53) overwrote the PC's autosave slot (21) with a test game before this guard
    existed (`WcSeeds.NoSaveInTest`).
  WC's start story flags (Locke/Terra/Sabin scenarios and the Vector dinner finished,
  Shadow's dreams seen, Banon met, Genji Glove given...): done since (`START_FLAGS` in
  tools/wc_events.py, PR flags found with `tools/pr_flags.py`, which catalogs all 668 PR flags;
  flags that would also start a story sequence, such as the "continent risen" ScenarioFlag2 28,
  are left out and their maps hooked instead). The 2026-11-21 audit of every start bit (144:
  110 handled, 24 not needed in the PR, 10 bits = 6 visible differences, fixed: the dated note at
  the end) closed it; a WC New Game is WC's start state, not the opening-of-the-game towns.
- WC events, second milestone (2026-11-05, all headless-tested, 0 failures):
  * **The event VM's jumps** (traced in game): Jump [T], Branch [.., .., T] and Call [T] go on
    at T + 1; every vanilla target is a labelled Nop that never runs itself. So a Jump put in
    place of a labelled Nop is skipped by code that branches there (the first wheel attempt
    ran the vanilla menu). `pr_script.hook(script, at, name, ops)` now diverts the
    instruction AFTER a label: it moves into the appended block (label "vanilla", then a jump
    back), and blocks use `S.label(x)` / "@x" targets. Also found: the opening's
    advertise-demo call sets map-local 7 to 1 on a New Game (0 in the title's demo).
  * **World switch** (WC event/airship.py): the Blackjack's wheel (sc_e_BJoutboard) offers
    "(Fly to the World of Ruin.)", the Falcon's (sc_e_FAoutboard) "(Fly to the World of
    Balance.)", in a WC game (ScenarioFlag4 0, set by WC's start). `WC:to_wor` / `WC:to_wob`
    put the other airship (transportation 5 / 4) at this one's position, map 2 / 1, released
    (`SetDataStorageFlag`: TreasureFlag4 136 / 135, which the wheels test as "placed before");
    then ChangeMap to that world with the game's own flying arrival (sc_e_FAoutboard_1 /
    sc_e_BJoutboard_1). ScenarioFlag2 97 ("after obtaining the Falcon") set in the WoR and
    cleared in the WoB, as WC does with IN_WOR / GOT_FALCON. Tests: worlds=1 (Blackjack wheel ->
    map 2, Falcon at 84,34) and worlds=2 (Falcon wheel -> map 1, Blackjack where the Falcon was).
    The wheel lines are new message keys (WC Magicite folder: message/.../story_mes_en.txt +
    story_cha_en.txt with an empty speaker, keys/wc_message.json; checked loaded in game).
  * **Checks**: `WC:reward <module> [n]` gives the seed's n-th reward for that WC event
    (character: the game's join call; esper: AddMagicStone; item: AddOwnedItem) and sets the
    text "WC_REWARD" to its "Obtained ..." line (names from content.csv / MessageManager,
    characters as (TINA)-style tags); each check's done flag is ScenarioFlag4 n
    (`wc_events.CHECK_FLAGS`, saved with the game). `WC:offer` / `WC:pay` put a seed's price in
    a line and take it (map-local 0 = paid, like the game's RemoveGil, whose argument indexes
    a price list we don't need).
  * **Tzen** (WC event/tzen.py, check flag 1): the esper seller is in WoB Tzen from the start
    (sc_map_20190; the PR shows him after ScenarioFlag1 203, a big story flag, so the map script
    branches on the WC game flag instead), sells the seed's reward for the seed's random price
    in each world (WC logs both: "(23,273 WOB, 45,335 WOR)", parsed by wc_seed.py), and buying
    in one world sells out the other (both vanilla bought flags, ScenarioFlag1 206 / ScenarioFlag2
    57). Test tzen=1: warp to Tzen, buy: offer text names the price, gil 28273 -> 5000, Phoenix
    magicite received, flags set; the second talk sells nothing.
  * Test tools (WcTest / WcEvents, test runs only): `GotoMap(map, point)` warps the way the
    ChangeMap instruction does (`EventProcedure.EventGotoMap` with a `LoadData`);
    `RunScript(name, answers...)` starts a script on the current map
    (`MainGame.eventProcedure.EventRunScript`; refused in flight and right after it: the
    airship lands/boards itself); Select windows answered from a queue, Msg windows logged and
    skipped; a trace of Jump/Call/Branch/SysCall/ChangeMap... with the program counter
    (hooking `MainCore.Execute` itself broke the VM: it returns a Nullable<int>).
- WC events, third milestone (2026-11-05):
  * **Character gates** (WC -cg, on in both presets): every join in a WC game sets
    ScenarioFlag4 100 + status id (a postfix on `Current.JoinCharacter`, which every join call
    goes through); `WC:gate <module>` sets ScenarioFlag4 131 to 1 when the check's gate character
    has joined or the seed has no -cg. Joins of our own (start party, character rewards) call
    `Current.JoinCharacter(id, -1, 1, true, false, false)` directly: the named calls (JoinGau...)
    look the character up first and throw for one that never joined.
  * **Ancient Castle** (check flag 2, gate Edgar): the stone queen (sc_e_0890) gives the seed's
    reward instead of turning Odin into Raiden. WC's start bit GOT_ODIN (no Odin statue) = the
    PR's ScenarioFlag2 172, tested only in the castle, now set by WC's start (`START_FLAGS`); it is
    also what makes the queen's event appear. Test: gate closed until Edgar joined, then Gau joined
    from the statue (the seed's reward), check flag set.
  * **Gau's father's house** (check flag 3, gate Shadow; Map_20090 = PR map 73): the NPC (the PR's
    Shadow) is there in a WC game until the check is done and the gate is met (the house's map
    script), talking (sc_e_0097) gives the seed's reward and he leaves (ScenarioFlag1 71, read only
    by this house). Test: gate closed / open, Relm joined.
  * **Kohlingen** (check flag 4, gate Setzer; Map_20131_1 = PR map 98): the NPC (the PR's Shadow,
    hired there for 3000 gil: so RemoveGil [203] = 3000) is in the WoB inn until the check is done
    and the gate is met; talking gives the seed's reward for free (WC), ScenarioFlag1 147 = hired.
    The PR has no WoR copy of this scene. Test: gate closed / open, the Ragnarok sword received.
  * **The freeze in Gau's father's house** was `PlaySE [id, 1]`: the 1 keeps the sound's handle
    in a script-local variable, and a script that declares none (that house's, Kohlingen's)
    makes the game throw inside PlaySE, which hangs the VM (no log; found by wrapping PlaySE in a
    hook, whose wrapper logged the exception instead). Vanilla uses [id, 1] only in scripts that
    declare one (1784 uses, 0 without). `pr_script.append` now gives every script it changes a
    local ("なし" = none, value 0) if it has none.
  * Learned on the way: the VM sometimes runs one instruction twice in a row (traced "ran 2x"); a
    reward that joined a character twice hung the game. Every `WC:` call now ignores an immediate
    repeat of the same script line, and joins skip characters already in the party. A script
    started from a test (`EventRunScript`) can't be started again in the same game session, even
    after a warp (the interpreter isn't busy and the text is there; not found why): each test runs
    a check's scene once and checks the closed gate through `WC:gate` itself. The autosave a test
    skips now tells its caller "done" (else the caller waits forever). Messages close themselves in
    tests; a test waits for the script's main core to Exit and polls for the check flag.
- WC events, fourth milestone (2026-11-05):
  * **The PR's merged towns**: the PR keeps one map for a town's WoB and WoR states (Narshe,
    Figaro... 40 maps) and switches them on ScenarioFlag2 41 ("after the world's collapse", set
    when the world collapses). The airships' world switch now sets it in the WoR and clears it in
    the WoB, with the Falcon flag: WC's IN_WOR.
  * **Tritoch** (check flag 5, no gate; the PR's Valigarmanda on Narshe's cliffs, map 20): the
    post-battle scene (sc_e_0780_1) gives the seed's reward instead of his magicite; the rest of the
    scene as vanilla (`pr_script.copy_ops` copies vanilla instructions into the block). The cliffs
    already show him in the WoR (vanilla: after the Falcon). Test (WoR flags set, warp, the
    post-battle scene without the battle): the Genji Glove.
  * **Zozo** (check flag 6, gate Terra; the top of the tower, map 395; the World of Balance only since 2026-12-27): only Ramuh is there in a WC
    game (WC removes esper-Terra and the extra magicite: the PR's Siren / Kirin / Cait Sith pickups,
    sc_e_0304-0306, are left out), his talk as vanilla, then the seed's reward instead of his
    magicite. WC's random clock puzzle isn't ported (the PR's clock answer and its NPC hints stay
    vanilla, so they agree). Test: Cyan joined.
  * The PR's 17 "Obtained ... magicite!" scenes, mapped to WC checks for the next ports: Fenrir =
    Mobliz WoR (map 212), Lakshmi = Owzer's Mansion (446), Midgardsormr = Umaro's cave (496),
    Alexander = Doma WoR (304), Ifrit/Shiva = Magitek Factory (398), Golem/Zona Seeker = Jidoor's
    auction (111), Crusader = Kefka's Tower (551, the dragons), Bahamut = Doom Gaze.
  * Next: the **Track menu** in the field menu: `Last.UI.CommandMenuController.Initalize(List<
    CommandMenuContentData>)` builds the main menu's entries (MenuCommandId: Item ... Save) and its
    confirm handler (`<UpdateController>b__12_0`) raises OnKeyAction(id); an entry with an unused
    id caught there can open a WC screen (Checks by gate character greyed when done, from the
    ScenarioFlag4 check flags; Progress counts; the seed's flags; objectives later).
- Test runs this round (all 0 failures): newgame+worlds=1, tzen=1, check=ancient_castle (also
  with Relm forced as the reward: `reward=character 9`), check=gau_father_house (Relm),
  check=kohlingen (an item), check=tritoch, check=zozo. `tools/wc_test_reset.py` puts the install back (no seed active,
  test seeds removed) when a test is killed before its own cleanup.
- Next for WC, in order (2026-11-05; (1) done since, see above): (1) the start's story flags; (2) each check's event:
  replace the vanilla reward with `SysCall WC:reward <check>` (the plugin gives the seed's
  character/esper/item and sets that check's done flag), strip the cutscenes WC strips, gate
  by character like WC; done flags in a ScenarioFlag range the PR never uses (ScenarioFlag4
  0-131 has no use in vanilla scripts), so they live in the save; (3) objectives (WC's 25
  condition types, results such as the Kefka's Tower unlock) tracked by the plugin from those
  flags; (4) the **Track menu** the user asked for (WC adds "Track" to the main menu:
  Objectives with progress, Checks grouped by gating character and greyed once done,
  Progress counts (checks, characters, espers, dragons, bosses), the seed's Flags): a
  field-menu entry like the title-menu one, opening a plugin screen in the WC screen's style,
  controller-navigable; (5) WC's **hints**: the Track menu's check lists, objective texts,
  and the event hints flags turn on (e.g. `-adeh`, the auction house door NPC naming the
  esper on sale); (6) cross-machine saves: Steam Cloud carries saves between PC and Deck but
  not the seed folders or the slot records, so a save made on one machine finds no seed on
  the other; a fix is to keep the seed text + flags with the slot and regenerate the seed
  when it's missing (generation is deterministic).
- Not ported yet (the bulk of WC): its rewritten events (open world, character gating,
  recruitment, 68 reward checks, 25 objectives, Kefka's Tower unlock), and the flags that are
  assembly patches rather than data (bug fixes, challenges, -move, -warp, -scan, -npctips...).
  A seed today = WC's randomized data and AI on the vanilla story.
- Airship (2026-11-21, WC event/airship.py): the Falcon's wheel offers **(Search the skies.)**
  (key WC_HELM_SKIES; WC's order Lift-off / World of Balance / Search The Skies / Not just yet)
  while Doom Gaze's gate is met (WC: Setzer recruited, with -cg; not "in the party") and his check
  flag (ScenarioFlag4 19) isn't set. Picked: ScenarioFlag4 128 (pending) + the wheel's own take-off;
  the arrival in the sky (sc_e_FAoutboard_1) clears it and runs sc_e_0964's EncountBoss 464 (the
  seed's boss swapped in by WcBattles), so what follows is the sky fight's own: sc_e_0964_1 (he
  flies off with his HP kept: the choice stays) or the reward scene sc_e_0964_2 (the seed's
  reward, the check flag: the choice is gone). WC fights him from the deck; the PR's fight and
  its after-battle scripts belong to the sky, hence the take-off first. -eu: the unequip NPC's
  two services (all three copies) run `WC:eu_unequip reserve|all` after the PR's own call, which
  skips only Umaro (tools/decomp/unequip); WcRecruits.EuUnequip takes his equipment (recruited;
  "those not in the party": out of it); Gogo is the PR call's already. Headless: check=search_skies,
  check=airship_crew, check=eu_unequip; newgame=1 now counts the start items and espers.
- Start state (2026-11-21, the start-bits audit: every `init_event_bits` WC's start runs, 144 bits,
  compared with the port; the 6 visible differences fixed, WC games only, tools/wc_events.py):
  (1) WoB Thamasa (`thamasa_burning_map`): Leo's grave, his sword and the three townsfolk
  (ev_e_0552_2 + reo_sword, SNES map 340's THAMASA_CITIZENS), no path blocker (ev_e_0552_1), no
  post-Zozo townsfolk (ev_e_0413); ScenarioFlag1 203 / ScenarioFlag2 26 not set (they arm other
  scenes); while the burning house is open its crowd (ev_e_0523) stands in town and the grave
  layer's man and boy (174, 175) are hidden. (2) Thamasa's inn (`thamasa_inn`): the after-fire
  innkeeper (ev_e_0540, product group 115 = 1 gil, as SNES WC with MET_STRAGO_RELM; vanilla's
  stranger is group 114 = 1500); with -cg until Strago is recruited both inns (WoB, WoR) give WC's
  stranger price (WC_THAMASA_INN, 100,000,000 gil: not enough money). (3) Mt. Zozo
  (`mt_zozo`, redone 2026-12-17): SNES WC has no chest or key; the PR draws Cyan's chest in the
  room's tiles, so it stayed "It's locked." for good. Now the door out to the cliff plays the
  cliff scene without Cyan (the bird flies off, as WC's esper/item version), the bird leaves the
  sparkle (vanilla's key spot), and the sparkle gives the reward and the key: the chest opens as
  vanilla. (4) Doma (`story_scenes`): Cyan's wife and son not
  lying in their room (sc_map_20101_6). (5) Phantom Forest (`phantom_forest_map`,
  `ghost_shop_files`): after the Phantom Train check a ghost (the train shopkeeper's entity,
  wandering a MoveArea) runs a copy of the train's shop (sc_e_1112, listed in map_30421's
  package.json); it's in the room's entity_default, hidden on arrival until then (vanilla's
  Kohlingen hides its old women the same way; a layer of our own can't be made by a player's
  setup: tools/wc_gamedata.py's recipe has no source for it), at one of WC's nine spots, map 0x85
  (13, 10) = Map_30421_2 (14, 10); WC picks the spot per seed and the seed folder doesn't record
  it (wc_run.py's `added` NPCs have no x/y), so it's always that one. (6) -cg: Siegfried
  (ev_e_0666) blocks the WoR Figaro cave's one-tile passage while the figaro_castle_wor gate is
  closed and only says WC's "Pretty dangerous from here on. Wait here." (`figaro_cave_siegfried`).
  Two unverified ones: (7) Morph: WC's start enables it, the port deals SNES Morph as the PR's
  command 9 (Revert, listed only in Trance) and only Zozo's Maduin scene adds Trance (8)
  (Current.AddComamndTrance = OwnedCharacterClient.AddCommand(Terra, 8), decompiled): no one could
  Morph in a WC game. WcEvents.GiveMorph (WcObjectives.Poll) gives 8 to every owned holder of 9,
  usable at morph points > 7 as in vanilla. A non-Terra holder (-com deals Morph to any character)
  Morphing in battle threw in the game's InstantiateManager.ChangePlayerMotions: the Trance motions are
  Terra's alone and it takes their first sprite unchecked (decompiled tools/decomp/trance_any), so
  TranceConditionFunction.Start stopped (no Trance, no gauge). WcEvents.Motions_Prefix gives a character
  with no Trance motions Terra's (character 1, job 1): whoever Morphs turns into Esper Terra, as on the
  SNES, and back when Trance ends. The PC test 2026-12-17 (harness `wcmorph party 15`, then
  `act pN 8 0 pN`): Sabin and Relm in Trance as Esper Terra, gauges shown, Trance ended on time and
  both back in their own sprites, Locke's menu listing Trance; no exceptions. (8) The forest's walk to the healing spring (ev_e_0158) is cut,
  as WC deletes it (the spring itself stays). Not matched: SNES WC starts the burning house by
  sleeping at Thamasa's inn (in either world); here it stays the house's door. Offline:
  tests/test_wc.py (8 new tests). In-game check requests (`seed=kittest3;preset=moogle cup;
  newgame=1;check=<name>`): thamasa_town, thamasa_inn, mt_zozo_bird, doma_family, ghost_shop,
  siegfried_gate, morph_start, forest_spring (not yet run).
