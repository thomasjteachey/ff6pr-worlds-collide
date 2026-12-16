using System.Collections.Generic;
using System.Linq;
using Last.Battle;
using Last.Interpreter;
using Last.Management;
using PrKit;
using PrKit.Ff6;   // SnesColiseum: the game's Coliseum lookups answered from a mod's table

namespace BraveNewWorld.PR
{
    // The wager table comes from the SNES port. Shadow's encounter takes priority until his
    // recruitment scene runs, including for saves that already received the upgraded Kagenui.
    static class Coliseum
    {
        static Dictionary<int, int[]> table = new Dictionary<int, int[]>();
        static HashSet<int> reversible = new HashSet<int>();
        const int ShadowMatch = 1021;
        const int ShadowRescued = 116;
        const int ShadowRecruited = 119;

        public static void Apply(HarmonyLib.Harmony h)
        {
            table = SnesColiseum.Table(EsperHooks.D?.ColiseumRows);
            if (table.Count == 0) { Plugin.L.LogWarning("[coliseum] no table in bnw_data.json: the PR's matches stay"); return; }
            reversible = new HashSet<int>(EsperHooks.D.ColiseumReversibleWagers);
            SnesColiseum.Apply(h, new SnesColiseumMod
            {
                Name = "BNW",
                KeepWagerOnLoss = true,
                OverridePrizeDrop = true,
                FormatPreview = Preview,
                Match = Match,
            });
            SnesColiseum.RegisterHarness();
            Harness.Register("bnwwager", StageWager, "bnwwager <content id>: stage a Coliseum wager on the current test battle");
        }

        static int[] Match(int wager)
        {
            if (!table.TryGetValue(wager, out var match)) return null;
            var wagers = EsperHooks.D.ColiseumRecruitmentWagers;
            var story = DataStorage.Instance;
            if (wagers.Length != 2 || (wager != wagers[0] && wager != wagers[1]) || story == null ||
                story.Get(DataStorage.Category.kScenarioFlag2, ShadowRescued) != 1 ||
                story.Get(DataStorage.Category.kScenarioFlag2, ShadowRecruited) != 0) return match;
            if (wager == wagers[1] && (UserDataManager.Instance()?.SearchOwnedItem(wagers[0])?.Count ?? 0) > 0)
                return match;

            return new[] { match[0], match[1], ShadowMatch, wagers[1], match[4], match[5] };
        }

        static string Preview(int wager, string reward)
        {
            var match = Match(wager);
            if (match[3] <= 0) return "Prize: None";
            var marker = reversible.Contains(wager) && match[2] != ShadowMatch ? " (reversible)" : "";
            return $"Prize: {reward}{marker}";
        }

        static string StageWager(string[] args)
        {
            var battle = BattlePlugManager.Instance();
            if (battle?.IsBattle() != true || args.Length != 1 || !int.TryParse(args[0], out int wager) ||
                !table.ContainsKey(wager) || (UserDataManager.Instance()?.SearchOwnedItem(wager)?.Count ?? 0) < 1)
                return "error: bnwwager needs an owned wager item in a test battle";
            battle.ColosseumBetItemId = wager;
            return $"staged wager {wager}";
        }

        internal static string Check() =>
            table.Count == 0 ? "[coliseum] self-test: no table" :
            (SnesColiseum.Check(table.Keys.OrderBy(k => k), 255) is string bad ? $"[coliseum] self-test FAILED: {bad}" : "[coliseum] self-test ok");
    }
}
