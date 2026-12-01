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

        public static void Patch(Harmony harmony) => SnesColiseum.Apply(harmony, new SnesColiseumMod
        {
            Name = "wc",
            On = () => Plugin.WcMode,
            Match = wager => WcSeeds.Active != null && WcSeeds.Active.Coliseum.TryGetValue(wager, out var match)
                ? match : null,
            OverridePrizeDrop = true,
        });
    }
}
