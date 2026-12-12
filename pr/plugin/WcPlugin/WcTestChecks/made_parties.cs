// The made_parties check's plan (WC 0.6.65): the parties the porter makes for WC's formations, as the game has them.
using System;
using System.Collections.Generic;
using System.Linq;
using Last.Data.Master;
using Last.Management;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        // The porter's kit.py port-check found three seed bugs (WC 0.6.64): a party made for a WC formation (2000 + f, and
        // 4000 + 600 k + f for each other background) copied its encounter types from the set's template party, so the
        // looks of one formation opened differently and random fights opened as side or pincer attacks the SNES forbids
        // (party 2271, four monsters on one side, could open as a pincer); and the abilities the PR dropped (301, 307)
        // had a name key but no text. Checked on the seed the in-game generator made (seed pcheck1, moogle cup):
        // every plain fight's looks of one formation open with the same types, no made pincer has all its monsters on
        // one side, 2271 has no pincer and 2003 opens front/back only (that seed's formations), and 301/307 have names.
        static List<(float, Func<bool>)> Plan_made_parties(string name)
        {
            return new List<(float, Func<bool>)> { (0f, Run) };
            bool Run()
            {
                {
                    var mm = MasterManager.Instance;
                    if (mm == null) { Check(false, "made_parties: master data"); return false; }
                    var types = new Dictionary<int, HashSet<string>>();
                    var oneSided = new List<int>();
                    int made = 0;
                    foreach (var kv in mm.GetList<MonsterParty>())
                    {
                        var p = kv.Value;
                        if (p == null) continue;
                        int f = p.Id >= 2000 && p.Id < 2600 ? p.Id - 2000 : p.Id >= 4000 && p.Id < 20000 ? (p.Id - 4000) % 600 : -1;
                        if (f < 0) continue;
                        made++;
                        string t = $"{p.BattlePattern1}{p.BattlePattern2}{p.BattlePattern3}{p.BattlePattern4}";
                        if (p.ScriptNameId == 0 || p.ScriptNameId == 8010)
                        {
                            if (!types.TryGetValue(f, out var set)) types[f] = set = new HashSet<string>();
                            set.Add(t);
                        }
                        var slots = new (int m, int g)[] { (p.Monster1, p.Monster1Group), (p.Monster2, p.Monster2Group),
                            (p.Monster3, p.Monster3Group), (p.Monster4, p.Monster4Group), (p.Monster5, p.Monster5Group),
                            (p.Monster6, p.Monster6Group), (p.Monster7, p.Monster7Group), (p.Monster8, p.Monster8Group),
                            (p.Monster9, p.Monster9Group) }.Where(s => s.m != 0).ToList();
                        if (p.BattlePattern3 != 0 && slots.Count > 1 && slots.All(s => s.g != 2)) oneSided.Add(p.Id);
                    }
                    var mixed = types.Where(kv => kv.Value.Count > 1).Select(kv => kv.Key).OrderBy(x => x).ToList();
                    Check(made > 300 && types.Count > 100, $"made_parties: {made} made parties, {types.Count} formations with plain fights");
                    Check(mixed.Count == 0, $"made_parties: every formation's looks open with the same types ({mixed.Count} differ: {string.Join(",", mixed.Take(8))})");
                    Check(oneSided.Count == 0, $"made_parties: no made pincer with all its monsters on one side ({string.Join(",", oneSided.Take(8))})");
                    var p2271 = mm.GetData<MonsterParty>(2271);
                    var p2003 = mm.GetData<MonsterParty>(2003);
                    Check(p2271 != null && p2271.BattlePattern3 == 0,
                          $"made_parties: party 2271 (formation 271: no pincer on the SNES) opens {Types(p2271)}");
                    Check(p2003 != null && p2003.BattlePattern1 == 1 && p2003.BattlePattern2 == 1 && p2003.BattlePattern3 == 0 && p2003.BattlePattern4 == 0,
                          $"made_parties: party 2003 (formation 3: front/back on the SNES) opens {Types(p2003)}");
                    foreach (int ability in new[] { 301, 307 })
                    {
                        Content content = null;
                        foreach (var kv in mm.GetList<Content>())
                            if (kv.Value != null && kv.Value.TypeId == 4 && kv.Value.TypeValue == ability) { content = kv.Value; break; }
                        string key = content?.MesIdName ?? "";
                        string text = key == "" ? "" : MessageManager.Instance.GetMessage(key, false) ?? "";
                        Check(text != "" && text != key, $"made_parties: ability {ability}'s name {key} = \"{text}\"");
                    }
                    return false;
                }
            }
        }

        static string Types(MonsterParty p)
        {
            if (p == null) return "(no party)";
            var names = new List<string>();
            if (p.BattlePattern1 != 0) names.Add("front");
            if (p.BattlePattern2 != 0) names.Add("back");
            if (p.BattlePattern3 != 0) names.Add("pincer");
            if (p.BattlePattern4 != 0) names.Add("side");
            return names.Count > 0 ? string.Join("/", names) : "-";
        }
    }
}
