// The flashes check (2026-12-09, a player's report: "the game has issues with flashing"): WC's -frw / -frm
// through the kit's flash limiter (PrKit/FlashLimiter.cs). One battle; the party on auto-battle casts the
// spells WC's -frw list names (Thundaga, Firaga, Blizzaga, Ultima, Confuse, Dispel, Force Field, Rippler,
// Reverse Polarity) and a few more, Ultima and Force Field first (the Pixel Remaster's white-outs: a screen fill
// layer, 92% white pictures), three rounds: the seed's own level (-frw in the batch's flags), then Off, then
// Most. Each round takes a small picture every 5 frames and scores the share of near-white pixels in the battle
// window (as pr/tools/flash_scan.py does): with the flashes kept the screen whites out, with them removed it
// doesn't. The brightest picture of each round is kept (<game>/flashtest/flashes_<round>_brightest.png).
using System;
using System.Collections.Generic;
using System.Linq;
using Last.Battle;
using Last.Data.Master;
using UnityEngine;
using Level = PrKit.FlashLimiter.Level;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static readonly int[] FlashSpells = { 60, 155, 51, 49, 50, 70, 84, 159, 338, 55, 61, 59 };
        static int flashForce = -1;   // the next forced spell's index in FlashSpells (-1: no forcing)
        static string flashCast = "";
        static bool flashHooked;
        static int flashOnly;   // > 0: every forced act casts this ability (flashes_scan)

        public static void FlashAct_Prefix(BattleActData battleActData)
        {
            try
            {
                if (flashForce < 0 || battleActData?.AttackUnitData?.TryCast<BattlePlayerData>() == null) return;
                int id = flashOnly > 0 ? flashOnly : FlashSpells[flashForce % FlashSpells.Length];
                flashForce++;
                var ab = MasterManager.Instance.GetData<Ability>(id);
                var magic = MasterManager.Instance.GetData<Command>(7);
                if (ab == null || magic == null) return;
                battleActData.Command = magic;
                if (battleActData.abilityList == null) battleActData.abilityList = new Il2CppSystem.Collections.Generic.List<Ability>();
                battleActData.abilityList.Clear();
                battleActData.abilityList.Add(ab);
                flashCast = "ability " + id;
                Plugin.L.LogInfo($"[wc test] flashes: a party act made {flashCast}");
            }
            catch (Exception e) { Plugin.L.LogWarning("[wc test] flashes act: " + e.Message); }
        }

        // a small picture of the screen -> (mean luminance 0-255, share of near-white pixels) of its top 75%
        static (float Mean, float White) ScreenLight(string path)
        {
            var shot = typeof(PrKit.Harness).GetMethod("Shot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            shot?.Invoke(null, new object[] { new[] { path, "320" } });
            if (!System.IO.File.Exists(path)) return (-1, -1);
            var tex = new Texture2D(2, 2);
            try
            {
                if (!ImageConversion.LoadImage(tex, System.IO.File.ReadAllBytes(path))) return (-1, -1);
                var px = tex.GetPixels32();
                int w = tex.width, h = tex.height, top = h / 4;   // rows from the bottom: skip the bottom quarter (menus)
                double sum = 0;
                int n = 0, white = 0;
                for (int y = top; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var c = px[y * w + x];
                        double l = 0.299 * c.r + 0.587 * c.g + 0.114 * c.b;
                        sum += l;
                        n++;
                        if (l >= 220) white++;
                    }
                return n == 0 ? (-1, -1) : ((float)(sum / n), (float)white / n);
            }
            finally { UnityEngine.Object.Destroy(tex); }
        }

        static float BackgroundLight()
        {
            var bg = UnityEngine.Object.FindObjectOfType<BattleBackgroundController>();
            var m = bg?.GetMaterial();
            if (m == null) return -1;
            float light = 0;
            if (m.HasProperty("_TintColor") && m.HasProperty("_TintColorWeight") && m.HasProperty("_IsAddition") && m.GetInt("_IsAddition") == 1)
            {
                var c = m.GetColor("_TintColor");
                light = m.GetFloat("_TintColorWeight") * Math.Max(c.r, Math.Max(c.g, c.b));
            }
            if (m.HasProperty("_NegaposiWeight")) light = Math.Max(light, m.GetFloat("_NegaposiWeight"));
            return light;
        }

        static List<(float, Func<bool>)> Plan_flashes(string name)
        {
            var rounds = new (Level? Level, string Name)[] { (null, "seed"), (Level.Off, "off"), (Level.Most, "most") };
            var results = new List<(string Name, Level Level, int Seen, int Removed, float Light, int Layers, int LayersHidden, float White, float Mean)>();
            int round = -1, seen0 = 0, removed0 = 0, layers0 = 0, layersHidden0 = 0, frame = 0;
            float light = 0, white = 0, mean = 0;
            string dir = System.IO.Path.Combine(BepInEx.Paths.GameRootPath, "flashtest");
            string probe = System.IO.Path.Combine(dir, "probe.png");
            void Hold()
            {
                var b = BattlePlugManager.Instance();
                if (b == null || !b.IsBattle()) return;
                foreach (var u in b.GetPlayerUnits())
                {
                    var p = u?.BattleUnitDataInfo?.Parameter;
                    if (p == null) continue;
                    if (p.BaseMaxHp < 9999) p.BaseMaxHp = 9999;
                    p.CurrentHP = 9999;
                    if (p.BaseMaxMp < 999) p.BaseMaxMp = 999;
                    p.CurrentMP = 999;
                }
                foreach (var e in b.GetEnemyUnits())
                {
                    var p = e?.BattleUnitDataInfo?.Parameter;
                    if (p == null) continue;
                    if (p.BaseMaxHp < 60000) p.BaseMaxHp = 60000;
                    p.CurrentHP = 60000;
                }
                float l = BackgroundLight();
                if (l > light) light = l;
                if (++frame % 5 != 0 || flashCast == "") return;
                try
                {
                    var (m, wh) = ScreenLight(probe);
                    if (m > mean) mean = m;
                    if (wh > white)
                    {
                        if (wh >= 0.3f) Plugin.L.LogInfo($"[wc test] flashes: {flashCast}: picture {wh:0%} white; hidden layers drawing: {PrKit.FlashLimiter.HiddenDrawing()}");
                        white = wh;
                        System.IO.File.Copy(probe, System.IO.Path.Combine(dir, $"flashes_{rounds[round].Name}_brightest.png"), true);
                    }
                }
                catch (Exception e) { Plugin.L.LogWarning("[wc test] flashes picture: " + e.Message); }
            }
            void EndRound()
            {
                var r = rounds[round];
                int ly = PrKit.FlashLimiter.LayerSeen - layers0, lh = PrKit.FlashLimiter.LayerRemoved - layersHidden0;
                results.Add((r.Name, PrKit.FlashLimiter.Current(), PrKit.FlashLimiter.Seen - seen0, PrKit.FlashLimiter.Removed - removed0, light, ly, lh, white, mean));
                Plugin.L.LogInfo($"[wc test] flashes round {r.Name}: level {PrKit.FlashLimiter.Current()}, background flashes {PrKit.FlashLimiter.Removed - removed0} of " +
                                 $"{PrKit.FlashLimiter.Seen - seen0} removed (brightest background {light:0.00}), screen fills and bursts {lh} of {ly} hidden, " +
                                 $"whitest picture {white:0%} white, brightest mean {mean:0}, {flashForce} casts; {PrKit.FlashLimiter.Report()}");
            }
            bool StartRound()
            {
                round++;
                WcItems.FlashTest = rounds[round].Level;
                seen0 = PrKit.FlashLimiter.Seen;
                removed0 = PrKit.FlashLimiter.Removed;
                layers0 = PrKit.FlashLimiter.LayerSeen;
                layersHidden0 = PrKit.FlashLimiter.LayerRemoved;
                light = white = mean = 0;
                flashForce = 0;   // every round from Ultima
                Plugin.L.LogInfo($"[wc test] flashes round {rounds[round].Name}: level {PrKit.FlashLimiter.Current()}");
                return true;
            }
            var steps = new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    if (!flashHooked)
                    {
                        var m = HarmonyLib.AccessTools.Method(typeof(Serial.FF6.Calc.FunctionProvider), "CreateActFunction");
                        Check(m != null, "flashes: FunctionProvider.CreateActFunction");
                        if (m != null) new HarmonyLib.Harmony(Plugin.Guid + ".flashtest").Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(WcTest), nameof(FlashAct_Prefix)));
                        flashHooked = true;
                    }
                    System.IO.Directory.CreateDirectory(dir);
                    PrKit.FlashLimiter.OnFlash = what => Plugin.L.LogInfo($"[wc test] flashes: {flashCast}: {what}");
                    WcBattles.Queue(7);
                    return true;
                }),
                (8, () =>
                {
                    var battle = BattlePlugManager.Instance();
                    var cfg = Last.Management.UserDataManager.Instance()?.Config;
                    Check(battle != null && battle.IsBattle(), "flashes: in battle");
                    if (battle == null || !battle.IsBattle()) return false;
                    if (cfg != null) cfg.BattleModeIndex = 0;   // Active (a headless Wait battle stands still)
                    Last.UI.BattleUIManager.Instance?.SetIsAuto(true);
                    recorder = Hold;
                    flashForce = 0;
                    Check(PrKit.FlashLimiter.Current() == Level.Worst, $"flashes: the seed's -frw gives Worst ({PrKit.FlashLimiter.Current()})");
                    return StartRound();
                }),
            };
            for (int i = 0; i < rounds.Length; i++)
            {
                bool last = i == rounds.Length - 1;
                steps.Add((45, () =>
                {
                    EndRound();
                    if (!last) return StartRound();
                    recorder = null;
                    flashForce = -1;
                    WcItems.FlashTest = null;
                    PrKit.FlashLimiter.OnFlash = null;
                    var seed = results[0];
                    var off = results[1];
                    var most = results[2];
                    Check(off.Layers > 0 && off.LayersHidden == 0 && off.Removed == 0 && off.White >= 0.5f,
                          $"flashes: Off keeps the flashes (screen fills {off.LayersHidden} of {off.Layers} hidden, background {off.Removed} of {off.Seen}; whitest picture {off.White:0%})");
                    Check(seed.LayersHidden > 0 && seed.White < 0.3f,
                          $"flashes: -frw removes the white-outs (screen fills {seed.LayersHidden} of {seed.Layers} hidden; whitest picture {seed.White:0%} vs {off.White:0%} with flashes kept)");
                    Check(most.LayersHidden == most.Layers && most.Layers > 0 && most.Removed == most.Seen && most.White < 0.3f,
                          $"flashes: -frm removes the white-outs and every background flash (fills {most.LayersHidden} of {most.Layers}, background {most.Removed} of {most.Seen}; whitest picture {most.White:0%})");
                    Check(seed.Seen > 0 && off.Seen > 0, $"flashes: the spells ran background reactions ({seed.Seen}, {off.Seen})");
                    Plugin.L.LogInfo("[wc test] flashes: " + PrKit.FlashLimiter.Report());
                    return false;
                }));
            }
            return steps;
        }
    }
}
