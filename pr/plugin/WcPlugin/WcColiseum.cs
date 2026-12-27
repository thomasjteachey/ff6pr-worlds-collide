using System.Linq;
using HarmonyLib;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    // The seed supplies its wager table; the kit handles the game's lookups and prize drop.
    static class WcColiseum
    {
        internal static int MatchParty => SnesColiseum.MatchParty;
        internal static int GameMonster => SnesColiseum.GameMonster;
        internal static int GameReward => SnesColiseum.GameReward;
        internal static string Last => SnesColiseum.Last;
        internal static string LastDrop => SnesColiseum.LastDrop;

        public static void Patch(Harmony harmony)
        {
            SnesColiseum.RegisterHarness();
            SnesColiseum.Apply(harmony, new SnesColiseumMod
            {
                Name = "wc",
                On = () => Plugin.WcMode,
                Match = wager => WcSeeds.Active != null && WcSeeds.Active.Coliseum.TryGetValue(wager, out var match)
                    ? match : null,
                OverridePrizeDrop = true,
                PrizeColumn = () => RewardsMenu,
                // as on the SNES, with or without -crm: a bet item is bet (no way back from the fighter screen,
                // where the opponent shows, and no running from the match to keep the item)
                FinalWager = true,
                CanRun = () => false,
            });
        }

        // -crm (Coliseum Rewards Menu): wagers on the left, each one's prize on the right; a prize -crvr hides
        // shows as question marks (menus/coliseum.py)
        internal static bool RewardsMenu => WcSeeds.Active is { } seed && seed.Flags.Split(' ').Contains("-crm");
    }
}
