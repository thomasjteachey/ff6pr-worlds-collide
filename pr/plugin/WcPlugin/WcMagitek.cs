using HarmonyLib;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    // The seed names characters dealt MagiTek; the kit handles the game's command checks.
    static class WcMagitek
    {
        internal const int Command = SnesMagitek.Command;

        public static void Patch(Harmony h)
        {
            SnesMagitek.Tag = "[wc]";
            SnesMagitek.Dealt = Dealt;
            SnesMagitek.Patch(h);
        }

        internal static bool Dealt(int characterStatusId)
        {
            var s = WcSeeds.Active;
            return Plugin.WcMode && s != null && s.Magitek.Contains(characterStatusId) &&
                   WcEvents.Flag(Last.Interpreter.DataStorage.Category.kScenarioFlag4, WcEvents.WcGameFlag) == 1;
        }
    }
}
