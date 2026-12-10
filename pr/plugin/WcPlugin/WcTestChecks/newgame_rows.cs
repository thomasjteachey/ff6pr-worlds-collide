// The newgame_rows check (2026-12-09, issue 10): the WC screen's first page has a row for each new-game setting
// (WcNewGameSettings), Left/Right changes it, and the change is what WC's start applies and is saved in the config.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> Plan_newgame_rows(string name)
        {
            string CfgText()
            {
                var p = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "ff6mod.worldscollide.cfg");
                return System.IO.File.Exists(p) ? System.IO.File.ReadAllText(p) : "";
            }
            bool Saved(string key, string value) =>
                CfgText().Replace("\r", "").Split('\n').Any(l => l.Trim() == $"{key} = {value}");
            return new List<(float, Func<bool>)>
            {
                (1f, () =>
                {
                    var rows = WcScreen.MainRowTexts();
                    foreach (var r in rows) Plugin.L.LogInfo("[wc test] newgame_rows: row " + r);
                    foreach (var want in new[] { "Battle Speed = Fast", "Battle Message Speed = Very Fast", "Movement = Run", "Cursor Memory = On" })
                        Check(rows.Contains(want), $"newgame_rows: the WC screen shows \"{want}\"");
                    int head = rows.IndexOf("# New game settings (Left/Right to change)"), gen = rows.FindIndex(r => r.StartsWith("Generate") || r.StartsWith("Generating"));
                    Check(head > gen && gen >= 0, $"newgame_rows: the settings follow the Generate row ({gen} < {head})");

                    // Left on each: Normal, Fast, Keep, Keep (Run's left wraps to Keep, On's to Keep)
                    Check(WcScreen.StepMainRow("Battle Speed", -1) && WcEvents.NewGameBattleSpeed == 3 - 1 && Saved("BattleSpeed", "Normal"),
                          $"newgame_rows: Battle Speed Left = Normal (index {WcEvents.NewGameBattleSpeed}, saved {Saved("BattleSpeed", "Normal")})");
                    Check(WcScreen.StepMainRow("Battle Message Speed", -1) && WcEvents.NewGameMessageSpeed == 3 && Saved("BattleTextSpeed", "Fast"),
                          $"newgame_rows: Battle Message Speed Left = Fast (index {WcEvents.NewGameMessageSpeed})");
                    Check(WcScreen.StepMainRow("Movement", -1) && WcEvents.NewGameAutoDash == null && Saved("Movement", "Keep"),
                          $"newgame_rows: Movement Left = Keep ({WcEvents.NewGameAutoDash})");
                    Check(WcScreen.StepMainRow("Cursor Memory", +1) && WcEvents.NewGameCursorMemory == false && Saved("CursorMemory", "Off"),
                          $"newgame_rows: Cursor Memory Right = Off ({WcEvents.NewGameCursorMemory})");
                    var after = WcScreen.MainRowTexts();
                    Check(after.Contains("Battle Speed = Normal") && after.Contains("Movement = Keep") && after.Contains("Cursor Memory = Off"),
                          "newgame_rows: the rows show the new values");

                    // and back to the defaults (the config file is the player's)
                    WcScreen.StepMainRow("Battle Speed", +1);
                    WcScreen.StepMainRow("Battle Message Speed", +1);
                    WcScreen.StepMainRow("Movement", +1);
                    WcScreen.StepMainRow("Cursor Memory", -1);
                    Check(WcEvents.NewGameBattleSpeed == 3 && WcEvents.NewGameMessageSpeed == 4 && WcEvents.NewGameAutoDash == true && WcEvents.NewGameCursorMemory == true
                          && Saved("BattleSpeed", "Fast") && Saved("BattleTextSpeed", "Very Fast") && Saved("Movement", "Run") && Saved("CursorMemory", "On"),
                          "newgame_rows: back to Fast / Very Fast / Run / On, saved");
                    return false;
                }),
            };
        }
    }
}
