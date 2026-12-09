using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.UI;
using UnityEngine;
using UnityEngine.UI;

namespace WorldsCollide.PR
{
    // WC's -wmhc ("high contrast world minimap"). On the SNES (WC data/world_map.py, Osteoclave's changes) the
    // minimap is drawn over the world instead of translucent, in a stronger palette, with a white location
    // marker. A player (2026-12-09): "The 'high contrast world map' does not work". The PR's world map minimap
    // (top right) is Last.UI.GpsOverlayController: its map picture (GpsOverlayView.image, a sprite) and the
    // party's point (playerPointItem.PointView, a GpsOverlayPointView: a small red dot). Here, with -wmhc, the
    // picture is opaque (its CanvasGroups too) with its colours stretched (dark water darker, land brighter),
    // and the party's point is drawn larger.
    static class WcMinimap
    {
        const float PointScale = 2.5f;
        internal static string Last = "";
        internal static bool Off;   // the minimap check's "before" picture

        public static void Patch(Harmony h)
        {
            foreach (var name in new[] { "Initialize", "Setup" })
            {
                var m = AccessTools.Method(typeof(GpsOverlayController), name);
                if (m == null) throw new MissingMethodException("GpsOverlayController." + name);
                h.Patch(m, postfix: new HarmonyMethod(typeof(WcMinimap), nameof(Setup_Postfix)));
            }
            var img = AccessTools.Method(typeof(GpsOverlayPointView), "SetImage");
            if (img == null) throw new MissingMethodException("GpsOverlayPointView.SetImage");
            h.Patch(img, postfix: new HarmonyMethod(typeof(WcMinimap), nameof(SetImage_Postfix)));
            Plugin.L.LogInfo("[wc] minimap: -wmhc draws the world minimap opaque with a larger party point");
        }

        static bool On() => !Off && Plugin.WcMode && WcSeeds.Active != null &&
                            Array.IndexOf(WcSeeds.Active.Flags.Split(' '), "-wmhc") >= 0;

        public static void Setup_Postfix(GpsOverlayController __instance)
        {
            try { last = __instance; if (On()) Apply(__instance); }
            catch (Exception e) { WcRunner.WarnOnce("minimap", e); }
        }

        // the party's point gets its picture again (each map): keep it large
        static GpsOverlayController last;   // the minimap Initialize / Setup saw last

        public static void SetImage_Postfix(GpsOverlayPointView __instance)
        {
            try
            {
                if (__instance == null || last == null || !On()) return;
                if (last.playerPointItem?.PointView?.Pointer == __instance.Pointer) Apply(last);
            }
            catch (Exception e) { WcRunner.WarnOnce("minimap-point", e); }
        }

        internal static void Apply(GpsOverlayController gps)
        {
            if (gps == null) return;
            var img = gps.gpsView?.image;
            if (img != null)
            {
                var c = img.color;
                img.color = new Color(c.r, c.g, c.b, 1f);
                var hc = HighContrast(img.sprite);
                if (hc != null && img.sprite != hc) img.sprite = hc;
            }
            int groups = 0;
            for (var t = gps.gpsView != null ? gps.gpsView.transform : gps.transform; t != null; t = t.parent)
            {
                var g = t.GetComponent<CanvasGroup>();
                if (g != null && g.alpha < 1f) { g.alpha = 1f; groups++; }
                if (t.GetComponent<Canvas>() != null) break;
            }
            var pv = gps.playerPointItem?.PointView;
            if (pv != null) pv.transform.localScale = new Vector3(PointScale, PointScale, 1f);
            Last = $"high contrast: map image alpha 1, {groups} canvas group(s) raised, party point x{PointScale} ({(pv != null ? "set" : "none yet")})";
        }

        // the minimap's picture with stronger contrast (the SNES's -wmhc palette: dark water, bright land), made
        // once per picture from the game's own sprite (copied through a render texture: it isn't readable)
        const float Gain = 1.8f, Mid = 0.38f;
        static readonly Dictionary<string, Sprite> made = new Dictionary<string, Sprite>();
        static readonly HashSet<string> ours = new HashSet<string>();

        static Sprite HighContrast(Sprite src)
        {
            if (src == null || src.texture == null) return null;
            if (ours.Contains(src.name)) return src;
            string key = src.name + "/" + src.texture.GetInstanceID();
            if (made.TryGetValue(key, out var done) && done != null) return done;
            var t = src.texture;
            var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var was = RenderTexture.active;
            Graphics.Blit(t, rt);
            RenderTexture.active = rt;
            var tex = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i];
                px[i] = new Color32(Stretch(p.r), Stretch(p.g), Stretch(p.b), p.a);
            }
            tex.SetPixels32(px);
            tex.filterMode = t.filterMode;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, true);
            var hc = Sprite.Create(tex, src.rect, new Vector2(src.pivot.x / src.rect.width, src.pivot.y / src.rect.height), src.pixelsPerUnit);
            hc.name = src.name + "_wc_hc";
            UnityEngine.Object.DontDestroyOnLoad(tex);
            made[key] = hc;
            ours.Add(hc.name);
            Plugin.L.LogInfo($"[wc] minimap: high contrast copy of {src.name} ({t.width}x{t.height})");
            return hc;
        }

        static byte Stretch(byte v)
        {
            float f = (v / 255f - Mid) * Gain + Mid;
            return (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255f), 0, 255);
        }

        internal static string Describe(GpsOverlayController gps)
        {
            var parts = new List<string>();
            var img = gps.gpsView?.image;
            parts.Add(img == null ? "no map image" :
                $"map image {img.color} sprite {img.sprite?.name} {img.sprite?.texture?.width}x{img.sprite?.texture?.height} mat {img.material?.name} shader {img.material?.shader?.name}");
            for (var t = gps.gpsView != null ? gps.gpsView.transform : gps.transform; t != null; t = t.parent)
            {
                var g = t.GetComponent<CanvasGroup>();
                if (g != null) parts.Add($"group {t.name} alpha {g.alpha}");
                foreach (var gi in t.GetComponents<Graphic>()) if (gi != img) parts.Add($"{t.name} {gi.GetType().Name} {gi.color}");
                if (t.GetComponent<Canvas>() != null) { parts.Add($"canvas {t.name}"); break; }
            }
            var pv = gps.playerPointItem?.PointView;
            if (pv != null)
            {
                parts.Add($"party point scale {pv.transform.localScale}");
                foreach (var gi in pv.GetComponentsInChildren<Graphic>(true))
                    parts.Add($"point {gi.name} {gi.color} {(gi as Image)?.sprite?.name}");
            }
            return $"{gps.name} active {gps.gameObject.activeInHierarchy} overlay {gps.IsOverlayActive}: " + string.Join("; ", parts);
        }
    }
}
