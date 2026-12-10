namespace BraveNewWorld.PR
{
    // Whether BNW's rules are on. Every hook of BNW's rule files starts with `if (!BnwGate.Active) return`
    // (tools/bnw_gate.py puts it there). BNW's own plugin has them always on: a constant, so the checks
    // compile away. A mod that offers BNW's rules per game builds with BNW_RULES_SWITCH and sets Active.
    static class BnwGate
    {
#if BNW_RULES_SWITCH
        internal static bool Active;
#else
        internal const bool Active = true;
#endif
    }
}
