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
                    Check(WcBnwRules.Installed, $"bnw_rules: BNW's rules installed ({WcBnwRules.Error})");
                    Check(WcBnwRules.HasFlag(WcSeeds.Active?.Flags), $"bnw_rules: the seed has -bnw ({WcSeeds.Active?.Flags})");
                    Check(WcBnwRules.On, "bnw_rules: BNW's rules on");
                    var fire = MasterManager.Instance.GetData<Ability>(32);
                    Check(fire != null && fire.UseValue == 18 && fire.StandardValue == 25,
                          $"bnw_rules: Fire = BNW's ({fire?.UseValue} MP, power {fire?.StandardValue})");
                    Check(SnesAtbRules.NormalK == BraveNewWorld.Rules.BnwAtb.NormalK,
                          $"bnw_rules: ATB K = BNW's ({SnesAtbRules.NormalK} vs {BraveNewWorld.Rules.BnwAtb.NormalK})");
                    var ai = SnesAiHost.Mod;
                    Check(ai != null && ai.GetType().FullName.Contains("BnwEnemyAi"), $"bnw_rules: enemy AI = BNW's ({ai?.GetType().FullName})");
                    // pictures: made, the seed's rows name them
                    Check(BnwImages.Made, "bnw_rules: BNW's monster pictures made in WC's Magicite folder");
                    var mon = MasterManager.Instance.GetData<Monster>(8);
                    var asset = MasterManager.Instance.GetData<MonsterAsset>(2007);
                    Check(mon?.MonsterAssetId == 2007, $"bnw_rules: Retainer's picture = BNW's (monster_asset {mon?.MonsterAssetId})");
                    Check(asset != null && asset.GroupName == RetGroup && asset.AssetName == "b007",
                          $"bnw_rules: monster_asset 2007 = {asset?.GroupName}/{asset?.AssetName}");
                    Load(RetGroup, RetKey);
                    return true;
                })),
                (4f, (Func<bool>)(() =>
                {
                    var sp = Loaded(RetGroup, RetKey);
                    Check(sp != null && sp.rect.width == 56 && sp.rect.height == 64,
                          $"bnw_rules: BNW's Retainer picture loads ({(sp == null ? "not loaded" : $"{sp.rect.width}x{sp.rect.height}")})");
                    Check(Tower("with BNW's rules") && BnwImages.Tower?.Background == true, "bnw_rules: the final tower is BNW's (a background picture)");
                    BnwImages.Switch(false);   // a seed without -bnw: the PR's tower
                    return true;
                })),
                (8f, (Func<bool>)(() =>
                {
                    Check(!Tower("switched off"), "bnw_rules: switched off, the final tower is the PR's");
                    BnwImages.Switch(true);
                    return true;
                })),
                (12f, (Func<bool>)(() =>
                {
                    Check(Tower("switched back on"), "bnw_rules: switched back on, BNW's tower again");
                    logAt = Lines();
                    WcBattles.Queue(7);
                    return true;
                })),
                (20f, (Func<bool>)(() =>
                {
                    var b = BattlePlugManager.Instance();
                    Check(b != null && b.IsBattle(), "bnw_rules: in battle");
                    Last.UI.BattleUIManager.Instance?.SetIsAuto(true);
                    return true;
                })),
                (32f, (Func<bool>)(() =>
                {
                    long n = Lines() - logAt;
                    Check(n > 0, $"bnw_rules: BNW's damage log took {n} hits");
                    Plugin.L.LogInfo($"[wc test] bnw_rules: {n} hits logged, AI {SnesAiHost.Mod?.GetType().Name}");
                    return true;
                })),
            };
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
