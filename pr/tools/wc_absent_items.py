"""Items the seed's game doesn't have, kept out of what Worlds Collide hands out.

A mod under the seed (wc_seed.py) can leave vanilla items' slots empty: no name, no stats, no price. WC still
deals them, since it knows vanilla's items only. wc_seed.py names those slots in WC_PORT_ABSENT (SNES item ids) and
wc_run.py applies patches() to WC's modules as they load: wherever WC dealt an absent item, it deals another of the
same kind and shop tier instead (shops, chests, Colosseum rewards, the auction, starting junk, item rewards, the
Throwables objective), before its log and its ROM are written.

The picks have their own random stream, and WC's lists keep their lengths: everything else in the seed is what it
was without this.
"""
import os
import random

ENV = "WC_PORT_ABSENT"


def absent():
    """The absent items' SNES ids, from wc_seed.py."""
    return {int(i) for i in os.environ.get(ENV, "").split()}


class Swap:
    """What WC deals instead of an absent item. `items`: WC's data.items.Items, once it exists."""

    def __init__(self, gone):
        self.gone = set(gone)
        self.items = None
        self.fixed = {}
        self._rng = None

    @property
    def rng(self):
        if self._rng is None:
            import args
            self._rng = random.Random(f"{getattr(args, 'seed', '')}|absent items")
        return self._rng

    def pick(self, item, taken=()):
        """An item the game has, of `item`'s type and WC shop tier, neither in `taken` nor kept out by a flag."""
        from data.shop_item_tiers import tiers
        kind = self.items.get_type(item)
        out = self.gone | set(taken) | set(self.items.get_excluded()) | {self.items.EMPTY}
        same = [t for t in tiers[kind] if item in t]
        for pool in same + [[i.id for i in self.items.type_items[kind]]]:
            pool = sorted(set(pool) - out)
            if pool:
                return self.rng.choice(pool)
        return item

    def same(self, key, item):
        """pick(), the same answer for the same key (a chest listed twice, the auction's own item)."""
        if (key, item) not in self.fixed:
            self.fixed[key, item] = self.pick(item)
        return self.fixed[key, item]


def patches(gone):
    """{WC module: patch(module)} for wc_run.py's import hook."""
    swap = Swap(gone)

    def after(cls, name, then):
        original = getattr(cls, name)

        def wrapped(self, *a, **k):
            result = original(self, *a, **k)
            then(self)
            return result

        setattr(cls, name, wrapped)

    def items(module):
        I = module.Items
        after(I, "__init__", lambda self: setattr(swap, "items", self))
        # item rewards: a reward list that names an absent item gives one of its others for it
        real = [i for i in I.GOOD if i not in swap.gone]
        if real and len(real) < len(I.GOOD):
            I.GOOD = [i if i not in swap.gone else swap.rng.choice(real) for i in I.GOOD]
        get_random, get_id = I.get_random, I.get_id

        def random_item(self, exclude=None, item_types=None):
            exclude = [] if exclude is None else exclude
            got = get_random(self, exclude, item_types)
            return swap.pick(got, exclude) if got in swap.gone else got

        def item_id(self, name):
            got = get_id(self, name)
            return swap.same("name", got) if got in swap.gone else got

        I.get_random, I.get_id = random_item, item_id

    def shops(module):
        def mod(self):
            for shop in self.all_shops:
                for n, item in enumerate(shop.items):
                    if item in swap.gone:
                        shop.items[n] = swap.pick(item, shop.items)

        after(module.Shops, "mod", mod)

    def chests(module):
        def tiers(self):
            # new lists: WC reads its own tiers elsewhere (who may equip what)
            def real(tier):
                have = [i for i in tier if i not in swap.gone]
                return [i if i not in swap.gone else swap.rng.choice(have) for i in tier] if have else tier
            self.item_tiers = [real(tier) for tier in self.item_tiers]

        def mod(self):
            for chest in self.all_chests + [c for chests in self.map_chests for c in chests]:
                if chest.type == module.Chest.ITEM and chest.contents in swap.gone:
                    chest.contents = swap.same(chest.bit, chest.contents)

        after(module.Chests, "__init__", tiers)
        after(module.Chests, "mod", mod)

    def coliseum(module):
        def mod(self):
            # rewards WC left alone aren't the seed's: the game keeps its own
            if self.args.coliseum_rewards_random or self.args.coliseum_rewards_shuffle_random:
                for match in self.matches:
                    if match.reward in swap.gone:
                        match.reward = swap.pick(match.reward)

        after(module.Coliseum, "mod", mod)

    def start(module):
        original = module.Start.start_items_mod

        def start_items_mod(self, *a, **k):
            # -sj draws from the lowest tier of each kind: the next tier's items for the absent ones
            from data.shop_item_tiers import tiers
            lowest = [(kind, kind[0]) for kind in (tiers.values() if isinstance(tiers, dict) else tiers) if kind]
            try:
                for kind, low in lowest:
                    spare = [i for t in kind[1:2] for i in t if i not in swap.gone]
                    kind[0] = [spare.pop(swap.rng.randrange(len(spare))) if i in swap.gone and spare else i for i in low]
                return original(self, *a, **k)
            finally:
                for kind, low in lowest:
                    kind[0] = low

        module.Start.start_items_mod = start_items_mod

    def throwables(module):
        ids = module.THROWABLE_IDS
        real = [i for i in ids if i not in swap.gone]
        ids[:] = [i if i not in swap.gone else real[0] for i in ids]

    return {"data.items": items, "data.shops": shops, "data.chests": chests, "data.coliseum": coliseum,
            "event.start": start, "objectives.results.throwables": throwables}
