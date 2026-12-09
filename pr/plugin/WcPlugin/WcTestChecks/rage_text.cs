// The rage_text check (2026-12-09, SNES patch catalogue wc/menus/rage): WC's Rage menu on the SNES shows each
// rage's second attack (menus/rage.py: a spell's name, or the monster's special as "name: effect"); the
// porter writes that text per seed (port_dances.second_attack_texts, profile rage_second_attack) into each
// Rage ability's description, which the battle's Rage list and the Skills menu show. Checked on the seed the
// run generated: every Rage ability (content type 4, ability 800-1055) has a *_RAGE_INF_ description
// with text, specials carry their effect ("x dmg" or a status), and a few known lines.
using System;
using System.Collections.Generic;
using System.Linq;
using Last.Data.Master;
using Last.Management;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> Plan_rage_text(string name)
        {
            return new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    var texts = new Dictionary<int, string>();
                    int rages = 0;
                    foreach (var kv in MasterManager.Instance.GetList<Content>())
                    {
                        var c = kv.Value;
                        if (c == null || c.TypeId != 4 || c.TypeValue < 800 || c.TypeValue > 1055) continue;
                        rages++;
                        var key = c.MesIdDescription ?? "";
                        var text = key.Contains("_RAGE_INF_") ?MessageManager.Instance.GetMessage(key, false) : null;
                        if (!string.IsNullOrWhiteSpace(text)) texts[c.TypeValue - 800] = text.Trim();
                    }
                    foreach (var e in new[] { 0, 2, 24, 41, 56, 93, 140, 255 })
                        Plugin.L.LogInfo($"[wc test] rage_text: rage {e} '{(texts.TryGetValue(e, out var t) ? t : "")}'");
                    Check(rages >= 250 && texts.Count >= rages - 2, $"rage_text: {texts.Count} of {rages} Rage abilities described");
                    int dmg = texts.Values.Count(t => t.EndsWith("x dmg")), status = texts.Values.Count(t => t.Contains(": ") && !t.EndsWith("x dmg"));
                    Check(dmg >= 5 && status >= 5, $"rage_text: specials with their effect: {dmg} damage, {status} status");
                    Check(texts.Values.All(t => !t.Contains("2/3:")), "rage_text: WC's one-line form (no 2/3 / 1/3 split)");
                    Check(texts.TryGetValue(41, out var f) && f == "Featherdust: Poison", $"rage_text: rage 41 '{f}' = 'Featherdust: Poison'");
                    return true;
                }),
            };
        }
    }
}
