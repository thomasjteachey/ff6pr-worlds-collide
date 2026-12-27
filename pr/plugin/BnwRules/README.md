# BNW's rules runtime (generated)

Brave New World's own source (github.com/thomasjteachey/ff6pr-brave-new-world, `pr/plugin/BnwPlugin` but `Plugin.cs`,
and `pr/plugin/Rules`) at the commit in `SOURCE.json`, with a `BnwGate.Active` check at the top of every hook and kit
callback, and in the on/off predicates `BnwHost.cs` hands the kit. WC compiles it with `BNW_RULES_SWITCH` for its -bnw flag (Use BNW rules); `WcPlugin/WcBnwRules.cs` calls
`BnwHost.Install` and turns the rules on per seed.

Never edit these files. Change BNW's repository, merge there, then run `python pr/tools/wc_bnw_sync.py` here.
WC's CI (`.github/workflows/bnw-rules.yml`) fails on a hand edit; BNW's CI fails when this copy is behind BNW's main.
