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

        public static void Patch(Harmony harmony) => SnesColiseum.Apply(harmony, new SnesColiseumMod
        {
            Name = "wc",
            On = () => Plugin.WcMode,
            Match = wager => WcSeeds.Active != null && WcSeeds.Active.Coliseum.TryGetValue(wager, out var match)
                ? match : null,
            OverridePrizeDrop = true,
            FormatPreview = Preview,
        });

        // -crm (Coliseum Rewards Menu): the wager list names each wager's prize, as BNW's does, in the
        // description line; a prize -crvr hides shows as question marks, as in WC.
        internal static string Preview(int wager, string reward)
        {
            var s = WcSeeds.Active;
            if (s == null || !s.Flags.Split(' ').Contains("-crm") || !s.Coliseum.TryGetValue(wager, out var match)) return null;
            if (match[3] <= 0) return "Prize: None";
            return match[4] != 0 ? "Prize: ???" : $"Prize: {reward}";
        }
    }
}
