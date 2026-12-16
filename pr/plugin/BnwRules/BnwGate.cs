namespace BraveNewWorld.PR
{
    // Whether BNW's rules are on. BNW's own plugin has them always on: a constant, so every check compiles away.
    // A mod that offers BNW's rules per game (Worlds Collide's -bnw) builds these sources with BNW_RULES_SWITCH and
    // sets Active through BnwHost.SetActive; its copy of the rule files gets `if (!BnwGate.Active) return` at the
    // top of every hook and kit callback (Worlds Collide's tools/wc_bnw_sync.py writes them, not this repository).
    static class BnwGate
    {
#if BNW_RULES_SWITCH
        internal static bool Active;
#else
        internal const bool Active = true;
#endif
        // for the kit's switchable modules (their optional on predicate): null in BNW's own plugin (always on)
#if BNW_RULES_SWITCH
        internal static readonly System.Func<bool> On = () => Active;
#else
        internal static readonly System.Func<bool> On = null;
#endif
    }
}
