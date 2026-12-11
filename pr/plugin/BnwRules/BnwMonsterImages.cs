using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Last.Battle;
using Last.Management;
using PrKit;
using UnityEngine;

namespace BraveNewWorld.PR
{
    // BNW's monster images (recolors, Kaiser) and their bestiary thumbnails, made once from the player's own game into
    // BNW's Magicite folder (the kit's PrKit/MonsterImages.cs; recipe: bnw_data.json "monster_images", from
    // tools/port_sprites.py). Called from Plugin.Load, before Magicite scans its folder on its first Update, so the
    // images load on the same start. Each later start only checks the marker. The final battle's tower is a battle
    // background picture instead (no file: made in memory when its battle shows; Track).
    // A host (BnwHost.Options.ImageDir) gets them in its own Magicite folder: the new pictures sit there unused until
    // its seed's monster rows name them; an image that replaces the game's own switches with BNW's rules
    // (SetActive -> Switch; PrKit MonsterImages.Switch), and the tower shows only while they're on, so a game without
    // them keeps the PR's pictures.
    static class BnwMonsterImages
    {
        static MonsterImageRecipe recipe;
        static string modDir, switchDir;
        static bool shown;     // the host's replacing images are BNW's now
        internal static bool Made;   // the pictures are there (BNW's own install or a host's)
        internal static string LastSwitch = "";   // tests

        public static void Ensure(string dataPath, string dir = null, string switchTo = null)
        {
            RegisterHarness();
            var sw = Stopwatch.StartNew();
            try
            {
                recipe = MonsterImageRecipe.FromJson(File.ReadAllText(dataPath), "monster_images");
                if (recipe == null) return;
                tower = recipe.Images.FirstOrDefault(i => i.Parts != null && i.Parts.Count > 0);
                modDir = dir ?? MagiciteDir.FolderPath("BraveNewWorld");
                switchDir = switchTo;
                var line = MonsterImages.Ensure(BepInEx.Paths.GameRootPath, modDir, recipe,
                    w => Plugin.L.LogWarning("[bnw] " + w), switchDir: switchDir);
                Made = true;
                if (switchDir != null)
                {
                    shown = true;   // whatever the last game left in the folder: the game's own until the host turns them on
                    Switch(false);
                }
                Plugin.L.LogInfo($"[bnw] {line} ({sw.ElapsedMilliseconds} ms)");
            }
            catch (Exception e)
            {
                Plugin.L.LogError("[bnw] monster images not made: " + e.Message);
            }
        }

        // a host: BNW's pictures that replace the game's own (the tower) on or off, the game's cached copies dropped
        public static void Switch(bool on)
        {
            if (switchDir == null || recipe == null || shown == on) return;
            shown = on;
            try
            {
                var keys = MonsterImages.Switch(modDir, switchDir, recipe, on);
                int dropped = Evict(keys);
                LastSwitch = $"{(on ? "BNW's" : "the game's")} pictures: {keys.Count} files swapped ({string.Join(",", keys)}), {dropped} cached assets dropped";
                if (keys.Count > 0) Plugin.L.LogInfo("[bnw] " + LastSwitch);
            }
            catch (Exception e)
            {
                LastSwitch = "error: " + e.Message;
                Plugin.L.LogWarning("[bnw] monster pictures not switched: " + e.Message);
            }
        }

        // ResourceManager keeps an asset it loaded: drop the swapped keys so the next load reads the new file
        static int Evict(List<string> keys)
        {
            if (keys.Count == 0) return 0;
            var dic = ResourceManager.Instance?.completeAssetDic;
            if (dic == null) return 0;
            var set = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
            var drop = new List<string>();
            foreach (var key in dic.Keys)
                if (set.Contains(key.Replace('\\', '/').Split('/').Last())) drop.Add(key);
            foreach (var key in drop) dic.Remove(key);
            return drop.Count;
        }

        // The final battle's tower: the PR draws it in the final battle's background, BG_FF6_50 (the battle prefab's
        // sprite; no Magicite file reaches it), so the recipe's tower is a "background" image: made from the player's
        // game when that background shows and put in its place (PrKit BattleBackdrop). BNW's statue parts are sprites
        // that vanish when they die; the PR paints the statue as one picture, so when a part monster dies its pixels go
        // back to the picture under it (the image without its parts: MonsterImages.BuildBase) in the shown copy; each
        // battle starts from the whole picture again. A host shows it only while BNW's rules are on (Switch).
        static MonsterImage tower;
        static BattleBackdrop backdrop;
        static Dictionary<int, byte[]> partLayers;
        static byte[] towerBase, towerFull;
        static readonly HashSet<int> seen = new HashSet<int>(), erased = new HashSet<int>();
        static readonly Dictionary<string, Dictionary<string, BundleTexture>> bundles =
            new Dictionary<string, Dictionary<string, BundleTexture>>(StringComparer.OrdinalIgnoreCase);
        static bool inBattle;
        static int ticks;
        static string towerNote = "no tower in this data";

        static bool TowerOn => switchDir == null || shown;

        // every frame (cheap outside the final battle: one look at each battle's background)
        public static void Track()
        {
            if (tower == null || !Made) return;
            try
            {
                var battle = BattlePlugManager.Instance();
                if (battle == null || !battle.IsBattle())
                {
                    if (inBattle) EndBattle();
                    return;
                }
                inBattle = true;
                if (tower.Background)
                {
                    backdrop ??= new BattleBackdrop(tower.Key);
                    if (!TowerOn)
                    {
                        if (backdrop.Texture != null) { backdrop.Restore(); towerNote = "BNW's rules off: the game's tower"; }
                        return;
                    }
                    if (!backdrop.Decided && backdrop.Show(Picture))
                        Plugin.L.LogInfo("[bnw] tower: " + backdrop.Note);
                    if (!backdrop.Showing) return;
                }
                if (++ticks % 10 != 0) return;
                partLayers ??= tower.Parts.ToDictionary(p => p.Monster, p => MonsterImages.PartLayer(tower, p));
                var present = new HashSet<int>();
                foreach (var u in battle.GetEnemyUnits())
                {
                    int id = u?.GetMonster()?.Id ?? 0;
                    if (!partLayers.ContainsKey(id)) continue;
                    if ((u.BattleUnitDataInfo?.Parameter?.CurrentHP ?? 0) > 0) { present.Add(id); seen.Add(id); }
                }
                foreach (var id in seen.Where(i => !present.Contains(i) && !erased.Contains(i)).ToList())
                    if (Erase(id)) erased.Add(id);
            }
            catch (Exception e)
            {
                tower = null;
                backdrop?.Restore();
                Plugin.L.LogWarning("[bnw] tower: off after an error: " + e.Message);
            }
        }

        // BNW's tower over the player's own background picture (built once, kept for the next tiers' battles)
        static byte[] Picture(int w, int h)
        {
            if (w != tower.W || h != tower.H) { towerNote = $"the game's {tower.Key} is {w}x{h}, BNW's tower is {tower.W}x{tower.H}"; return null; }
            if (towerFull == null)
            {
                var sw = Stopwatch.StartNew();
                towerFull = MonsterImages.Build(BepInEx.Paths.GameRootPath, tower, bundles, w2 => Plugin.L.LogWarning("[bnw] tower: " + w2));
                if (towerFull == null) { towerNote = "tower picture not made (see the warning)"; return null; }
                Plugin.L.LogInfo($"[bnw] tower: picture made from this game's {tower.From} ({sw.ElapsedMilliseconds} ms)");
            }
            towerNote = "no part erased";
            return towerFull;
        }

        // How many of the tower's first part's pixels a texture shows (BNW's tower: all of them; the PR's: few);
        // Matched -1: not readable. Also the tests' check that a game shows BNW's tower or the PR's.
        internal static (int Matched, int Of) TowerPartPixels(Texture2D t)
        {
            if (tower == null || t == null || !t.isReadable || t.width != tower.W || t.height != tower.H) return (-1, 0);
            partLayers ??= tower.Parts.ToDictionary(p => p.Monster, p => MonsterImages.PartLayer(tower, p));
            var layer = partLayers.Values.First();
            var px = t.GetPixels32();
            int n = 0, of = 0;
            for (int k = 0; k < layer.Length; k += 4)
            {
                if (layer[k + 3] == 0) continue;
                of++;
                int y = k / 4 / tower.W, x = k / 4 % tower.W;
                var c = px[(tower.H - 1 - y) * tower.W + x];
                if (c.r == layer[k] && c.g == layer[k + 1] && c.b == layer[k + 2]) n++;
            }
            return (n, of);
        }

        internal static MonsterImage Tower => tower;
        internal static string TowerNote => towerNote;
        internal static Texture2D TowerShown => backdrop != null && backdrop.Showing ? backdrop.Texture : null;   // tests
        internal static bool TowerEnabled => tower != null && Made && TowerOn;                                    // tests

        // false: not done yet, Track tries again
        static bool Erase(int monster)
        {
            if (backdrop == null || !backdrop.Showing) return false;
            towerBase ??= MonsterImages.BuildBase(BepInEx.Paths.GameRootPath, tower, bundles, w => Plugin.L.LogWarning("[bnw] tower: " + w));
            if (towerBase == null) { towerNote = "no base picture"; return true; }
            int W = tower.W, H = tower.H, n = 0;
            var layer = partLayers[monster];
            var patch = new byte[W * H * 4];
            for (int k = 0; k < layer.Length; k += 4)
            {
                if (layer[k + 3] == 0) continue;
                // the base, or a part still standing that covers this pixel too
                var src = towerBase;
                foreach (var (id, other) in partLayers)
                    if (id != monster && !erased.Contains(id) && other[k + 3] != 0) { src = other; break; }
                patch[k] = src[k]; patch[k + 1] = src[k + 1]; patch[k + 2] = src[k + 2]; patch[k + 3] = 255;
                n++;
            }
            backdrop.Paint(patch, 0, 0, W, H);
            towerNote = $"erased monster {monster} ({n} pixels); erased so far: {string.Join(",", erased.Append(monster))}";
            Plugin.L.LogInfo("[bnw] tower: " + towerNote);
            return true;
        }

        static void EndBattle()
        {
            inBattle = false;
            if (backdrop?.Texture != null) Plugin.L.LogInfo("[bnw] tower: the game's background back after the battle");
            backdrop?.Restore();
            seen.Clear();
            erased.Clear();
            towerNote = "no part erased";
        }

        // Harness (tools/game_harness.py): load an asset the way the game does, to check that what
        // Magicite serves (new keys, new groups) reaches the game.
        //   resload <group> <key>       ResourceManager.RequestLoadAssetBundle<Sprite>, then the sprite
        //   resload book <id>           a bestiary entry (picture_book id): the monster image and the
        //                               habitat thumbnail names the bestiary makes, both loaded
        static string group1, key1, group2, key2, label;

        static void RegisterHarness()
        {
            Harness.Register("resload", ResLoad,
                "resload <group> <key> | resload book <picture_book id>: load a sprite as the game does and report it");
            Harness.Register("tower", _ => tower == null ? "no tower in this data"
                    : $"tower {tower.Key}: parts seen [{string.Join(",", seen)}], erased [{string.Join(",", erased)}]; {towerNote}; " +
                      $"backdrop: {backdrop?.Note ?? "none yet"}, showing {backdrop?.Showing ?? false}",
                "tower: the final battle tower's statue parts seen and erased (BNW's parts vanish when they die)");
        }

        static string ResLoad(string[] a, int tick)
        {
            var rm = ResourceManager.Instance;
            if (rm == null) return "error: no ResourceManager";
            if (tick == 0)
            {
                group2 = key2 = null;
                if (a.Length >= 2 && a[0] == "book" && int.TryParse(a[1], out var id))
                {
                    var pb = Master.Get<Last.Data.Master.PictureBook>(id);
                    if (pb == null) return $"error: no picture_book {id}";
                    var md = new Last.OutGame.Library.MonsterData(pb);
                    string g = "", n = "", tg = "";
                    Last.OutGame.Library.LibraryResourceLoader.CreateMonsterAssetName(md, ref g, ref n);
                    Last.OutGame.Library.LibraryResourceLoader.CreateThumbnailGroupName(md, ref tg);
                    group1 = g; key1 = n; group2 = tg; key2 = "Thumbnail";
                    label = $"book {id} (monster {pb.MonsterId})";
                }
                else if (a.Length >= 2)
                {
                    group1 = a[0]; key1 = a[1];
                    label = $"{group1} {key1}";
                }
                else return "error: resload <group> <key> | resload book <id>";
                rm.RequestLoadAssetBundle<Sprite>(group1, key1, false);
                if (group2 != null) rm.RequestLoadAssetBundle<Sprite>(group2, key2, false);
                return null;
            }
            bool done1 = rm.CheckLoadAssetCompleted(group1, key1);
            bool done2 = group2 == null || rm.CheckLoadAssetCompleted(group2, key2);
            if (!(done1 && done2) && tick < 600) return null;
            return $"{label}: {Describe(rm, group1, key1, done1)}" + (group2 != null ? $"; {Describe(rm, group2, key2, done2)}" : "");
        }

        static string Describe(ResourceManager rm, string group, string key, bool done)
        {
            if (!done) return $"{group}/{key} not loaded";
            var sp = rm.GetAssetData<Sprite>(group, key);
            if (sp == null) return $"{group}/{key} loaded, no sprite";
            var tex = sp.texture;
            return $"{group}/{key} = sprite {sp.name} {sp.rect.width}x{sp.rect.height} (texture {tex?.name} {tex?.width}x{tex?.height})";
        }
    }
}
