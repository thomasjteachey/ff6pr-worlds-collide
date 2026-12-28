// The bnw_rules check's plan: a seed made with -bnw ("Use BNW rules", WcBnwRules) plays by Brave New World's rules.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Last.Battle;
using Last.Data.Master;
using Last.Management;
using UnityEngine;
using PrKit.Ff6;
using BnwImages = BraveNewWorld.PR.BnwMonsterImages;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> RulesPlan(string name) => name switch
        {
            "bnw_rules" => Plan_bnw_rules(name),
            "rules_off" => Plan_rules_off(name),
            "bnw_tower" => Plan_bnw_tower(name),
            _ => null,
        };

        static bool SharedRulesOn => WcBnwRules.On;

        static void Rule(bool ok, string what) => Check(ok, "bnw_rules: " + what);

        // What came with the sync to BNW 0.26.140 (after WC 0.6.81), in either state: on in a -bnw seed, the game's own when the
        // rules are off. The kit's hooks are called as the game calls them; the tables are the ones the game reads.
        const int BatteryItem = 36, BatteryEffect = 127;
        static void SyncedRules(bool on, string when, Action<bool, string> check)
        {
            var mm = MasterManager.Instance;
            int hp = 20000;
            SnesHpAmountCap.Amount_Postfix(ref hp);
            check(hp == (on ? SnesHpAmountCap.Max : 20000), $"{when}: a 20000 HP-based hit is {hp}");
            var trance = CalcExecuteFF6.TranceConditions;
            bool native = trance != null && trance.Contains(Last.Defaine.ConditionType.Trance);
            check(native != on, $"{when}: the game's own Morph x2 {(native ? "stands" : "is out")} ({trance?.Length} conditions)");
            var looks = HarmonyLib.AccessTools.Field(typeof(PrKit.EffectLooks), "looks")?.GetValue(null)
                as IReadOnlyDictionary<int, PrKit.EffectLook>;
            int row = BatteryEffect + WcBnwRules.EffectOffset;
            check(on ? looks?.ContainsKey(row) == true : looks == null || looks.Count == 0,
                  $"{when}: battle effect looks [{(looks == null ? "none" : string.Join(",", looks.Keys))}]");
        }

        // the seed's tables: Mana Battery's effect row, and the game's own row 127 untouched in every seed
        static void SyncedData(bool on, Action<bool, string> check)
        {
            var mm = MasterManager.Instance;
            int row = BatteryEffect + (on ? WcBnwRules.EffectOffset : 0);
            int battery = mm.GetData<Item>(BatteryItem)?.BattleEffectAssetId ?? 0;
            var effect = mm.GetData<BattleEffectAsset>(battery);
            var own = mm.GetData<BattleEffectAsset>(BatteryEffect);
            check(battery == row && effect != null && (effect.AssetName == "ef_ff6_rasp") == on,
                  $"item {BatteryItem}'s battle effect {battery} ({effect?.AssetName})");
            check(own != null && own.AssetName != "ef_ff6_rasp", $"battle effect {BatteryEffect} is the game's ({own?.AssetName})");
            if (!on) return;
            var d = BraveNewWorld.PR.EsperHooks.D;
            check(d?.FractionalBosses?.Count > 50, $"the boss list for fractional spells: {d?.FractionalBosses?.Count}");
            check(d != null && d.CancelTurnOnCure.OrderBy(x => x).SequenceEqual(new[] { 51, 97 }),
                  $"curing these statuses cancels the turn: {string.Join(",", d?.CancelTurnOnCure ?? Array.Empty<int>())}");
        }

        // a seed without -bnw: none of it
        static List<(float, Func<bool>)> Plan_rules_off(string name) => new List<(float, Func<bool>)>
        {
            (0f, (Func<bool>)(() =>
            {
                Check(!WcBnwRules.HasFlag(WcSeeds.Active?.Flags) && !WcBnwRules.On, $"{name}: the seed plays by the game's rules ({WcSeeds.Active?.Flags})");
                SyncedRules(false, "normal seed", (ok, what) => Check(ok, $"{name}: {what}"));
                SyncedData(false, (ok, what) => Check(ok, $"{name}: {what}"));
                return true;
            })),
        };

        static List<(float, Func<bool>)> Plan_bnw_rules(string name)
        {
            // the seed's tables carry BNW's cells (tools/wc_bnw_overlay.py: Fire 32 costs 18 MP at power 25 in BNW,
            // vanilla 4 / 22), the switch follows the seed's flags, BNW's ATB numbers and enemy AI are the ones in use,
            // and a battle runs on BNW's formulas (its damage log grows).
            // BNW's monster pictures (WC 0.6.52): made in WC's Magicite folder, Retainer (monster 8) drawn from BNW's
            // recolor (monster_asset 2007, mn_ff6_005 b007), the final tower (BNW's picture in the final battle's
            // background, BG_FF6_50) on while the rules are on and off when they're off (BnwMonsterImages.Switch). The
            // tower on screen and a part that dies leaving it: bnw_tower.
            long logAt = 0;
            string log = Path.Combine(BepInEx.Paths.BepInExRootPath, "bnw_damage.csv");
            long Lines()
            {
                if (!File.Exists(log)) return 0;
                using var s = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);   // the game keeps it open
                using var r = new StreamReader(s);
                long n = 0;
                while (r.ReadLine() != null) n++;
                return n;
            }
            const string RetGroup = "mn_ff6_005", RetKey = "MN_FF6_005_B007";
            void Load(string g, string k) => ResourceManager.Instance?.RequestLoadAssetBundle<Sprite>(g, k, false);
            Sprite Loaded(string g, string k)
            {
                var rm = ResourceManager.Instance;
                return rm != null && rm.CheckLoadAssetCompleted(g, k) ? rm.GetAssetData<Sprite>(g, k) : null;
            }
            // BNW's tower for the final battle's background: on or off now
            bool Tower(string when)
            {
                Plugin.L.LogInfo($"[wc test] bnw_rules: tower {when}: {(BnwImages.TowerEnabled ? "BNW's" : "the game's")} " +
                                 $"({BnwImages.Tower?.Key}, background {BnwImages.Tower?.Background}); {BnwImages.LastSwitch}");
                return BnwImages.TowerEnabled;
            }
            return new List<(float, Func<bool>)>
            {
                (0f, (Func<bool>)(() =>
                {
                    Rule(WcBnwRules.Installed, $"BNW's rules installed ({WcBnwRules.Error})");
                    Rule(WcBnwRules.HasFlag(WcSeeds.Active?.Flags), $"the seed has -bnw ({WcSeeds.Active?.Flags})");
                    Rule(WcBnwRules.On, "BNW's rules on");
                    // Fire: BNW's power 25; its MP BNW's 18 x the seed's -mmprp (moogle cup: 75-115%)
                    var fire = MasterManager.Instance.GetData<Ability>(32);
                    Rule(fire != null && fire.StandardValue == 25 && fire.UseValue >= 13 && fire.UseValue <= 20,
                          $"Fire = BNW's ({fire?.UseValue} MP of BNW's 18 x 75-115%, power {fire?.StandardValue})");
                    // Quake & co.: BNW's ability ids miss a floating target (bnw_data float_miss -> kit FloatMiss): the
                    // hook's own prefix builds the list the game reads, the finalizer puts the game's back
                    FloatMiss.Check_Prefix(out var gameList);
                    FloatMiss.Check_Finalizer(gameList);
                    Rule(FloatMiss.Applied && FloatMiss.ModList.Contains(52) && !FloatMiss.ModList.Contains(61),
                          $"float miss = BNW's ids (game [{string.Join(",", FloatMiss.GameList)}] -> [{string.Join(",", FloatMiss.ModList)}])");
                    BnwRandom();
                    BnwCaps();
                    BnwMonsters();
                    SyncedData(true, Rule);
                    SyncedRules(true, "rules on", Rule);
                    WcBnwRules.Switch(false);   // the next frame's Update turns them on again
                    SyncedRules(false, "rules off", Rule);
                    WcBnwRules.Switch(true);
                    SyncedRules(true, "rules on again", Rule);
                    Rule(SnesAtbRules.NormalK == BraveNewWorld.Rules.BnwAtb.NormalK,
                          $"ATB K = BNW's ({SnesAtbRules.NormalK} vs {BraveNewWorld.Rules.BnwAtb.NormalK})");
                    var ai = SnesAiHost.Mod;
                    Rule(ai != null && ai.GetType().FullName.Contains("BnwEnemyAi"), $"enemy AI = BNW's ({ai?.GetType().FullName})");
                    // pictures: made, the seed's rows name them
                    Rule(BnwImages.Made, "BNW's monster pictures made in WC's Magicite folder");
                    var mon = MasterManager.Instance.GetData<Monster>(8);
                    var asset = MasterManager.Instance.GetData<MonsterAsset>(2007);
                    Rule(mon?.MonsterAssetId == 2007, $"Retainer's picture = BNW's (monster_asset {mon?.MonsterAssetId})");
                    Rule(asset != null && asset.GroupName == RetGroup && asset.AssetName == "b007",
                          $"monster_asset 2007 = {asset?.GroupName}/{asset?.AssetName}");
                    Load(RetGroup, RetKey);
                    return true;
                })),
                (4f, (Func<bool>)(() =>
                {
                    var sp = Loaded(RetGroup, RetKey);
                    Rule(sp != null && sp.rect.width == 56 && sp.rect.height == 64,
                          $"BNW's Retainer picture loads ({(sp == null ? "not loaded" : $"{sp.rect.width}x{sp.rect.height}")})");
                    Rule(Tower("with BNW's rules") && BnwImages.Tower?.Background == true, "the final tower is BNW's (a background picture)");
                    BnwImages.Switch(false);   // a seed without -bnw: the PR's tower
                    return true;
                })),
                (8f, (Func<bool>)(() =>
                {
                    Rule(!Tower("switched off"), "switched off, the final tower is the PR's");
                    BnwImages.Switch(true);
                    return true;
                })),
                (12f, (Func<bool>)(() =>
                {
                    Rule(Tower("switched back on"), "switched back on, BNW's tower again");
                    BnwWeapons();
                    logAt = Lines();
                    WcBattles.Queue(7);
                    return true;
                })),
                (8f, (Func<bool>)(() =>   // early: Umaro fights on his own and wins within 20 s, and the hands' strikes need a live fight
                {
                    var b = BattlePlugManager.Instance();
                    Rule(b != null && b.IsBattle(), "in battle");
                    // -saw on BNW's Atma Weapon (BNW's own formula, WeaponEffects.Atma): still x2
                    if (WcSeeds.Active?.Flags.Split(' ').Contains("-saw") == true) AtmaSwing("bnw_rules -saw");
                    Last.UI.BattleUIManager.Instance?.SetIsAuto(true);
                    return true;
                })),
                (32f, (Func<bool>)(() =>
                {
                    long n = Lines() - logAt;
                    Rule(n > 0, $"BNW's damage log took {n} hits");
                    Plugin.L.LogInfo($"[wc test] bnw_rules: {n} hits logged, AI {SnesAiHost.Mod?.GetType().Name}");
                    return true;
                })),
            };
        }

        // BNW's caps (WC 0.6.57): the seed's game_constant_int (attack 65535, level 50) is what the game's caps read.
        // The game keeps a key -> row lookup (GameConstantIntUtility) built from the rows it saw first; a seed applied
        // in game (kit LiveData) sets new row objects, so the lookup has to be built again, or the caps stay the ones
        // the game started with (a -bnw seed made in game showed Attack 255 at level 2 on the Deck, 2026-12-11).
        // Checked twice: the caps now, and the in-game case (the lookup built, then the row replaced by a new object).
        static void BnwCaps()
        {
            int atk = Last.Systems.GameConstantIntUtility.GetValue1ByKey("MAX_ATTACK");
            int lv = Last.Systems.GameConstantIntUtility.GetValue1ByKey("MAX_LV");
            Rule(atk == 65535 && lv == 50, $"BNW's caps live (attack {atk}, level {lv})");
            try
            {
                var list = MasterManager.Instance.GetList<GameConstantInt>();
                var row = list[122];
                var probe = new GameConstantInt("122,MAX_ATTACK,4321,0") { Value1 = 4321 };
                list[122] = probe;
                PrKit.LiveData.Caches["game_constant_int"]();
                int seen = Last.Systems.GameConstantIntUtility.GetValue1ByKey("MAX_ATTACK");
                list[122] = row;
                PrKit.LiveData.Caches["game_constant_int"]();
                int back = Last.Systems.GameConstantIntUtility.GetValue1ByKey("MAX_ATTACK");
                Rule(seen == 4321 && back == atk, $"a table set in game reaches the caps (new row {seen}, restored {back})");
            }
            catch (Exception e) { Rule(false, $"caps lookup rebuild ({e.Message})"); }
            var party = UserDataManager.Instance()?.GetOwnedCharactersClone(false);
            if (party != null)
                foreach (var c in party)
                    Plugin.L.LogInfo($"[wc test] bnw_rules: {c?.Name} Lv {c?.Parameter?.ConfirmedLevel()} attack {c?.Parameter?.ConfirmedAttack()}");
        }

        // -bnw as a BNW randomizer (WC 0.6.54, tools/wc_bnw_random.py): with the test's moogle cup flags (-esr 2 5,
        // -elr, -ebr 100, -emprp, -csrp 100 125, -mmprp 75 115, -ieor 45, -ieror 45, and -sl) the seed's esper section
        // is the one BNW's rules use, differs from BNW's own, and is the spoiler's; stats and MP are within the flags'
        // range of BNW's; BNW's locks hold (Thief Glove / Heiji's Coin: the seed's Steal / Slot holders and Gogo;
        // Dragoon Seal: Edgar, Mog, Gogo; no shield for Cyan or Sabin)
        static void BnwRandom()
        {
            var seed = WcSeeds.Active;
            var D = BraveNewWorld.PR.EsperHooks.D;
            Rule(seed?.BnwEspers != null, "the seed has its own BNW esper section");
            if (seed?.BnwEspers == null || D == null) return;
            List<BraveNewWorld.Rules.Esper> own;
            using (var doc = System.Text.Json.JsonDocument.Parse(seed.BnwEspers))
                own = doc.RootElement.EnumerateArray().Select(BraveNewWorld.Rules.BnwData.ParseEsper).Where(e => e != null).ToList();
            string Spells(BraveNewWorld.Rules.Esper e) => string.Join(",", e.Spells.Select(x => $"{x.AbilityId}:{x.Sp}"));
            string Users(BraveNewWorld.Rules.Esper e) => string.Join(",", e.UserStatusIds);
            int live = own.Count(e =>
            {
                var l = D.EsperByContent(e.ContentId);
                return l != null && Spells(l) == Spells(e) && Users(l) == Users(e) && l.ElBonus == e.ElBonus && l.EquipBonusText == e.EquipBonusText;
            });
            Rule(own.Count == 27 && live == own.Count, $"BNW's rules use the seed's espers ({live}/{own.Count})");
            var bnw = BraveNewWorld.Rules.BnwData.Load(WcBnwRules.DataPath);
            int spells = own.Count(e => Spells(e) != Spells(bnw.EsperByContent(e.ContentId) ?? e));
            int bonus = own.Count(e => e.ElBonus != (bnw.EsperByContent(e.ContentId)?.ElBonus ?? e.ElBonus));
            Rule(spells >= 20 && bonus >= 10, $"the seed's espers aren't BNW's ({spells} spell lists, {bonus} EL bonuses differ)");
            var ramuh = own.First(e => e.Name == "Ramuh");
            Plugin.L.LogInfo($"[wc test] bnw_rules: Ramuh: spells {Spells(ramuh)}, EL bonus {ramuh.ElBonus} ({ramuh.ElBonusText}), " +
                             $"equip {ramuh.EquipBonusText.Replace("\n", " ")}, users {Users(ramuh)}");
            // the spoiler (-sl) lists them as they are
            var logPath = Path.Combine(seed.Dir ?? "", "wc_log.txt");
            var spoiler = File.Exists(logPath) ? File.ReadAllLines(logPath) : Array.Empty<string>();
            int listed = own.Count(e =>
            {
                var line = spoiler.FirstOrDefault(x => x.StartsWith(e.Name + ": "));
                return line != null && e.Spells.All(x => line.Contains($"{x.Name} {x.Sp} SP")) &&
                       line.Contains($"EL bonus: {(e.ElBonusText == "" ? "none" : e.ElBonusText)};");
            });
            Rule(listed == own.Count, $"the spoiler lists the seed's espers ({listed}/{own.Count}, {logPath})");
            // the section switches with the seed: BNW's own, then the seed's again
            Plugin.L.LogInfo("[wc test] bnw_rules: " + BraveNewWorld.PR.BnwHost.SetEspers(null));
            var r0 = D.EsperByContent(ramuh.ContentId);
            Rule(Spells(r0) == Spells(bnw.EsperByContent(ramuh.ContentId)), $"switched off, Ramuh is BNW's ({Spells(r0)})");
            Plugin.L.LogInfo("[wc test] bnw_rules: " + BraveNewWorld.PR.BnwHost.SetEspers(seed.BnwEspers));
            Rule(Spells(D.EsperByContent(ramuh.ContentId)) == Spells(ramuh), "switched back, Ramuh is the seed's");
            // stats and MP: within the flags' range of BNW's (the overlay's values)
            var mm = MasterManager.Instance;
            var ov = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(WcDataDir.Root, "bnw", "overlay.json"))).RootElement.GetProperty("tables");
            int statsIn = 0, statsOut = 0, statsMoved = 0;
            string Pascal(string c) => string.Concat(c.Split('_').Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1)));
            foreach (var row in ov.GetProperty("character_status").EnumerateObject())
            {
                var cs = mm.GetData<CharacterStatus>(int.Parse(row.Name));
                foreach (var col in row.Value.EnumerateObject())
                {
                    var prop = typeof(CharacterStatus).GetProperty(Pascal(col.Name));
                    if (cs == null || prop == null || !int.TryParse(col.Value.GetString(), out int v) || v == 0) continue;
                    int got = (int)prop.GetValue(cs);
                    if (got >= v && got <= v * 125 / 100 + 1) statsIn++; else statsOut++;
                    if (got != v) statsMoved++;
                }
            }
            Rule(statsIn > 50 && statsOut == 0 && statsMoved > 10, $"stats 100-125% of BNW's ({statsIn} in, {statsOut} out, {statsMoved} moved)");
            int mpIn = 0, mpOut = 0;
            var abilities = ov.GetProperty("ability");
            for (int id = 31; id <= 84; id++)
            {
                if (!abilities.TryGetProperty(id.ToString(), out var a) || !a.TryGetProperty("use_value", out var uv) || !int.TryParse(uv.GetString(), out int v)) continue;
                int got = mm.GetData<Ability>(id)?.UseValue ?? -1;
                if (id == 64 && seed.Flags.Split(' ').Contains("-scan"))   // -scan: Scan (Libra) costs 0, after the MP flags
                {
                    Rule(got == 0, $"-scan: Scan costs {got} MP");
                    continue;
                }
                if (got >= v * 75 / 100 && got <= Math.Min(254, v * 115 / 100)) mpIn++; else mpOut++;
            }
            Rule(mpIn > 10 && mpOut == 0, $"spell MP 75-115% of BNW's ({mpIn} in, {mpOut} out)");
            // who may equip what: BNW's locks
            HashSet<int> Jobs(int armor)
            {
                var g = mm.GetData<JobGroup>(mm.GetData<Armor>(armor)?.EquipJobGroupId ?? 0);
                var set = new HashSet<int>();
                if (g == null) return set;
                for (int j = 1; j <= 14; j++)
                    if ((int)(typeof(JobGroup).GetProperty($"Job{j}Accept")?.GetValue(g) ?? 0) == 1) set.Add(j);
                return set;
            }
            HashSet<int> Holders(int command)
            {
                var set = new HashSet<int>();
                for (int c = 1; c <= 14; c++)
                {
                    var cs = mm.GetData<CharacterStatus>(c);
                    if (cs != null && new[] { cs.CommandId1, cs.CommandId2, cs.CommandId3, cs.CommandId4, cs.CommandId5, cs.CommandId6 }.Contains(command)) set.Add(c);
                }
                return set;
            }
            string S(HashSet<int> x) => string.Join(",", x.OrderBy(v => v));
            foreach (var (armor, cmd, what) in new[] { (110, 10, "Thief Glove"), (117, 20, "Heiji's Coin") })
            {
                var want = Holders(cmd);
                want.Add(13);
                Rule(S(Jobs(armor)) == S(want), $"{what} = the seed's command {cmd} holders and Gogo ({S(Jobs(armor))} vs {S(want)})");
            }
            Rule(S(Jobs(94)) == "5,11,13", $"Dragoon Seal = BNW's Edgar, Mog, Gogo ({S(Jobs(94))})");
            var shields = Enumerable.Range(5, 15).Where(a => Jobs(a).Overlaps(new[] { 3, 6 })).ToList();
            Rule(shields.Count == 0, $"no shield for Cyan or Sabin ({string.Join(",", shields)})");
        }

        // -bnw's monster flags (WC 0.6.55, tools/wc_bnw_random.py), with the test's flags (moogle cup's -bnu -escr 100
        // -stra -saw, the batch's -ssd 30 -scan -rnc): the seed's loot, escapes, undead bits and Nightshade's Rage are
        // the live ones; BNW's undead bosses aren't; no monster reads as unscannable; the generator says what it did
        static void BnwMonsters()
        {
            var s = WcSeeds.Active;
            var mm = MasterManager.Instance;
            var flags = s?.Flags.Split(' ') ?? Array.Empty<string>();
            if (s == null) return;
            string Pascal(string c) => string.Concat(c.Split('_').Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1)));
            // every row of the seed's table: the live value of each column
            void Live(string table, Func<int, object> get, params string[] cols)
            {
                var csv = Path.Combine(s.Dir, PrKit.LiveData.MasterDir, table + ".csv");
                var lines = File.Exists(csv) ? File.ReadAllLines(csv) : Array.Empty<string>();
                if (lines.Length == 0) { Rule(false, $"the seed has no {table}.csv"); return; }
                var header = lines[0].Split(',');
                int rows = 0, bad = 0;
                foreach (var line in lines.Skip(1))
                {
                    var c = line.Split(',');
                    if (!int.TryParse(c[0], out int id)) continue;
                    var o = get(id);
                    if (o == null) { bad++; continue; }
                    rows++;
                    foreach (var col in cols)
                    {
                        int ci = Array.IndexOf(header, col);
                        var v = o.GetType().GetProperty(Pascal(col))?.GetValue(o)?.ToString();
                        if (ci < 0 || ci >= c.Length || v != c[ci])
                        {
                            if (bad++ < 3) Plugin.L.LogInfo($"[wc test]   {table} {id}.{col}: live {v}, seed {(ci >= 0 && ci < c.Length ? c[ci] : "?")}");
                        }
                    }
                }
                Rule(rows > 0 && bad == 0, $"{table} {string.Join("/", cols)}: {rows} rows live as the seed's ({bad} differ)");
            }
            Live("monster", id => mm.GetData<Monster>(id), "steal_content_id1", "steal_content_id2", "drop_rate",
                 "drop_content_id1", "drop_content_id2", "species", "monster_flag_group_id");
            Live("monster_party", id => mm.GetData<MonsterParty>(id), "not_escape");
            Live("ability_random_group", id => mm.GetData<AbilityRandomGroup>(id), "group_id", "ability_id");
            // what the generator did (wc_seed.json bnw_random)
            var info = File.ReadAllText(Path.Combine(s.Dir, "wc_seed.json"));
            foreach (var (flag, said) in new[] { ("-ssd", "steals shuffled"), ("-ssd", "drops shuffled"), ("-escr", "escapes: -escr"),
                                                 ("-bnu", "bosses not undead"), ("-rnc", "Nightshade's Rage:"), ("-stra", "Runic/Bushido: every weapon") })
                if (flags.Contains(flag)) Rule(info.Contains(said), $"{flag}: the generator says \"{said}\"");
            // -bnu: the bosses BNW makes undead (SNES 36 Dullahan's slot ... 359) aren't, in battle's terms (flag 2) too
            if (flags.Contains("-bnu"))
            {
                var still = new[] { 37, 285, 286, 293, 295, 329, 338, 353, 355, 360 }.Where(id =>
                {
                    var m = mm.GetData<Monster>(id);
                    return m == null || (m.Species & 1) != 0 || Last.Systems.MonsterFlagGroupUtility.IsMatcthingFlag(m.MonsterFlagGroupId, 2);
                }).ToList();
                Rule(still.Count == 0, $"-bnu: BNW's undead bosses aren't ({string.Join(",", still)} still are)");
            }
            // -rnc: Nightshade (monster 52) rages with its special (BNW's Spore Pod, 427), not Charm (343)
            if (flags.Contains("-rnc"))
            {
                int g = mm.GetData<Monster>(52)?.RageAbilityRandomGroupId ?? -1;
                var abilities = new List<int>();
                foreach (var kv in mm.GetList<AbilityRandomGroup>())
                    if (kv.Value != null && kv.Value.GroupId == g) abilities.Add(kv.Value.AbilityId);
                Rule(abilities.Contains(427) && !abilities.Contains(343), $"-rnc: Nightshade's Rage {string.Join(",", abilities)}");
            }
            // -scan: the can't-scan flag (1) reads no, on BNW's rules too
            if (flags.Contains("-scan"))
                Rule(!Last.Systems.MonsterFlagGroupUtility.IsMatcthingFlag(1, 1), "-scan: can't-scan reads no");
        }

        // the Runic / Bushido weapons (wc_seed.json command_weapons): BNW's, every weapon with -stra; the game's lists hold them
        static void BnwWeapons()
        {
            var s = WcSeeds.Active;
            if (s == null) return;
            WcItems.Apply();
            var pm = Serial.ProviderManager.Instance;
            var lists = new Dictionary<string, Il2CppSystem.Collections.Generic.List<int>>
            {
                ["runic"] = pm?.BlockMagicSwordProvider?.serialData?.TryCast<Serial.FF6.Management.BlockMagicSwordData>()?.ValidWeaponContentId,
                ["bushido"] = pm?.KillingSwordProvider?.serialData?.TryCast<Serial.FF6.Management.KillingSwordData>()?.ValidWeaponContentId,
            };
            var bnw = BraveNewWorld.Rules.BnwData.Load(WcBnwRules.DataPath).CommandWeapons;
            bool all = s.Flags.Split(' ').Contains("-stra");
            foreach (var kv in lists)
            {
                var live = kv.Value == null ? new List<int>() : Enumerable.Range(0, kv.Value.Count).Select(i => kv.Value[i]).OrderBy(x => x).ToList();
                s.CommandWeapons.TryGetValue(kv.Key, out var seed);
                var want = (seed ?? Array.Empty<int>()).OrderBy(x => x).ToList();
                bool shape = all ? want.Count > 80 : bnw.TryGetValue(kv.Key, out var b) && want.SequenceEqual(b.Bnw.OrderBy(x => x));
                Rule(shape && live.SequenceEqual(want), $"{kv.Key} weapons: live {live.Count}, the seed's {want.Count} ({(all ? "-stra: every weapon" : "BNW's")}); {WcItems.LastWeapons}");
            }
        }

        // -bnw: the final tower's first tier (the seed's party with BNW's statue parts 344 and 345; the PR's 472), and a
        // part that dies leaves BNW's tower picture (BnwMonsterImages.Track/Erase: BNW's picture in place of the battle
        // background BG_FF6_50, PrKit BattleBackdrop)
        static List<(float, Func<bool>)> Plan_bnw_tower(string name)
        {
            int towerParty = 0;
            return new List<(float, Func<bool>)>
            {
                (0f, (Func<bool>)(() =>
                {
                    Check(WcBnwRules.On, "bnw_tower: BNW's rules on");
                    foreach (var kv in MasterManager.Instance.GetList<MonsterParty>())
                    {
                        var mp = kv.Value;
                        if (mp == null) continue;
                        var ms = new[] { mp.Monster1, mp.Monster2, mp.Monster3, mp.Monster4, mp.Monster5, mp.Monster6, mp.Monster7, mp.Monster8, mp.Monster9 };
                        if (ms.Contains(344) && ms.Contains(345)) { towerParty = mp.Id; break; }
                    }
                    Check(towerParty > 0, $"bnw_tower: the tower's first tier is party {towerParty}");
                    if (towerParty > 0) WcBattles.Queue(towerParty);
                    return true;
                })),
                (14f, (Func<bool>)(() =>
                {
                    var b = BattlePlugManager.Instance();
                    bool inBattle = b != null && b.IsBattle();
                    Check(inBattle, $"bnw_tower: the tower's first tier (party {towerParty}) started");
                    if (!inBattle) return true;
                    var units = b.GetEnemyUnits().ToArray();
                    Plugin.L.LogInfo($"[wc test] bnw_tower: monsters [{string.Join(",", units.Select(u => $"{u?.GetMonster()?.Id ?? 0}:{u?.BattleUnitDataInfo?.Parameter?.CurrentHP}"))}]; {BnwImages.TowerNote}");
                    var shown = BnwImages.TowerShown;
                    var (n0, of0) = BnwImages.TowerPartPixels(shown);
                    Check(shown != null && of0 > 0 && n0 == of0,
                          $"bnw_tower: BNW's tower is the battle's background ({(shown == null ? "not shown" : $"{shown.width}x{shown.height}")}, part 344 pixels {n0}/{of0})");
                    var part = units.FirstOrDefault(u => u?.GetMonster()?.Id == 344);
                    Check(part != null, "bnw_tower: tower part 344 in the battle");
                    var p = part?.BattleUnitDataInfo?.Parameter;
                    if (p != null)
                    {
                        p.CurrentHP = 0;
                        try { b.BattleConditionController?.InterruptAddCondition(part, Last.Defaine.ConditionType.UnableFight); }
                        catch (Exception e) { Plugin.L.LogWarning($"[wc test] bnw_tower: part 344 down: {e.Message}"); }
                    }
                    return true;
                })),
                (30f, (Func<bool>)(() =>
                {
                    // what the battle loaded for the tower (names / sizes; the cache's keys for group 147)
                    var tex = Resources.FindObjectsOfTypeAll<Texture2D>().Where(t => t != null && (t.name.Contains("147") || (t.width >= 200 && t.height >= 400 && t.height <= 1100)))
                                       .Take(12).Select(t => $"'{t.name}' {t.width}x{t.height} r{t.isReadable}");
                    var spr = Resources.FindObjectsOfTypeAll<Sprite>().Where(s => s != null && s.name.Contains("147")).Take(8)
                                       .Select(s => $"'{s.name}' {s.rect.width}x{s.rect.height} tex '{s.texture?.name}' {s.texture?.width}x{s.texture?.height}");
                    var keys = new List<string>();
                    var dic = ResourceManager.Instance?.completeAssetDic;
                    if (dic != null) foreach (var k in dic.Keys) if (k.Contains("147") || k.ToLowerInvariant().Contains("bg_ff6_50")) keys.Add(k);
                    Plugin.L.LogInfo($"[wc test] bnw_tower: textures [{string.Join("; ", tex)}]; sprites [{string.Join("; ", spr)}]; cache [{string.Join("; ", keys.Take(12))}]");
                    var note = BnwImages.TowerNote ?? "";
                    Plugin.L.LogInfo($"[wc test] bnw_tower: {note}");
                    Check(note.StartsWith("erased monster 344"), $"bnw_tower: part 344 left the tower picture ({note})");
                    var (n1, of1) = BnwImages.TowerPartPixels(BnwImages.TowerShown);
                    Check(of1 > 0 && n1 < of1 / 2, $"bnw_tower: part 344's pixels gone from the shown picture ({n1}/{of1} left)");
                    BraveNewWorld.PR.TestKitHotkey.WinBattle();
                    return true;
                })),
            };
        }
    }
}
