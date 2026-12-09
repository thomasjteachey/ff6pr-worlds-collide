// The flashes_scan check (2026-12-09, a diagnostic for the flashes check): what makes a Pixel Remaster spell
// flash. Flashes off; the party casts FlashSpells one after another. Logged: every effect reaction as it
// starts (its type, target, colours, the effect object it belongs to) and, once per renderer name, each large
// renderer under a playing effect (size, shader, colour); a small picture every 5 frames
// (flashscan_<n>_<ability>.png in the game folder) for tools that find the bright frames.
using System;
using System.Collections.Generic;
using Last.Battle;
using Last.Battle.Effect;
using UnityEngine;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static bool scanHooked;
        static int scanShots;
        static readonly HashSet<string> scanSeen = new HashSet<string>();

        public static void ScanReaction_Postfix(EffectReaction __instance)
        {
            try
            {
                if (flashForce < 0 || __instance == null) return;
                var ep = __instance.GetEffectProperty();
                string extra = "";
                var sp = ep.shaderProperty;
                switch (__instance.GetIl2CppType().Name)
                {
                    case "EffectReactionAddColor": extra = $" tint peak {PrKit.FlashLimiter.Peak(sp.TintColor):0.00}"; break;
                    case "EffectReactionOverrideColor": extra = $" override {sp.OverrideTargetColor}"; break;
                    case "EffectReactionHollowColor": extra = $" hollow {sp.HollowColor}"; break;
                    case "EffectReactionDamageColor": extra = $" damage {sp.DamageColor1} {sp.DamageColor2} w {sp.DamageWeight}"; break;
                    case "EffectReactionMultiSprite": extra = $" multisprite {ep.multiSpriteProperty.ColorType} {ep.multiSpriteProperty.Color} tex {ep.multiSpriteProperty.Texture?.name}"; break;
                    case "EffectReactionNegativePositive": extra = $" negaposi {ep.backGroundProperty.NegaPosiWeight}"; break;
                    case "EffectReactionMultiplicationColor": extra = $" tint peak {PrKit.FlashLimiter.Peak(sp.TintColor):0.00}"; break;
                }
                Plugin.L.LogInfo($"[wc test] scan {flashCast}: reaction {__instance.GetIl2CppType().Name} on {ep.targetType} delay {ep.delayTime:0.00} play {ep.playTime:0.00}{extra}");
            }
            catch (Exception e) { Plugin.L.LogWarning("[wc test] scan reaction: " + e.Message); }
        }

        static bool scanCams;
        // what the scan runs: all FlashSpells with flashes Off, or (a narrower diagnostic) one spell at a level
        static PrKit.FlashLimiter.Level scanLevel = PrKit.FlashLimiter.Level.Off;
        static int scanOnly = 0;   // e.g. 155 (Force Field) with scanLevel Most: is its fill hidden?
        static string MaterialInfo(Material m)
        {
            if (m == null || m.shader == null) return "-";
            var sb = new System.Text.StringBuilder();
            var sh = m.shader;
            int n = sh.GetPropertyCount();
            for (int i = 0; i < n; i++)
            {
                string pn = sh.GetPropertyName(i);
                var t = sh.GetPropertyType(i);
                if (t == UnityEngine.Rendering.ShaderPropertyType.Color) sb.Append($" {pn}={m.GetColor(pn)}");
                else if (t == UnityEngine.Rendering.ShaderPropertyType.Float || t == UnityEngine.Rendering.ShaderPropertyType.Range) sb.Append($" {pn}={m.GetFloat(pn):0.##}");
                else if (t == UnityEngine.Rendering.ShaderPropertyType.Texture) sb.Append($" {pn}={m.GetTexture(pn)?.name}");
            }
            sb.Append(" kw=" + string.Join(",", m.shaderKeywords));
            return sb.ToString();
        }

        // per picture: the big particle layers drawing at that moment (to match the white frames)
        static void ScanBig(int shotIndex)
        {
            if (!scanCams)
            {
                scanCams = true;
                foreach (var c in Camera.allCameras)
                    Plugin.L.LogInfo($"[wc test] scan camera {c.name} ortho {c.orthographic} size {c.orthographicSize:0.0} aspect {c.aspect:0.00} pos {c.transform.position} mask {c.cullingMask} depth {c.depth}");
            }
            var sb = new System.Text.StringBuilder();
            foreach (var ec in UnityEngine.Object.FindObjectsOfType<EffectController>())
            {
                var root = ec?.EffectObj;
                if (root == null) continue;
                foreach (var r in root.GetComponentsInChildren<ParticleSystemRenderer>())
                {
                    if (r == null || !r.gameObject.activeInHierarchy) continue;
                    var ps = r.GetComponent<ParticleSystem>();
                    if (ps == null || ps.particleCount == 0) continue;
                    var size = r.bounds.size;
                    if (size.x < 150 && size.y < 150) continue;
                    sb.Append($" | {r.name} n{ps.particleCount} b{size.x:0}x{size.y:0} mode {r.renderMode} t {ps.time:0.00} en {r.enabled} vis {r.isVisible} maxsize {r.maxParticleSize:0.00}");
                    string ckey = flashCast + "/comp/" + r.name;
                    if (scanSeen.Add(ckey))
                    {
                        var comps = new List<string>();
                        for (var t = r.transform; t != null; t = t.parent)
                            foreach (var c in t.GetComponents<Component>())
                                comps.Add(t.name + ":" + c.GetIl2CppType().Name);
                        Plugin.L.LogInfo($"[wc test] scan {flashCast}: components of {r.name}: {string.Join(", ", comps)}");
                    }
                    string key = flashCast + "/mat/" + r.name;
                    if (scanSeen.Add(key))
                        Plugin.L.LogInfo($"[wc test] scan {flashCast}: material {r.name} {r.sharedMaterial?.name}:{MaterialInfo(r.sharedMaterial)} startColor {ps.main.startColor.color} sim {ps.main.simulationSpace} pos {r.transform.position} scale {r.transform.lossyScale}");
                }
            }
            if (sb.Length > 0) Plugin.L.LogInfo($"[wc test] scan big {shotIndex:0000} {flashCast}:{sb}");
        }

        static void ScanRenderers()
        {
            foreach (var ec in UnityEngine.Object.FindObjectsOfType<EffectController>())
            {
                var root = ec?.EffectObj;
                if (root == null) continue;
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var size = r.bounds.size;
                    string key = flashCast + "/" + r.name;
                    if (!scanSeen.Add(key)) continue;
                    var m = r.sharedMaterial;
                    string col = m != null && m.HasProperty("_Color") ? m.GetColor("_Color").ToString() : "-";
                    string tint = m != null && m.HasProperty("_TintColor") ? m.GetColor("_TintColor").ToString() : "-";
                    var sr = r.TryCast<SpriteRenderer>();
                    Plugin.L.LogInfo($"[wc test] scan {flashCast}: renderer {root.name}/{r.name} {r.GetIl2CppType().Name} size {size.x:0.0}x{size.y:0.0} " +
                                     $"shader {(m?.shader == null ? "-" : m.shader.name)} color {col} tint {tint}" +
                                     (sr != null ? $" sprite {sr.sprite?.name} srcolor {sr.color}" : ""));
                }
            }
        }

        static List<(float, Func<bool>)> Plan_flashes_scan(string name)
        {
            int frame = 0;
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
                if (++frame % 5 != 0 || flashCast == "") return;
                ScanRenderers();
                try { ScanBig(scanShots); } catch (Exception e) { if (scanShots < 50) Plugin.L.LogWarning("[wc test] scan big: " + e.Message); }
                try
                {
                    var shot = typeof(PrKit.Harness).GetMethod("Shot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    string path = System.IO.Path.Combine(BepInEx.Paths.GameRootPath, "flashscan", $"flashscan_{scanShots++:0000}_{flashCast.Replace("ability ", "")}.png");
                    shot?.Invoke(null, new object[] { new[] { path, "320" } });
                }
                catch (Exception e) { if (scanShots < 3) Plugin.L.LogWarning("[wc test] scan shot: " + e.Message); }
            }
            return new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    var h = new HarmonyLib.Harmony(Plugin.Guid + ".flashscan");
                    if (!flashHooked)
                    {
                        var m = HarmonyLib.AccessTools.Method(typeof(Serial.FF6.Calc.FunctionProvider), "CreateActFunction");
                        if (m != null) h.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(WcTest), nameof(FlashAct_Prefix)));
                        flashHooked = true;
                    }
                    if (!scanHooked)
                    {
                        var start = HarmonyLib.AccessTools.Method(typeof(EffectReaction), "Start");
                        if (start != null) h.Patch(start, postfix: new HarmonyLib.HarmonyMethod(typeof(WcTest), nameof(ScanReaction_Postfix)));
                        scanHooked = true;
                    }
                    System.IO.Directory.CreateDirectory(System.IO.Path.Combine(BepInEx.Paths.GameRootPath, "flashscan"));
                    WcItems.FlashTest = scanLevel;
                    flashOnly = scanOnly;
                    WcBattles.Queue(7);
                    return true;
                }),
                (8, () =>
                {
                    var battle = BattlePlugManager.Instance();
                    var cfg = Last.Management.UserDataManager.Instance()?.Config;
                    Check(battle != null && battle.IsBattle(), "flashes_scan: in battle");
                    if (battle == null || !battle.IsBattle()) return false;
                    if (cfg != null) cfg.BattleModeIndex = 0;
                    Last.UI.BattleUIManager.Instance?.SetIsAuto(true);
                    recorder = Hold;
                    flashForce = 0;
                    return true;
                }),
                (110, () =>
                {
                    recorder = null;
                    Plugin.L.LogInfo($"[wc test] flashes_scan: {flashForce} casts, {scanShots} pictures");
                    flashForce = -1;
                    flashOnly = 0;
                    WcItems.FlashTest = null;
                    return false;
                }),
            };
        }
    }
}
