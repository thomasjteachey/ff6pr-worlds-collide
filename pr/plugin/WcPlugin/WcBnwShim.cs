using BepInEx.Logging;

namespace BraveNewWorld.PR
{
    // What BNW's rule files (bnw-rules/) take from BNW's own plugin class: its log and version.
    static class Plugin
    {
        internal static ManualLogSource L;
        public const string Version = WorldsCollide.PR.Plugin.Version + " (BNW rules)";
    }
}
