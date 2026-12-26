using BepInEx.Configuration;
using PrKit.Seeds;

namespace WorldsCollide.PR
{
    // Soft reset for racers (WC 0.6.21): the kit's (PrKit/Seeds/SoftReset.cs)
    static class WcSoftReset
    {
        internal static readonly SoftReset Run = new SoftReset
        {
            Tag = "[wc]", On = () => Plugin.WcMode, ScreenOpen = () => WcScreen.Open, Seconds = () => WcTimer.Clock.Seconds, Toast = WcScreen.Toast,
        };

        public static void Init(ConfigFile cfg) => Run.Init(cfg);
        public static void Update(bool onTitle) => Run.Update(onTitle);

        // tests
        internal static bool TestHold { get => Run.TestHold; set => Run.TestHold = value; }
        internal static int Resets => Run.Resets;
        internal static string Last => Run.Last;
    }
}
