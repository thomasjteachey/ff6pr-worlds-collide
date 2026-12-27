using System.Collections.Generic;
using HarmonyLib;
using PrKit;

namespace BraveNewWorld.PR
{
    // Mana Battery's animation. BNW drew its own over Air Anchor's (attack animation record 334: scripts $53/$54
    // rewritten): the inward half of Rasp's, blue orbs that close in on the ally, with Rasp's sound. Nothing goes back to
    // the user, as in Osmose. The remaster's Rasp has the two halves as layers, so the Battery's effect row (Air Anchor's
    // old one, which only this item uses: profile_bnw table_overrides) is Rasp's without the outward one, its background
    // glow and ring (record 334 has no such layer) or the purple flash of the target's lost MP.
    static class BatteryEffect
    {
        internal const int Row = 127;      // battle_effect_asset

        // palette $69, the colors its orbs are drawn in, dark to light
        static readonly string[] Blue = { "#000060", "#0058F8", "#0088F8", "#00A0F8" };

        internal static Dictionary<int, EffectLook> Looks() => new Dictionary<int, EffectLook>
        {
            [Row] = new EffectLook
            {
                Layers = new Dictionary<string, EffectLook.LayerLook>
                {
                    ["ball_out"] = new EffectLook.LayerLook { Hide = true },
                    ["ring"] = new EffectLook.LayerLook { Hide = true },
                    ["glow"] = new EffectLook.LayerLook { Hide = true },
                    ["*"] = new EffectLook.LayerLook { Ramp = Blue },
                },
                Reactions = new Dictionary<string, EffectLook.ReactionLook>
                {
                    ["DamageColor"] = new EffectLook.ReactionLook { Hide = true },
                },
            },
        };

        public static void Apply(Harmony h) => EffectLooks.Install(h, Looks(), null);   // no pictures of its own
    }
}
