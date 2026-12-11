using System;
using HarmonyLib;
using Last.UI;
using PrKit;

namespace WorldsCollide.PR
{
    // WC's -wmhc ("high contrast world minimap"). On the SNES (WC data/world_map.py, Osteoclave's changes) the
    // minimap is drawn over the world instead of translucent, in a stronger palette, with a white location
    // marker. The drawing is the kit's (PrKit/HighContrastMinimap.cs: the world map's GpsOverlayController picture
    // opaque, its colours stretched, the party's point larger); WC turns it on for seeds with -wmhc.
    // 0.6.59: the minimap's see-through is in its texture's own pixels, so raising the image's alpha (0.6.39 to
    // 0.6.58) left it translucent; the kit's copy is opaque.
    static class WcMinimap
    {
        internal static bool Off;   // the minimap check's "before" picture
        internal static string Last => HighContrastMinimap.Last;

        public static void Patch(Harmony h)
        {
            HighContrastMinimap.Current = On;
            if (!HighContrastMinimap.Apply(h, "[wc]")) throw new MissingMethodException("the kit's high contrast minimap hooks");
            Plugin.L.LogInfo("[wc] minimap: -wmhc draws the world minimap opaque with a larger party point (kit HighContrastMinimap)");
        }

        static bool On() => !Off && Plugin.WcMode && WcSeeds.Active != null &&
                            Array.IndexOf(WcSeeds.Active.Flags.Split(' '), "-wmhc") >= 0;

        internal static void Apply(GpsOverlayController gps) => HighContrastMinimap.Draw(gps);

        internal static string Describe(GpsOverlayController gps) => HighContrastMinimap.Describe(gps);
    }
}
