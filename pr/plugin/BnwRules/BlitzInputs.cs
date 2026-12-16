using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Defaine;
using UnityEngine;

namespace BraveNewWorld.PR
{
    // BNW's Blitz inputs (the user, 2026-12-03, a Deck battle: "its not even the correct blitz command"). The PR asks
    // for each Blitz's input from a table in its code (JobInfomationData.GetSpecialAbilityCommandList, by ability id), so
    // BNW's Blitzes in vanilla's slots asked for vanilla's buttons (BNW's Aurabolt, 134, asked for the PR's Suplex,
    // R L down up A). BNW's table (its ROM's C4/7A40, read 2026-12-03), as SNES button codes (PrKit/Ff6/SnesBlitzInputs:
    // 3 X, 4 Y, 5 L, 6 R, 7-E the directions from down-left round):
    //   132 Pummel      E A E            (vanilla's: the game's own list)
    //   133 Suplex      3 4 8 C          X Y down up (vanilla Suplex's: the PR's Suplex list, R L down up A)
    //   134 Aurabolt    8 7 E            down down-left left (vanilla Aura Bolt's: the PR's list)
    //   135 Fire Dance  E 7 8 9 A        (vanilla's)
    //   136 Mantra      6 5 6 5 3 4      (vanilla's: the PR's R L R L down up A)
    //   137 Chakra      5 6 5 6 4 3      L R L R Y X: the PR's Mantra mirrored, L R L R up down A
    //   138 Sonic Boom  C B A 9 8 7 E    up round to left (vanilla Air Blade's: the PR's list)
    //   139 Bum Rush    C C 8 8 E A E A  up up down down left right left right, then A
    // The game's lists, checked in game 2026-12-03 (harness blitzinputs): every one ends on the confirm press (A).
    static class BlitzInputs
    {
        static readonly IReadOnlyDictionary<int, int[]> Table = new Dictionary<int, int[]>
        {
            [133] = new[] { 0x3, 0x4, 0x8, 0xC },
            [134] = new[] { 0x8, 0x7, 0xE },
            [138] = new[] { 0xC, 0xB, 0xA, 0x9, 0x8, 0x7, 0xE },
            [139] = new[] { 0xC, 0xC, 0x8, 0x8, 0xE, 0xA, 0xE, 0xA },
        };

        static readonly IReadOnlyDictionary<int, SpecialAbilityCommandId[]> Native = new Dictionary<int, SpecialAbilityCommandId[]>
        {
            [137] = new[]
            {
                SpecialAbilityCommandId.SwitchLeft, SpecialAbilityCommandId.SwitchRight, SpecialAbilityCommandId.SwitchLeft,
                SpecialAbilityCommandId.SwitchRight, SpecialAbilityCommandId.UpArrow, SpecialAbilityCommandId.DownArrow,
                SpecialAbilityCommandId.ActionKey,
            },
        };

        public static void Apply(Harmony h)
        {
            PrKit.Ff6.SnesBlitzInputs.Tag = "[bnw]";
            // a host mod's own Blitz inputs run while BNW's rules are off (BnwHost)
            var hostSeed = PrKit.Ff6.SnesBlitzInputs.Seed;
            var hostNative = PrKit.Ff6.SnesBlitzInputs.Native;
            PrKit.Ff6.SnesBlitzInputs.Seed = () => BnwGate.Active ? Table : hostSeed();
            PrKit.Ff6.SnesBlitzInputs.Native = () => BnwGate.Active ? Native : hostNative();
            PrKit.Ff6.SnesBlitzInputs.Patch(h);
            PrKit.Harness.Register("blitzinputs", _ => Describe(),
                "blitzinputs: what the game asks for each Blitz (132 Pummel .. 139 Bum Rush), the game's own list and the kit's button mapping");
            PrKit.Harness.Register("blitzbar", a => Bar(a.Length > 0 && a[0] == "fill"),
                "blitzbar [fill]: the Blitz input bar's slots as drawn (arrows, button icon, alpha); fill = A down L up first");
        }

        static string Describe()
        {
            var jobs = new Serial.FF6.Management.JobInfomationData();
            var rows = new List<string>();
            for (int id = 132; id <= 139; id++)
                rows.Add($"{id}: {PrKit.Ff6.SnesBlitzInputs.Describe(jobs, id)} (game's {PrKit.Ff6.SnesBlitzInputs.DescribeOwn(jobs, id)})");
            return string.Join("; ", rows) + $" | served {PrKit.Ff6.SnesBlitzInputs.Served}, mapping {PrKit.Ff6.SnesBlitzInputs.Learned}";
        }

        // the battle's Blitz bar (Last.UI.KeyInput.SpecialAbilityCommandImageController): each slot's arrow images and
        // button icon (SpecialAbilityCommandImageContent.keyIconController) with the CanvasGroup alpha over them, for
        // checks with other mods' interfaces (Extra Options' SNES styles hid the button icons: the Deck, 2026-12-03)
        static string Bar(bool fill)
        {
            var bars = Resources.FindObjectsOfTypeAll<Last.UI.KeyInput.SpecialAbilityCommandImageController>();
            var parts = new List<string>();
            int live = 0;
            foreach (var bar in bars)
            {
                if (bar == null || bar.gameObject.scene.name == null) continue;
                live++;
                if (fill)
                {
                    var list = new Il2CppSystem.Collections.Generic.List<SpecialAbilityCommandId>();
                    list.Add(SpecialAbilityCommandId.ActionKey);
                    list.Add(SpecialAbilityCommandId.DownArrow);
                    list.Add(SpecialAbilityCommandId.SwitchLeft);
                    list.Add(SpecialAbilityCommandId.UpArrow);
                    try { bar.SetImageListByCommandIdList(list); }
                    catch (Exception e) { parts.Add($"fill: {e.GetType().Name} {e.Message}"); }
                }
                parts.Add($"bar {Path(bar.transform)} active {bar.gameObject.activeInHierarchy}");
                int n = 0;
                foreach (var c in bar.GetComponentsInChildren<Last.UI.SpecialAbilityCommandImageContent>(true))
                {
                    if (c == null || !c.gameObject.activeSelf || n >= 6) continue;
                    n++;
                    var key = c.keyIconController;
                    string keyText = "none";
                    if (key != null)
                    {
                        var imgs = new List<string>();
                        foreach (var i in key.GetComponentsInChildren<UnityEngine.UI.Image>(true)) imgs.Add($"{i.name}:{Img(i)}");
                        keyText = $"{key.name} self {key.gameObject.activeSelf} a{Alpha(key.transform):0.##} [{string.Join(", ", imgs)}]";
                    }
                    parts.Add($"slot {n}: up {Img(c.upArrowImage)}; diag {Img(c.diagonalArrowImage)}; key {keyText}");
                }
            }
            return $"{live} bars | " + string.Join(" | ", parts);
        }

        static string Img(UnityEngine.UI.Image i) => i == null ? "none" :
            $"{(i.gameObject.activeSelf && i.enabled ? "on" : "off")} {(i.sprite != null ? i.sprite.name : "-")} a{Alpha(i.transform):0.##}";

        static float Alpha(Transform t)
        {
            float a = 1f;
            for (; t != null; t = t.parent)
            {
                var g = t.GetComponent<CanvasGroup>();
                if (g != null) a *= g.alpha;
            }
            return a;
        }

        static string Path(Transform t)
        {
            var names = new List<string>();
            for (int k = 0; t != null && k < 8; t = t.parent, k++) names.Add(t.name);
            names.Reverse();
            return string.Join("/", names);
        }
    }
}
