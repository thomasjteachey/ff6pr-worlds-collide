"""-bnw as a Brave New World randomizer: WC's flags applied to BNW's data (the user, 2026-12-10).

"with the bnw flag, you still need to randomize esper shit. i'm trying to DESIGN a BNW randomizer based on WC
basically." With -bnw, BNW is the base game: tools/wc_bnw_overlay.py lays BNW's tables over the seed, then this
re-applies every WC flag whose target BNW replaced, to BNW's version of that thing. A flag that's off leaves BNW's
value. WC's flags are read as WC's own argparse read them (wc_run.py dumps them: <dump>_args.json), and each
randomizer follows WC's own code (named per function), drawing from this seed's own random stream (WC's seed and
the flags), so a seed and its flags always give the same BNW game.

  espers   -ess / -essrr / -esr / -esrt: the spells each esper teaches (a spell keeps its BNW SP cost; -essrr: random
           SP); -elr / -elrt: SP costs (WC's learn rates on BNW's SP scale, SP_FOR_RATE); -ebs / -ebr: the EL bonus
           (BNW's 16 kinds) and, with the same flag, the while-equipped bonus (BNW's 26); -eer / -eebr: who may equip
           each esper (Gogo and Umaro never, as in WC and BNW); -emps / -emprv / -emprp: summon MP. WC's removed
           learnable spells (-nu, -nfps, -rls...) are taken out or replaced as WC does.
  magic    -nm1 / -nm2 move BNW's Terra / Celes natural magic to WC's learner; -rnl1/2 random levels; -rns1/2 random
           spells. -mmps / -mmprv / -mmprp: spell MP; -lmps / -lmprv / -lmprp: Lore MP.
  skills   Bushido and Blitz at BNW's levels, learned by the seed's command holders (or everyone: -sel / -bel).
  stats    -csrp: each stat of BNW's characters x a random percent.
  dances   -das: BNW's 32 dance steps shuffled among the 8 dances (BNW's step odds kept).
  gear     -ier / -iebr / -ietr / -ieor / -iesr and the relic -ier* flags: who may equip what, from BNW's lists, with
           BNW's locks kept (LOCKS); -mca: BNW's no-encounter relic for everyone. Every item's equip group is found
           again by its character set, so no item points at a job_group row the overlay replaced.
  prices   -npi (a price for BNW's priceless items), -sebr / -sesb, -sprv / -sprp on BNW's prices.
  monsters -ss / -sd / -ssd: BNW's steals / drops shuffled among BNW's named monsters, that percent of them random
           items (WC's pool, its challenge flags' exclusions by the item's role in BNW); -escr: each monster but the
           bosses can't run at WC's odds, else BNW's own "can't run" (bnw/monsters.json), on WC's battle parties;
           -bnu: BNW's bosses not undead; -rnc: Nightshade's Rage uses its BNW special in place of Charm.
           -scan (every monster scannable) and -saw (the Atma Weapon's x2) are the plugin's, on BNW's rules too.
  weapons  the Runic / Bushido weapons are BNW's (bnw_data.json command_weapons); -stra: every weapon.

The espers go to the plugin as the seed's own esper section (wc_seed.json "bnw_espers", BnwData's espers schema),
which BNW's rules load while the seed is active; their spell lists also go to learning type 2 (the PR's esper menu).
apply() returns that section, a summary line and the spoiler text (with -sl, added to the seed's WC log).
"""
import copy
import json
import os
import random
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import kitpath  # noqa: E402,F401  (the modding kit's tools, when it's this repository's kit/ submodule)

CHARACTERS = ["Terra", "Locke", "Cyan", "Shadow", "Edgar", "Sabin", "Celes", "Strago", "Relm", "Setzer", "Mog", "Gau",
              "Gogo", "Umaro"]
ESPER_USERS = range(12)              # WC's espers.py: CHARACTER_COUNT - 2 (no Gogo, Umaro); BNW: the same
ITEM_USERS = range(14)               # WC's items.py: characters.playable (all 14)
CYAN, SABIN = 2, 5

# WC's learn rates (data/esper.py LEARN_RATES, x1 slowest .. x20 fastest) on BNW's SP scale (1 cheapest .. 30)
LEARN_RATES = [1, 2, 3, 4, 5, 6, 7, 8, 10, 15, 16, 20]
SP_FOR_RATE = {1: 30, 2: 25, 3: 20, 4: 20, 5: 15, 6: 15, 7: 10, 8: 10, 10: 5, 15: 5, 16: 1, 20: 1}
# data/esper.py randomize_rates_tiered: learn rates by esper_spell_tiers tier
TIER_RATES = [[10, 15, 16, 20], [5, 6, 7, 8], [1, 2, 3, 4], [10, 15, 16, 20], [6, 7, 8, 10, 15], [4, 5, 6, 7, 8],
              [2, 3, 4], [1]]

# BNW's dance tables (ability_random_group): on the dance's own background its steps in the order Repeat, Uncommon,
# Rare, Shift; elsewhere Stumble, Shift, Uncommon, Rare, Repeat (port_dances.py, BNW's 3.0 choreography)
DANCE_NATIVE, DANCE_ELSEWHERE, STUMBLE = 1, 37, 262

# function_group function 61: a relic that changes command value1 into value2; 62: one that grants ability value1
COMMAND_CHANGE, GRANT_ABILITY = 61, 62
# Commands every character has (Fight, Magic): a relic that changes one of these is BNW's choice of characters
# (Dragoon Seal, Sage Stone); one that changes a dealt command follows the seed's holders (Thief Glove, Heiji's Coin)
UNIVERSAL_COMMANDS = {1, 7}
# abilities a relic grants that BNW keeps to its own characters: 253 Offering (Daryl's Soul), 291 (Soul Box, Gem Box)
LOCKED_GRANTS = {253, 291}
SKILL_COMMANDS = {"-sel": (12, 3, range(124, 132)), "-bel": (15, 6, range(132, 140))}   # flag: PR command, job, abilities

# monsters (SNES ids; PR monster = SNES + 1). data/enemies.py: -escr skips the bosses, SrBehemoth's second form and
# the Invincible Guardian; -bnu takes undead off the bosses and SrBehemoth's second form
SRBEHEMOTH2, INVINCIBLE_GUARDIAN = 127, 273
NIGHTSHADE = 51                     # data/rages.py NIGHTSHADE_RAGE_ID
UNDEAD_SPECIES = 1                  # monster species bit 0 (killer weapons); the battle reads monster flag 2
PARTIES = 576                       # the PR's battle parties from the SNES formations (later ones are its own)
# data/items.py get_excluded: the items a challenge flag keeps out of random loot, by their role (BNW moved some:
# its no-encounter relic is Dirty Undies, it has no dash item); SNES item ids
ILLUMINA, CURSED_SHLD, PALADIN_SHLD, FENIX_DOWN = 26, 102, 103, 240
EMPTY = 255
# -npi: WC's own prices (data/item_custom_values.py) are for vanilla's priceless items. These are the ones BNW has no
# price for in slots vanilla sells, which stayed at 0 GP in the shops (the user's Deck, 2026-12-27: Magic Cube, Leo's
# Crest and Gum Pod for nothing). SNES item id: GP, set beside BNW's own prices for gear as strong and WC's for relics
# that do the same.
PRICELESS = {
    7: 250,       # Kunai (its other Kunai's price)
    29: 1000,     # Mythril Pike
    37: 500,      # Tanto
    43: 1000,     # Hanzo
    47: 12000,    # Murasame (may counterattack)
    52: 1500,     # Magus Rod
    56: 20000,    # Windbreaker
    61: 4000,     # Light Brush
    75: 7000,     # Magic Bone
    77: 1000,     # Hell Claw (the one with no power)
    80: 15000,    # Viper Darts
    83: 500,      # Mythril Claw
    108: 10000,   # Ninja Mask (may counterattack)
    166: 30000,   # Chainsaw
    176: 500,     # Leo's Crest
    187: 6000,    # Reflect Ring
    189: 500,     # Gum Pod
    192: 7000,    # Zephyr Cape
    195: 10000,   # Magic Cube (MP+50%)
    196: 5000,    # Power Glove (physical +25%)
    199: 10000,   # Rogue Cloak (always hits, magical +25%)
    230: 10000,   # Dirty Undies (no encounters)
}
# the slots BNW left empty: no name, no stats, no price (vanilla's Epee, Break Blade, Ninja Star, Head Band, Silk Robe,
# Tao Robe, Cherub Down, Beads, Black Belt). Nothing in a seed gives them (_loot_pool; tools/wc_absent_items.py)
ABSENT = (16, 17, 66, 115, 136, 151, 188, 212, 213)
# the PR's drop odds (monster drop_rate) for the SNES's two drop slots: both 100, the common alone 87 (7 in 8), the
# rare alone 12 (1 in 8); drop_content_id1 the common, 2 the rare (one item: both)
DROP_BOTH, DROP_COMMON, DROP_RARE = 100, 87, 12


def _load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


class Tables:
    """The seed's port tables (partial CSVs over the game's) and BNW's own (the game's with the overlay's rows)."""

    def __init__(self, port_dir, overlay):
        import seed_live
        self.L = seed_live
        self.master = os.path.join(port_dir, *seed_live.MASTER_PATH.split("/"))
        self.port_dir = port_dir
        self.overlay = overlay
        self.t, self.base_t = {}, {}

    def port(self, name):
        if name not in self.t:
            self.t[name] = self.L.full_table(name, os.path.join(self.master, name + ".csv"))
        return self.t[name][0]

    def base(self, name):
        """BNW's table: the game's, each overlay row over it (a row BNW added comes whole)."""
        if name not in self.base_t:
            import prdata as P
            t = P.Table(name)
            for sid, d in self.overlay["tables"].get(name, {}).items():
                rid = int(sid)
                row = dict(t.rows.get(rid) or {c: "" for c in t.columns})
                row.update({c: v for c, v in d.items() if c in t.columns})
                row["id"] = str(rid)
                t.rows[rid] = row
            self.base_t[name] = t
        return self.base_t[name]

    def set(self, name, rid, **cols):
        t = self.port(name)
        row = dict(t.rows[rid])
        new = dict(row, **{k: str(v) for k, v in cols.items()})
        if new != row:
            t.rows[rid] = new
            self.t[name][1].add(rid)
            return True
        return False

    def new_row(self, name, template):
        t = self.port(name)
        rid = max(t.rows) + 1
        t.rows[rid] = dict(t.rows[template], id=str(rid))
        self.t[name][1].add(rid)
        return rid

    def save(self):
        os.makedirs(self.master, exist_ok=True)
        for name, (t, changed) in self.t.items():
            with open(os.path.join(self.master, name + ".csv"), "w", encoding="utf-8", newline="") as f:
                f.write(t.to_csv(sorted(changed)))


def _percent(rng, value, lo, hi, cap, floor=0):
    """WC's random_mp_percent / stats_random_percent: int(value * randint(lo, hi) / 100), clamped."""
    return max(min(int(value * rng.randint(lo, hi) / 100.0), cap), floor)


def _equip_text(e):
    t = " ".join((e.get("equip_bonus_text") or "").split())
    return (t[len("Equip"):].strip() if t.startswith("Equip") else t) or "none"


def _flag(a, name):
    v = a.get(name)
    return v not in (None, False, "", [], 0)


class BnwRandomizer:
    def __init__(self, port_dir, bnw_dir, rom_data, wcdata, flags, log=lambda m: None):
        import idmap as M
        self.M = M
        self.log = log
        self.flags = flags.split()
        self.wc = wcdata
        self.a = wcdata["args"]
        self.overlay = _load(os.path.join(bnw_dir, "overlay.json"))
        self.data = _load(os.path.join(bnw_dir, "bnw_data.json"))
        mpath = os.path.join(bnw_dir, "monsters.json")
        self.monster_facts = _load(mpath) if os.path.exists(mpath) else None
        self.T = Tables(port_dir, self.overlay)
        self.rom_data = rom_data
        self.rng = random.Random(f"{self.a.get('seed', '')}|{' '.join(sorted(self.flags))}|bnw")
        self.spoiler, self.summary = [], []
        self.removed = {M.spell(s) for s in self.a.get("remove_learnable_spell_ids") or [] if M.spell(s)}
        self.spells = [M.spell(i) for i in range(54)]
        self._names = None
        content = self.T.base("content")
        self.ability_content = {int(r["type_value"]): int(r["id"]) for r in content if r["type_id"] == "4"}
        self.content_ability = {v: k for k, v in self.ability_content.items()}

    # --- names (BNW's, for the spoiler and the plugin's esper section) --------------------------------------
    def name(self, ability):
        if self._names is None:
            import prdata as P
            text = dict(P.messages("system", "en"))
            text.update(self.overlay.get("messages", {}))
            content = self.T.base("content")
            self._names = {}
            for r in content:
                if r["type_id"] == "4":
                    n = text.get(r["mes_id_name"], "") or ""
                    while n.startswith("<") and ">" in n:
                        n = n[n.index(">") + 1:]
                    self._names[int(r["type_value"])] = n.strip()
        return self._names.get(ability, str(ability))

    # --- character stats (-csrp) ---------------------------------------------------------------------------
    STAT_COLS = (("hp", 9999), ("mp", 999), ("strength", 255), ("vitality", 255), ("agility", 255), ("magic", 255),
                 ("attack", 255), ("defense", 255), ("ability_defense", 255), ("evasion_rate", 255),
                 ("magic_evasion_rate", 255))

    def stats(self):
        lo, hi = self.a.get("character_stat_random_percent_min"), self.a.get("character_stat_random_percent_max")
        if not _flag(self.a, "character_stat_random_percent") or lo is None or (lo, hi) == (100, 100):
            return
        base = self.T.base("character_status")
        n = 0
        for sid in sorted(self.overlay["tables"].get("character_status", {}), key=int):
            rid = int(sid)
            row = base.rows[rid]
            cols = {}
            for col, cap in self.STAT_COLS:
                v = int(row.get(col) or 0)
                if v:
                    cols[col] = _percent(self.rng, v, lo, hi, cap)
            n += self.T.set("character_status", rid, **cols)
        self.summary.append(f"stats {lo}-{hi}% of BNW's ({n} characters)")

    # --- MP: spells, Lores, summons ------------------------------------------------------------------------
    def _mp(self, what, abilities, prefix, floor=0):
        a = self.a
        base = self.T.base("ability")
        abilities = [x for x in abilities if x in base.rows]
        mp = {x: int(base.rows[x]["use_value"] or 0) for x in abilities}
        if a.get(prefix + "_shuffle"):
            vals = [mp[x] for x in abilities]
            self.rng.shuffle(vals)
            new, how = dict(zip(abilities, vals)), "shuffled"
        elif _flag(a, prefix + "_random_value"):
            lo, hi = a[prefix + "_random_value_min"], a[prefix + "_random_value_max"]
            new, how = {x: self.rng.randint(lo, hi) for x in abilities}, f"random {lo}-{hi}"
        elif _flag(a, prefix + "_random_percent"):
            lo, hi = a[prefix + "_random_percent_min"], a[prefix + "_random_percent_max"]
            new, how = {x: _percent(self.rng, mp[x], lo, hi, 254, floor) for x in abilities}, f"{lo}-{hi}% of BNW's"
        else:
            return None
        n = sum(self.T.set("ability", x, use_value=v) for x, v in new.items())
        self.summary.append(f"{what} MP {how} ({n} changed)")
        return new

    def mp(self):
        self._mp("spell", self.spells, "magic_mp")
        # data/spells.py mod: after the MP flags, Scan / Warp free (-scan, -warp) and Ultima 254 (-u254)
        for arg, spell, mp in (("scan_all", 24, 0), ("warp_all", 42, 0), ("ultima_254_mp", 20, 254)):
            if self.a.get(arg):
                self.T.set("ability", self.M.spell(spell), use_value=mp)
        self._mp("Lore",[self.M.spell(i) for i in range(139, 163)], "lores_mp")
        summons = [self.M.spell(54 + e) for e in range(27)]
        new = self._mp("summon", summons, "esper_mp", floor=1)
        base = self.T.base("ability")
        self.summon_mp = {e: (new or {}).get(s, int(base.rows[s]["use_value"] or 0)) if s in base.rows else 0
                          for e, s in enumerate(summons)}

    # --- espers --------------------------------------------------------------------------------------------
    def _bnw_sp(self):
        """Each spell's BNW SP: the least any BNW esper asks; a spell no BNW esper teaches costs its WC tier's
        median BNW SP (esper_spell_tiers)."""
        sp = {}
        for e in self.data["espers"]:
            for s in e.get("spells", []):
                if isinstance(s.get("ability_id"), int):
                    sp[s["ability_id"]] = min(sp.get(s["ability_id"], 99), s["sp"])
        for tier in self.wc["esper_spell_tiers"]["tiers"]:
            ids = [self.M.spell(s) for s in tier]
            have = sorted(sp[x] for x in ids if x in sp)
            fill = have[len(have) // 2] if have else 15
            for x in ids:
                sp.setdefault(x, fill)
        for x in self.spells:
            sp.setdefault(x, 15)
        return sp

    def _tier_of(self, ability):
        for i, tier in enumerate(self.wc["esper_spell_tiers"]["tiers"]):
            if ability in {self.M.spell(s) for s in tier}:
                return i
        return None

    def _tiered_spell(self):
        """data/espers.py randomize_spells_tiered get_spell: a weighted tier, the top tier by its own odds."""
        t = self.wc["esper_spell_tiers"]
        tier = self._weighted(t["weights"])
        if tier < len(t["weights"]) - 1:
            return self.M.spell(self.rng.choice(t["tiers"][tier]))
        return self.M.spell(t["tier_s"][self._weighted([w for _, w in t["tier_s"]])][0])

    def _weighted(self, weights):
        """utils/weighted_random.py"""
        r = self.rng.random() * sum(weights)
        for i, w in enumerate(weights):
            r -= w
            if r < 0:
                return i
        return len(weights) - 1

    def _replacement(self, ability, exclude):
        """data/spells.py get_replacement: a spell of the same tier, not excluded."""
        t = self._tier_of(ability)
        if t is None:
            return None
        same = [self.M.spell(s) for s in self.wc["esper_spell_tiers"]["tiers"][t]]
        pick = [x for x in same if x not in exclude]
        return self.rng.choice(pick) if pick else None

    def espers(self):
        a, rng = self.a, self.rng
        espers = [copy.deepcopy(e) for e in self.data["espers"]]
        bnw = {e["snes_id"]: e for e in self.data["espers"]}
        sp_of = self._bnw_sp()
        done = []
        lists = [[(s["ability_id"], s["sp"]) for s in e.get("spells", []) if isinstance(s.get("ability_id"), int)]
                 for e in espers]
        if a.get("esper_spells_shuffle") or a.get("esper_spells_shuffle_random_rates"):
            # data/espers.py shuffle_spells: every taught spell, rarest last, onto the espers' shuffled spell counts
            from collections import Counter
            pool = [s for lst in lists for s in lst]
            freq = Counter(x for x, _ in pool)
            pool.sort(key=lambda s: freq[s[0]])
            counts = [len(lst) for lst in lists]
            rng.shuffle(counts)
            lists = [[] for _ in espers]
            open_ = [i for i, c in enumerate(counts) if c]
            tries = 0
            while pool and open_:
                i = rng.choice(open_)
                ability, sp = pool[-1]
                tries += 1
                if ability in {x for x, _ in lists[i]} and tries < 2000:
                    continue
                pool.pop()
                if a.get("esper_spells_shuffle_random_rates"):
                    sp = SP_FOR_RATE[rng.choice(LEARN_RATES)]
                lists[i].append((ability, sp))
                if len(lists[i]) >= counts[i]:
                    open_.remove(i)
            done.append("spells shuffled" + (" (random SP)" if a.get("esper_spells_shuffle_random_rates") else ""))
        elif _flag(a, "esper_spells_random"):
            lo, hi = a["esper_spells_random_min"], a["esper_spells_random_max"]
            lists = [[(x, sp_of[x]) for x in rng.sample(self.spells, rng.randint(lo, hi))] for _ in espers]
            done.append(f"{lo}-{hi} random spells")
        elif a.get("esper_spells_random_tiered"):
            lists = []
            for _ in espers:
                lst = []
                for _ in range(rng.randint(1, 5)):
                    for _try in range(20):
                        x = self._tiered_spell()
                        if x not in {y for y, _ in lst}:
                            lst.append((x, sp_of[x]))
                            break
                lists.append(lst)
            done.append("tiered random spells")
        # spells no one may learn (WC's -nu, -nfps, -rls...): replaced in random lists, else taken out
        if self.removed:
            random_lists = _flag(a, "esper_spells_random") or a.get("esper_spells_random_tiered")
            for i, lst in enumerate(lists):
                out = []
                for x, sp in lst:
                    if x not in self.removed:
                        out.append((x, sp))
                    elif random_lists:
                        r = self._replacement(x, self.removed | {y for y, _ in lst} | {y for y, _ in out})
                        if r is not None:
                            out.append((r, sp_of[r]))
                lists[i] = out
        if a.get("esper_learnrates_random"):
            lists = [[(x, SP_FOR_RATE[rng.choice(LEARN_RATES)]) for x, _ in lst] for lst in lists]
            done.append("random SP")
        if a.get("esper_learnrates_random_tiered"):
            out = []
            for lst in lists:
                new = []
                for x, sp in lst:
                    t = self._tier_of(x)
                    new.append((x, SP_FOR_RATE[rng.choice(TIER_RATES[t])] if t is not None else sp))
                out.append(new)
            lists = out
            done.append("tiered random SP")
        for e, lst in zip(espers, lists):
            e["spells"] = [{"slot": self.spells.index(x) if x in self.spells else -1, "name": self.name(x), "sp": sp,
                            "ability_id": x} for x, sp in lst]
        # EL bonus and the while-equipped bonus (the user: the equip bonus follows the EL bonus flags)
        kinds = {e["el_bonus"]: e["el_bonus_text"] for e in self.data["espers"] if e.get("el_bonus_text")}
        equips = [(e["equip_bonus"], e.get("equip_bonus_text", "")) for e in self.data["espers"]]
        if a.get("esper_bonuses_shuffle"):
            el = [e["el_bonus"] for e in espers]
            rng.shuffle(el)
            eq = list(equips)
            rng.shuffle(eq)
            for e, k, q in zip(espers, el, eq):
                e["el_bonus"], e["el_bonus_text"] = k, kinds.get(k, "")
                e["equip_bonus"], e["equip_bonus_text"] = copy.deepcopy(q[0]), q[1]
            done.append("bonuses shuffled")
        elif _flag(a, "esper_bonuses_random"):
            pct = a.get("esper_bonuses_random_percent", 100) / 100.0
            kinds_all = list(range(len(self.data["el_bonuses"])))
            distinct = []
            for q in equips:
                if q[1] and all(json.dumps(q[0], sort_keys=True) != json.dumps(d[0], sort_keys=True) for d in distinct):
                    distinct.append(q)
            none = {k: ([] if isinstance(v, list) else 0) for k, v in equips[0][0].items()}
            for e in espers:
                k = rng.choice(kinds_all) if rng.random() < pct else -1
                e["el_bonus"], e["el_bonus_text"] = k, kinds.get(k, "")
                q = rng.choice(distinct) if rng.random() < pct else (none, "")
                e["equip_bonus"], e["equip_bonus_text"] = copy.deepcopy(q[0]), q[1]
            done.append(f"random bonuses ({a.get('esper_bonuses_random_percent', 100)}%)")
        # who may equip each esper
        if _flag(a, "esper_equipable_random"):
            lo, hi = a["esper_equipable_random_min"], a["esper_equipable_random_max"]
            for e in espers:
                self._users(e, rng.sample(list(ESPER_USERS), rng.randint(lo, hi)))
            done.append(f"{lo}-{hi} random users")
        elif _flag(a, "esper_equipable_balanced_random"):
            per = a["esper_equipable_balanced_random_value"]
            possible = list(ESPER_USERS)
            for e in espers:
                # data/espers.py equipable_balanced_random
                if len(possible) < per:
                    group = possible
                    possible = list(ESPER_USERS)
                    while len(group) < per:
                        c = rng.choice(possible)
                        if c not in group:
                            group.append(c)
                            possible.remove(c)
                else:
                    group = rng.sample(possible, per)
                    for c in group:
                        possible.remove(c)
                self._users(e, group)
            done.append(f"{per} balanced users")
        for e in espers:
            e["summon_mp"] = self.summon_mp.get(e["snes_id"], 0)
        self.esper_list = espers
        self._learning_espers(espers)
        if done:
            self.summary.append("espers: " + ", ".join(done))
        self._spoil_espers(espers, bnw)

    def _users(self, e, chars):
        chars = sorted(chars)
        e["users"] = chars
        e["user_status_ids"] = [c + 1 for c in chars]

    def _learning_espers(self, espers):
        """The PR's esper menu lists learning type 2 rows (value1 = the magicite, value2 = BNW's 0: SP teaches)."""
        le = self.T.port("learning")
        rows = sorted(rid for rid, r in le.rows.items() if r["type_id"] == "2")
        want = [(e["content_id"], self.ability_content[s["ability_id"]]) for e in espers
                for s in e["spells"] if s["ability_id"] in self.ability_content and isinstance(e.get("content_id"), int)]
        while len(rows) < len(want):
            rows.append(self.T.new_row("learning", rows[0]))
        for rid, (esper, content) in zip(rows, want):
            self.T.set("learning", rid, type_id=2, job_id=0, value1=esper, value2=0, content_id=content)
        for rid in rows[len(want):]:
            self.T.set("learning", rid, type_id=0, job_id=0, value1=0, value2=0)

    def _spoil_espers(self, espers, bnw):
        lines = ["", "-" * 40, "Espers (Use BNW Rules: these replace WC's Espers section)", "-" * 40]
        for e in sorted(espers, key=lambda e: e["name"]):
            users = "All" if len(e["users"]) == 12 else " ".join(CHARACTERS[c] for c in e["users"]) or "None"
            spells = ", ".join(f"{s['name']} {s['sp']} SP" for s in e["spells"]) or "none"
            lines.append(f"{e['name']}: {e['summon_mp']} MP; spells: {spells}; EL bonus: {e['el_bonus_text'] or 'none'}; "
                         f"equip: {_equip_text(e)}; users: {users}")
        self.spoiler += lines

    # --- natural magic, Bushido, Blitz (learning type 1) -----------------------------------------------------
    def natural_learners(self):
        """WC's natural magic learners for this seed ({"terra": SNES character or None, "celes": ...}), read from
        its ROM as the port reads them, so the spoiler's WC section and this agree."""
        import types
        from port_spells import LearningPorter
        if self.rom_data is None:
            return {"terra": 0, "celes": 6}
        return LearningPorter.natural_learners(types.SimpleNamespace(data=self.rom_data))

    def learning(self):
        a = self.a
        M = self.M
        base = self.T.base("learning")
        bnw_lists = {}
        for who, job in (("terra", 1), ("celes", 7)):
            bnw_lists[who] = sorted((int(r["value1"]), self.content_ability.get(int(r["content_id"])))
                                    for r in base if r["type_id"] == "1" and int(r["job_id"]) == job)
        learners = {"terra": 0, "celes": 6}       # BNW's, where -nm1 / -nm2 are off
        if a.get("natural_magic1") or a.get("natural_magic2"):
            wc = self.natural_learners()
            for n, who in ((1, "terra"), (2, "celes")):
                if a.get(f"natural_magic{n}"):
                    learners[who] = wc.get(who)
        lists, notes = {}, []
        for n, who in ((1, "terra"), (2, "celes")):
            lst = [(lv, x) for lv, x in bnw_lists[who] if x is not None]
            if a.get(f"natural_magic{n}"):
                if a.get(f"random_natural_levels{n}"):
                    levels = sorted(self.rng.sample(range(1, 100), len(lst)))
                    lst = [(lv, x) for lv, (_, x) in zip(levels, lst)]
                if a.get(f"random_natural_spells{n}"):
                    pool = [x for x in self.spells if x not in self.removed]
                    picks = self.rng.sample(pool, min(len(pool), len(lst)))
                    lst = [(lv, x) for (lv, _), x in zip(lst, picks)]
            lst = [(lv, x) for lv, x in lst if x not in self.removed]
            lists[who] = lst
        want = []
        for who in ("terra", "celes"):
            c = learners[who]
            if c is None:
                notes.append(f"{who.title()}'s list: nobody")
                continue
            jobs = [c + 1] + ([19] if c == 0 else [])
            want += [(job, lv, x) for job in jobs for lv, x in lists[who]]
            notes.append(f"{who.title()}'s list -> {CHARACTERS[c]}")
        # Bushido and Blitz: BNW's levels, the seed's learners
        cs = self.T.port("character_status")
        skill_want = []
        for flag, (cmd, job, abilities) in SKILL_COMMANDS.items():
            levels = sorted((int(r["value1"]), self.content_ability.get(int(r["content_id"])))
                            for r in base if r["type_id"] == "1" and int(r["job_id"]) == job)
            holders = [c for c in range(14) if flag in self.flags or a.get({"-sel": "swdtechs_everyone_learns",
                                                                           "-bel": "blitzes_everyone_learns"}[flag])
                       or str(cmd) in {cs.rows[c + 1].get(f"command_id{k}") for k in range(1, 7)}]
            for c in holders:
                skill_want += [(c + 1, lv, x) for lv, x in levels if x is not None]
        le = self.T.port("learning")
        skills = set(range(124, 140))
        natural_rows, skill_rows = [], []
        for rid, r in sorted(le.rows.items()):
            if r["type_id"] != "1":
                continue
            (skill_rows if self.content_ability.get(int(r["content_id"])) in skills else natural_rows).append(rid)
        for pool, wanted in ((natural_rows, want), (skill_rows, skill_want)):
            template = pool[0] if pool else next(rid for rid, r in le.rows.items() if r["type_id"] == "1")
            while len(pool) < len(wanted):
                pool.append(self.T.new_row("learning", template))
            for rid, (job, lv, x) in zip(pool, wanted):
                self.T.set("learning", rid, type_id=1, job_id=job, value1=lv, value2=0, content_id=self.ability_content[x])
            for rid in pool[len(wanted):]:
                self.T.set("learning", rid, type_id=0, job_id=0, value1=0, value2=0)
        self.summary.append("natural magic: " + "; ".join(notes))
        self.spoiler += ["", "-" * 40, "Natural Magic (Use BNW Rules)", "-" * 40]
        for who in ("terra", "celes"):
            c = learners[who]
            self.spoiler.append(f"{who.title()}'s list ({CHARACTERS[c] if c is not None else 'nobody'}): " +
                                ", ".join(f"{self.name(x)} {lv}" for lv, x in lists[who]))

    # --- dances (-das) ---------------------------------------------------------------------------------------
    def dances(self):
        if not self.a.get("dances_shuffle"):
            return
        base = self.T.base("ability_random_group")
        groups = {}
        for r in base:
            groups.setdefault(int(r["group_id"]), []).append(int(r["id"]))
        steps = []      # per dance: shift, repeat, uncommon, rare
        for k in range(8):
            native = [int(base.rows[i]["ability_id"]) for i in sorted(groups[DANCE_NATIVE + k])]
            steps.append([native[3], native[0], native[1], native[2]])
        flat = [x for s in steps for x in s]
        self.rng.shuffle(flat)
        steps = [flat[4 * k:4 * k + 4] for k in range(8)]
        for k, (shift, repeat, uncommon, rare) in enumerate(steps):
            for rid, x in zip(sorted(groups[DANCE_NATIVE + k]), (repeat, uncommon, rare, shift)):
                self.T.set("ability_random_group", rid, ability_id=x)
            elsewhere = sorted(groups[DANCE_ELSEWHERE + k])
            for rid, x in zip(elsewhere, (STUMBLE, shift, uncommon, rare, repeat)):
                self.T.set("ability_random_group", rid, ability_id=x)
        self.summary.append("dance steps shuffled")
        self.spoiler += ["", "-" * 40, "Dances (Use BNW Rules)", "-" * 40]
        for k, s in enumerate(steps):
            self.spoiler.append(f"Dance {k + 1}: " + ", ".join(self.name(x) for x in s))

    # --- who may equip what ----------------------------------------------------------------------------------
    def _jobs(self, table, gid):
        r = table.rows.get(int(gid))
        return frozenset(j for j in range(1, 23) if r and r.get(f"job{j}_accept") == "1")

    def equipment(self):
        a, rng, M = self.a, self.rng, self.M
        bjg = self.T.base("job_group")
        items = {}       # SNES item -> [kind, BNW's characters, extra jobs, (table, id)]
        for i in range(255):
            m = M.item(i)
            if not m or m[0] == "item":
                continue
            row = self.T.base(m[0]).rows.get(m[1])
            if not row or not row.get("equip_job_group_id"):
                continue
            jobs = self._jobs(bjg, row["equip_job_group_id"])
            kind = "relic" if 176 <= i <= 230 else "shield" if 90 <= i <= 104 else "gear"
            items[i] = [kind, {j - 1 for j in jobs if 1 <= j <= 14}, jobs - set(range(1, 15)) - {15, 16, 17, 18, 19}, m]
        tiers = self.wc.get("chest_item_tiers", [])
        done = []
        for kind, prefix in (("gear", "item_equipable"), ("relic", "item_equipable_relic")):
            pick = [i for i, v in items.items() if (v[0] == "relic") == (kind == "relic") and v[1]]
            if _flag(a, prefix + "_random"):
                lo, hi = a[prefix + "_random_min"], a[prefix + "_random_max"]
                for i in pick:
                    items[i][1] = set(rng.sample(list(ITEM_USERS), rng.randint(lo, hi)))
                done.append(f"{kind} random {lo}-{hi}")
            elif _flag(a, prefix + "_balanced_random"):
                per = a[prefix + "_balanced_random_value"]
                possible = list(ITEM_USERS)
                for i in pick:
                    # data/items.py equipable_balanced_random
                    if len(possible) < per:
                        group = possible
                        possible = list(ITEM_USERS)
                        while len(group) < per:
                            c = rng.choice(possible)
                            if c not in group:
                                group.append(c)
                                possible.remove(c)
                    else:
                        group = rng.sample(possible, per)
                        for c in group:
                            possible.remove(c)
                    items[i][1] = set(group)
                done.append(f"{kind} balanced {per}")
            elif a.get(prefix + "_tiered_random"):
                # data/items.py equipable_tiered (chest_item_tiers: lowest tier most characters)
                mins, maxes = [13, 11, 7, 4, 1], [14, 12, 10, 6, 3]
                for i in pick:
                    if i == 102:
                        continue
                    t = next((k - 5 for k, tier in enumerate(tiers) if i in tier), -1)
                    chars = rng.sample(list(ITEM_USERS), rng.randint(mins[t], maxes[t]))
                    if i == 103 and all(c in (12, 13) for c in chars):
                        chars = rng.sample(list(ITEM_USERS), 3)
                    items[i][1] = set(chars)
                if 102 in items and 103 in items:
                    items[102][1] = set(items[103][1])
                done.append(f"{kind} tiered")
            elif _flag(a, prefix + "_original_random"):
                pct = a[prefix + "_original_random_percent"]
                self._original_random(items, pick, pct)
                done.append(f"{kind} BNW's {'+' if pct > 0 else ''}{pct}%")
            elif _flag(a, prefix + "_shuffle_random"):
                # data/items.py equipable_shuffle_random: each character's list goes to another, then original_random
                lists = [[i for i in pick if c in items[i][1]] for c in ITEM_USERS]
                for i in pick:
                    items[i][1] = set()
                rng.shuffle(lists)
                for c, lst in zip(ITEM_USERS, lists):
                    for i in lst:
                        items[i][1].add(c)
                self._original_random(items, pick, a[prefix + "_shuffle_random_percent"])
                done.append(f"{kind} shuffled")
        nonenc = self._hard_item("NonEncountItemId")
        if a.get("moogle_charm_all") and nonenc in items:
            items[nonenc][1] = set(ITEM_USERS)
            done.append("BNW's no-encounter relic for all")
        locked = self._locks(items)
        # every equipable item's group found again by its character set (the overlay can replace a job_group row the
        # seed's port made: ids past the game's are both's new rows)
        jg = self.T.port("job_group")
        by_set = {}
        for gid in sorted(jg.rows):
            by_set.setdefault(self._jobs(jg, gid), gid)
        changed = 0
        for i, (kind, chars, extra, (table, rid)) in sorted(items.items()):
            js = {c + 1 for c in chars}
            if js:
                js |= {15, 16, 17, 18}
            if 1 in js:
                js.add(19)
            js = frozenset(js | extra)
            if js not in by_set:
                gid = max(jg.rows) + 1
                jg.rows[gid] = {"id": str(gid), **{f"job{j}_accept": "1" if j in js else "0" for j in range(1, 23)}}
                self.T.t["job_group"][1].add(gid)
                by_set[js] = gid
            changed += self.T.set(table, rid, equip_job_group_id=by_set[js])
        self.summary.append(f"equipment: {', '.join(done) or 'BNW'}'s; {len(locked)} BNW locks; {changed} items' groups set")
        self.locks = locked

    def _original_random(self, items, pick, pct):
        """data/items.py equipable_original_random: each character added (or taken off) with pct% odds."""
        if not pct:
            return
        p = pct / 100.0
        for i in pick:
            for c in ITEM_USERS:
                if p < 0 and c in items[i][1] and self.rng.random() < -p:
                    items[i][1].discard(c)
                elif p > 0 and c not in items[i][1] and self.rng.random() < p:
                    items[i][1].add(c)

    def _hard_item(self, member):
        """The SNES item BNW gives one of the game's special-item roles (bnw_data hard_items, by content id)."""
        for h in self.data.get("hard_items", []):
            if h.get("member") == member and h.get("bnw"):
                cid = h["bnw"][0].get("content_id")
                return next((i for i in range(255) if self.M.item(i) and self.M.item_content(i) == cid), None)
        return None

    def _locks(self, items):
        """BNW's locks, kept through the flags (the user, 2026-12-10): an item BNW gives no one stays no one's; a relic
        that changes a dealt command goes to the seed's holders of that command (and Gogo, if BNW lets him); a relic
        that changes Fight or Magic, or grants Offering / BNW's Soul Box, to BNW's own characters; no shield for Cyan
        or Sabin."""
        base_items = {i: v for i, v in items.items()}
        fg = self.T.base("function_group")
        cs = self.T.port("character_status")
        held = {c: {cs.rows[c + 1].get(f"command_id{k}") for k in range(1, 7)} for c in range(14)}
        locked = {}
        for i, (kind, chars, extra, (table, rid)) in items.items():
            row = self.T.base(table).rows[rid]
            bnw_chars = {j - 1 for j in self._jobs(self.T.base("job_group"), row["equip_job_group_id"]) if 1 <= j <= 14}
            if not bnw_chars:
                items[i][1] = set()
                continue
            g = fg.rows.get(int(row.get("wear_function_group_id") or 0))
            if kind == "relic" and g:
                funcs = [(g.get(f"function{n}_id"), g.get(f"function{n}_value1")) for n in (1, 2, 3)]
                change = [int(v) for f, v in funcs if f == str(COMMAND_CHANGE)]
                grant = [int(v) for f, v in funcs if f == str(GRANT_ABILITY)]
                if change and change[0] not in UNIVERSAL_COMMANDS:
                    who = {c for c in range(14) if str(change[0]) in held[c]} | ({12} & bnw_chars)
                    items[i][1] = who
                    locked[i] = f"holders of command {change[0]}"
                elif change or set(grant) & LOCKED_GRANTS:
                    items[i][1] = set(bnw_chars)
                    locked[i] = "BNW's characters"
            if kind == "shield":
                items[i][1] -= {CYAN, SABIN}
        del base_items
        return locked

    # --- prices ----------------------------------------------------------------------------------------------
    def prices(self):
        a, M = self.a, self.M
        import seed_rules
        custom = {int(k): v for k, v in self.wc.get("item_custom_values", {}).items()}
        rods = {56: 3, 53: 4, 54: 4, 55: 4, 58: 1.2, 57: 1.2}   # Poison, Fire, Ice, Thunder, Gravity, Pearl Rod
        rows = []
        for i in range(255):
            m = M.item(i)
            if not m:
                continue
            row = self.T.base(m[0]).rows.get(m[1])
            if row is not None:
                rows.append((i, m, int(row.get("buy") or 0)))
        done = []
        price = {i: p for i, _, p in rows}
        if a.get("no_priceless_items"):
            for i in price:
                if price[i] <= 2:   # 0 to 2: no price (as below)
                    price[i] = custom.get(i) or PRICELESS.get(i, price[i])
            done.append("priceless items priced")
        if a.get("shops_expensive_breakable_rods"):
            for i, f in rods.items():
                price[i] = max(min(int(price.get(i, 0) * f), 65535), 0)
            done.append("expensive rods")
        if a.get("shops_expensive_super_balls"):
            price[250] = max(min(int(price.get(250, 0) * 2), 65535), 0)
            done.append("expensive Super Balls")
        if _flag(a, "shop_prices_random_value"):
            lo, hi = a["shop_prices_random_value_min"], a["shop_prices_random_value_max"]
            price = {i: self.rng.randint(lo, hi) for i in price}
            done.append(f"random {lo}-{hi}")
        elif _flag(a, "shop_prices_random_percent"):
            lo, hi = a["shop_prices_random_percent_min"], a["shop_prices_random_percent_max"]
            price = {i: _percent(self.rng, p, lo, hi, 65535) for i, p in price.items()}
            done.append(f"{lo}-{hi}% of BNW's")
        if not done:
            return
        d = seed_rules.now().sell_divisor
        n = 0
        for i, (table, rid), old in rows:
            p = price[i] if price[i] > 2 else 0
            n += self.T.set(table, rid, buy=p, sell=p // d if d else 0)
        self.summary.append(f"prices: {', '.join(done)} ({n} changed)")

    # --- monsters: steals and drops (-ss / -sd / -ssd) ---------------------------------------------------------
    def _named(self):
        """BNW's monsters with a name (WC's shuffles take `len(enemy.name) > 0`), SNES ids."""
        mo = self.T.base("monster")
        named = self.monster_facts["named"] if self.monster_facts else range(384)
        return [e for e in named if e + 1 in mo.rows]

    def _loot_pool(self):
        """data/items.py get_random's items as content ids: every item but the empty ones and those a challenge
        flag keeps out (get_excluded), each by what it is in BNW."""
        a = self.a
        out = {EMPTY, *ABSENT}
        if a.get("no_moogle_charms"):
            out.add(self._hard_item("NonEncountItemId"))       # BNW's no-encounter relic
        # -nee (no Exp. Eggs): BNW has no EXP-up relic (the Exp. Egg's slot is Daryl's Soul): nothing to keep out
        if a.get("no_illuminas"):
            out.add(ILLUMINA)
        if a.get("no_sprint_shoes") or a.get("movement") in ("as", "bd"):
            out.add(self._hard_item("DashItemId"))             # BNW: none (everyone dashes)
        if a.get("no_free_paladin_shields"):
            out |= {CURSED_SHLD, PALADIN_SHLD}
        if a.get("permadeath"):
            out.add(FENIX_DOWN)
        return [self.M.item_content(i) for i in range(255) if i not in out and self.M.item(i)]

    @staticmethod
    def _drop_pair(row):
        """A monster row's drops as the SNES's (common, rare) slots, content ids (0: empty)."""
        rate = int(row.get("drop_rate") or 0)
        d1, d2 = int(row.get("drop_content_id1") or 0), int(row.get("drop_content_id2") or 0)
        if not rate or not (d1 or d2):
            return 0, 0
        if rate == DROP_RARE:
            return 0, d2 or d1
        if rate == DROP_COMMON:
            return d1 or d2, 0
        return d1, d2

    @staticmethod
    def _drop_cols(common, rare):
        rate, d1, d2 = ((DROP_BOTH, common, rare) if common and rare else (DROP_COMMON, common, common) if common
                        else (DROP_RARE, rare, rare) if rare else (0, 0, 0))
        return {"drop_rate": rate, "drop_content_id1": d1, "drop_content_id1_value": 1 if d1 else 0,
                "drop_content_id2": d2, "drop_content_id2_value": 1 if d2 else 0}

    def _shuffle_slots(self, slots, pct, pool):
        """data/enemies.py shuffle_steals_random / shuffle_drops_random: pct% of the slots get a random item, then
        all of them are shuffled."""
        n = int(pct / 100.0 * len(slots))
        which = list(range(len(slots)))
        self.rng.shuffle(which)
        for k in which[:n]:
            slots[k] = self.rng.choice(pool)
        self.rng.shuffle(slots)
        return slots

    def loot(self):
        a = self.a
        if not (a.get("shuffle_steals") or a.get("shuffle_drops")):
            return
        mo = self.T.base("monster")
        named = self._named()
        pool = self._loot_pool()
        done = []
        if a.get("shuffle_steals"):
            slots = [int(mo.rows[e + 1].get(c) or 0) for e in named for c in ("steal_content_id1", "steal_content_id2")]
            slots = self._shuffle_slots(slots, a.get("shuffle_steals_random_percent") or 0, pool)
            n = sum(self.T.set("monster", e + 1, steal_content_id1=slots[2 * k], steal_content_id2=slots[2 * k + 1])
                    for k, e in enumerate(named))
            done.append(f"steals shuffled, {a.get('shuffle_steals_random_percent') or 0}% random ({n} monsters changed)")
        if a.get("shuffle_drops"):
            final = set(self.wc.get("final_battle", []))
            who = [e for e in named if e not in final]
            slots = [x for e in who for x in self._drop_pair(mo.rows[e + 1])]
            slots = self._shuffle_slots(slots, a.get("shuffle_drops_random_percent") or 0, pool)
            n = sum(self.T.set("monster", e + 1, **self._drop_cols(slots[2 * k], slots[2 * k + 1]))
                    for k, e in enumerate(who))
            done.append(f"drops shuffled, {a.get('shuffle_drops_random_percent') or 0}% random ({n} monsters changed)")
        self.summary.append("loot: " + ", ".join(done) + f" over BNW's {len(named)} named monsters")

    # --- monsters: escapes (-escr), undead bosses (-bnu), Nightshade's Rage (-rnc) --------------------------------
    def escapes(self):
        """The PR keeps "can't run" on the battle party (not_escape 2: one of its monsters can't run; 3, the PR's
        own, stays): WC's parties with BNW's monsters' bits, or with -escr WC's odds for all but the bosses (data/
        enemies.py set_escapable). Only a party whose answer differs from the game's own monsters' is changed, as
        the port does (port.port_escape)."""
        if self.monster_facts is None:
            self.summary.append("escapes: WC's (no bnw/monsters.json)")
            return
        import prdata as P
        a = self.a
        van_bits = set(self.monster_facts["no_run"]["vanilla"])
        bits = set(self.monster_facts["no_run"]["bnw"])
        pct = a.get("encounters_escapable_random")
        if pct is not None:
            skip = set(self.wc.get("bosses", [])) | {SRBEHEMOTH2, INVINCIBLE_GUARDIAN}
            for e in range(384):
                if e in skip:
                    continue
                if self.rng.random() >= pct / 100.0:
                    bits.add(e)
                else:
                    bits.discard(e)
        van = P.Table("monster_party")
        mp = self.T.port("monster_party")
        n = 0
        for pid in sorted(mp.rows):
            r = mp.rows[pid]
            if pid > PARTIES or pid not in van.rows or "3" in (r["not_escape"], van.rows[pid]["not_escape"]):
                continue
            mons = [int(r[f"monster{i}"] or 0) for i in range(1, 10)]
            mons = [m for m in mons if m]
            if not mons:
                continue
            old, new = any(m - 1 in van_bits for m in mons), any(m - 1 in bits for m in mons)
            want = (2 if new else 0) if old != new else int(van.rows[pid]["not_escape"] or 0)
            n += self.T.set("monster_party", pid, not_escape=want)
        how = f"-escr {pct}% (bosses BNW's)" if pct is not None else "BNW's"
        self.summary.append(f"escapes: {how}, {len(bits)} monsters can't run ({n} parties changed)")

    def undead(self):
        """-bnu: data/enemies.py no_undead_bosses on BNW's rows (species bit and the battle's Undead flag group, as
        the port writes them: port.flag_group_with)."""
        if not self.a.get("boss_no_undead"):
            return
        import port as PT
        groups = self.T.port("monster_flag_group")
        new_rows = set()
        n = 0
        for e in sorted(set(self.wc.get("bosses", [])) | {SRBEHEMOTH2}):
            row = self.T.port("monster").rows.get(e + 1)
            if row is None:
                continue
            gid = PT.flag_group_with(groups, int(row["monster_flag_group_id"] or 0), PT.UNDEAD_FLAG, False, new_rows)
            n += self.T.set("monster", e + 1, species=int(row["species"] or 0) & ~UNDEAD_SPECIES, monster_flag_group_id=gid)
        self.T.t["monster_flag_group"][1].update(new_rows)
        self.summary.append(f"bosses not undead ({n} BNW monsters changed)")

    def rages(self):
        """-rnc: data/rages.py no_charm, Nightshade's second Rage attack (Charm) -> its special, BNW's."""
        if not self.a.get("rages_no_charm"):
            return
        special = (self.monster_facts or {}).get("specials", {}).get(str(NIGHTSHADE))
        if special is None:
            self.summary.append("-rnc: Nightshade's special unknown (no bnw/monsters.json): BNW's Rage kept")
            return
        g = self.T.base("monster").rows[NIGHTSHADE + 1]["rage_ability_random_group_id"]
        arg = self.T.base("ability_random_group")
        rows = [rid for rid in sorted(arg.rows) if arg.rows[rid]["group_id"] == g and arg.rows[rid]["ability_id"] != "1"]
        n = sum(self.T.set("ability_random_group", rid, ability_id=special) for rid in rows)
        self.summary.append(f"Nightshade's Rage: {self.name(special)} for Charm ({n} rows)")

    # --- the Runic / Bushido weapons ---------------------------------------------------------------------------
    def command_weapons(self):
        """The seed's lists for the plugin (wc_seed.json command_weapons, PR weapon content ids): BNW's, or with -stra
        every weapon (data/items.py swdtech_runic_all)."""
        weapons = sorted({self.M.item_content(i) for i in range(255) if self.M.item(i) and self.M.item(i)[0] == "weapon"})
        allw = bool(self.a.get("swdtech_runic_all"))
        self.weapons = {cmd: {"vanilla": d["vanilla"], "seed": weapons if allw else d["bnw"]}
                        for cmd, d in self.data.get("command_weapons", {}).items()}
        self.summary.append("Runic/Bushido: " + ("every weapon" if allw else "BNW's weapons"))

    def run(self):
        self.stats()
        self.mp()
        self.espers()
        self.learning()
        self.dances()
        self.equipment()
        self.prices()
        self.loot()
        self.escapes()
        self.undead()
        self.rages()
        self.command_weapons()
        self.T.save()
        return {"espers": self.esper_list, "summary": "bnw random: " + "; ".join(self.summary),
                "spoiler": self.spoiler, "command_weapons": self.weapons}


def apply(port_dir, bnw_dir, rom_data, wcdata_path, flags, log=lambda m: None):
    """WC's flags on BNW's data in the seed's port folder (after wc_bnw_overlay.apply). rom_data: WC's output ROM
    bytes (its natural magic learners), or None."""
    r = BnwRandomizer(port_dir, bnw_dir, rom_data, _load(wcdata_path), flags, log).run()
    log(r["summary"])
    return r
