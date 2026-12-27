using System.Collections.Generic;
using System.Linq;
using Last.Battle;
using Last.Interpreter;
using Last.Management;
using PrKit;
using PrKit.Ff6;   // SnesColiseum: the game's Coliseum lookups answered from a mod's table

namespace BraveNewWorld.PR
{
    // The wager table comes from the SNES port. The kit keeps the game's own recruitment match
    // (Shadow) for its wager; RecruitWithPrize also opens it for saves that already won that
    // wager's prize (the upgraded Kagenui) from an ordinary match.
    static class Coliseum
    {
        static Dictionary<int, int[]> table = new Dictionary<int, int[]>();
        static HashSet<int> reversible = new HashSet<int>();
        static HashSet<int> unwagerable = new HashSet<int>();

        public static void Apply(HarmonyLib.Harmony h)
        {
            table = SnesColiseum.Table(EsperHooks.D?.ColiseumRows);
            if (table.Count == 0) { Plugin.L.LogWarning("[coliseum] no table in bnw_data.json: the PR's matches stay"); return; }
            reversible = new HashSet<int>(EsperHooks.D.ColiseumReversibleWagers);
            // BNW's menu lists no item whose match pays its blank item (156 of them): without this the
            // PR listed them all, each for that blank's PR name, Angel Wings
            unwagerable = new HashSet<int>(EsperHooks.D.ColiseumUnwagerable ?? System.Array.Empty<int>());
            SnesColiseum.Apply(h, new SnesColiseumMod
            {
                Name = "BNW",
                KeepWagerOnLoss = true,
                OverridePrizeDrop = true,
                FormatPreview = Preview,
                Match = Match,
                RecruitWithPrize = true,
                Wagerable = unwagerable.Count > 0 ? (System.Func<int, bool>)Wagerable : null,
            });
            SnesColiseum.RegisterHarness();
            Harness.Register("bnwwager", StageWager, "bnwwager <content id>: stage a Coliseum wager on the current test battle");
        }

        // A named method, not a lambda: WC's generated copy gates each callback it hands the kit.
        static int[] Match(int wager) => table.TryGetValue(wager, out var match) ? match : null;
        static bool Wagerable(int wager) => !unwagerable.Contains(wager);

        static string Preview(int wager, string reward)
        {
            if (!table.TryGetValue(wager, out var match) || match[3] <= 0) return "Prize: None";
            var marker = reversible.Contains(wager) && !SnesColiseum.Recruiting(wager) ? " (reversible)" : "";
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
