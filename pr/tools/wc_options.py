"""The seed's say over how a run may be played: Extra Options' gameplay settings and the Pixel Remaster's Quick Save and boosters.

Two people racing one seed used to be able to play it with different Extra Options settings (issue 133). A seed made since
then decides them: a setting with a flag here is off (or at 100%, 1x: the game's own) unless the flag is on. The flags are
the port's own, like -bnw and -prc: WC never sees them, but they are part of what WC seeds its dice with and of the hash,
so two seeds with different ones are different games. With none of them on a seed is the website's.

Two kinds:
  allow   the player may use the setting, or leave it off (it helps, or shows what the game doesn't)
  set     everybody plays with this value (it changes the numbers)

wc_seed.py writes what they come to into wc_seed.json ("options"); WcOptions.cs hands it to Extra Options through the
kit's OptionRules.cs, which says what a rule means. A gameplay setting that isn't named there is off, so the ones WC has flags of its own for (EXP,
Magic AP and Gil Gain: -xpm -mpm -gpm; Split EXP: -nxppd) and any that Extra Options gets later need nothing here.

The Pixel Remaster's own boosters (EXP, Magic AP and gil multipliers, random battles off) are locked in every seed made since
that was decided ("boosters": false), and no flag allows them. So is Brave New World's XP Gain row ("xp_gain_off": false), which
only a -bnw seed has: off, it gives no EXP and twice the gil.
"""
import shlex

QUICK_SAVE = "-eoqs"
RETRY = "-eorb"
HELP_LINE = "Set by this seed's flags."

# flag, Extra Options' setting ("" for one of ours), label, help
ALLOW = [
    (QUICK_SAVE, "", "Allow Quick Save",
     "Keep the Pixel Remaster's Quick Save, which saves anywhere. Off: it's taken out of the main menu, so a run is saved at "
     "save points and on the world map, as on the SNES. The autosave stays either way. With No Saves on there is none."),
    (RETRY, "RetryBattle", "Allow Retry Battle",
     "Allow starting a battle again from its pause menu or after losing it. No effect with No Saves on."),
    ("-eoto", "TurnOrder", "Allow Turn Order", "Allow the column that shows who is expected to act next, enemies included."),
    ("-eoti", "TagIn", "Allow Tag In", "Allow the battle command that swaps the acting character for one outside the party."),
    ("-eosa", "SmartAutoBattle", "Allow Smart Auto-Battle",
     "Allow rules for what each character does in auto-battle, such as healing, or casting what an enemy is weak to."),
    ("-eogd", "Missables", "Allow Guide", "Allow the Guide on the main menu, which points to checks that are open now."),
    ("-eohp", "EnemyHp", "Allow Enemy HP", "Allow showing each enemy's HP."),
    ("-eomp", "EnemyMp", "Allow Enemy MP", "Allow showing each enemy's MP."),
    ("-eoag", "EnemyAtb", "Allow Enemy ATB", "Allow showing each enemy's ATB gauge."),
    ("-eowk", "EnemyWeaknesses", "Allow Enemy Weaknesses",
     "Allow showing what an enemy is weak to, resists, absorbs and is immune to."),
    ("-eosd", "EnemyStealDrop", "Allow Enemy Steal/Drop", "Allow showing what an enemy can be robbed of and what it drops."),
]

PERCENT = ["25", "50", "75", "90", "100", "110", "125", "150", "175", "200", "250", "300", "400", "500", "1000"]

# flag, setting, label, help, {choice on the screen: Extra Options' value} (None: a switch, on is the value in "on")
SET = [
    ("-eoph", "PartyMaxHP", "Party Max HP", "Everyone in the party has this much of their normal maximum HP.", PERCENT, "100"),
    ("-eopm", "PartyMaxMP", "Party Max MP", "Everyone in the party has this much of their normal maximum MP. Spell costs stay the same.", PERCENT, "100"),
    ("-eopd", "PartyDamage", "Party Damage", "The party does this much of its normal damage. Healing stays the same.", PERCENT, "100"),
    ("-eops", "PartyATBSpeed", "Party ATB Speed", "The party's ATB gauges fill at this much of their normal speed.", PERCENT, "100"),
    ("-eoeh", "EnemyMaxHP", "Enemy Max HP", "Every enemy has this much of its normal HP, after the seed's scaling.", PERCENT, "100"),
    ("-eoem", "EnemyMaxMP", "Enemy Max MP", "Every enemy has this much of its normal MP, after the seed's scaling.", PERCENT, "100"),
    ("-eoed", "EnemyDamage", "Enemy Damage", "Enemies do this much of their normal damage. Healing stays the same.", PERCENT, "100"),
    ("-eoes", "EnemyATBSpeed", "Enemy ATB Speed", "The enemies' ATB gauges fill at this much of their normal speed.", PERCENT, "100"),
    ("-eobs", "ExtraBattleSpeed", "Extra Battle Speed", "Every battle runs this many times as fast.", ["1", "1.5", "2", "4"], "1.5"),
    ("-eoas", "AutoBattleSpeed", "Auto-Battle Speed", "Battles run this many times as fast in auto-battle. Off: 1.5, the game's own.",
     ["1", "1.5", "2", "4"], "2"),
    ("-eoef", "EncounterFrequency", "Encounter Frequency", "How often random battles come. 0: never. every: on every step that can have one.",
     {"0": "0", "0.25": "0.25", "0.5": "0.5", "1": "1", "2": "2", "4": "4", "10": "10", "every": "-1"}, "0.5"),
    ("-eodc", "DamageCap", "No Damage Cap", "One hit can do up to 999,999, for the party and the enemies.", None, "false"),
    ("-eohc", "HealingCap", "No Healing Cap", "One heal can restore up to 999,999.", None, "false"),
    ("-eoch", "MaxHpCap", "No Max HP Cap", "Maximum HP can go past 9,999, up to 99,999.", None, "false"),
    ("-eocm", "MaxMpCap", "No Max MP Cap", "Maximum MP can go past 999, up to 9,999.", None, "false"),
    ("-eolr", "LevelUpRecovery", "Level-Up Recovery",
     "What a level gained in battle does to current HP and MP. full: refills them. percentage: they stay as full as they were.",
     {"full": "1", "percentage": "2"}, "full"),
    ("-eosm", "SplitAbilityPoints", "Split Magic AP", "A battle's Magic AP is divided among those who earn it.", None, "true"),
    ("-eofe", "FallenEarn", "KO'd Allies Earn", "Characters who end a battle KO'd or petrified earn EXP and Magic AP too.", None, "true"),
    ("-eobe", "BenchEarns", "Benched Allies Earn", "Recruited characters outside the party earn EXP and Magic AP from every battle too.", None, "true"),
]

ON_OFF = {row[0] for row in ALLOW} | {row[0] for row in SET if row[4] is None}
VALUED = {row[0]: row[4] for row in SET if row[4] is not None}
FLAGS = ON_OFF | set(VALUED)
SETTINGS = [row[1] for row in ALLOW + SET if row[1]]     # by the options mod's own names


def flag_sections(name):
    """The two pages of the flag screen, the first under the options mod's name, as wc_flags_export.PORT_SECTIONS has them."""
    def one(flag, label, text, choices, default):
        d = {"flag": flag, "label": label, "help": text, "type": "bool"}
        if choices is not None:
            d.update(type="str", choices=list(choices), default=default)
            if choices is PERCENT:
                d["metavar"] = ["PERCENT"]
        return d
    numbers = [r for r in SET if r[4] is PERCENT or r[1] in ("ExtraBattleSpeed", "AutoBattleSpeed", "EncounterFrequency")]
    return [
        {"title": name, "port": "yes",
         "flags": [one(f, name, text, None, None) for f, _, name, text in ALLOW]
         + [one(f, name, text, c, d) for f, _, name, text, c, d in SET if (f, _, name, text, c, d) not in numbers]},
        {"title": "Multipliers", "port": "yes", "flags": [one(f, name, text, c, d) for f, _, name, text, c, d in numbers]},
    ]


def split(flags):
    """These flags without ours, and ours: {flag: its value, "" for a switch}. ValueError for a value a flag can't have."""
    rest, ours = [], {}
    tokens = shlex.split(flags)
    i = 0
    while i < len(tokens):
        t = tokens[i]
        i += 1
        if t in ON_OFF:
            ours[t] = ""
        elif t in VALUED:
            value = tokens[i] if i < len(tokens) else ""
            if value not in VALUED[t]:
                raise ValueError(f"{t} takes one of {', '.join(VALUED[t])}, not '{value}'")
            ours[t] = value
            i += 1
        else:
            rest.append(t)
    return rest, ours


def seed_options(flags):
    """What wc_seed.json holds for these flags: {"quick_save": allowed, "boosters": False, "xp_gain_off": False,
    "settings": {setting: "player" or its value}, "help": ...}."""
    rest, ours = split(flags)
    no_saves = "-nosaves" in rest or "--no-saves" in rest
    rules = {setting: "true" if flag == RETRY else "player" for flag, setting, _, _ in ALLOW
             if setting and flag in ours and not (flag == RETRY and no_saves)}
    for flag, setting, _, _, choices, default in SET:
        if flag in ours:
            value = default if choices is None else choices[ours[flag]] if isinstance(choices, dict) else ours[flag]
            rules[setting] = value
    return {"quick_save": QUICK_SAVE in ours and not no_saves, "boosters": False, "xp_gain_off": False,
            "settings": rules, "help": HELP_LINE}
