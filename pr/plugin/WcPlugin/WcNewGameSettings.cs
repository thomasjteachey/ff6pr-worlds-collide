using System;
using BepInEx.Configuration;

namespace WorldsCollide.PR
{
    // The Config values a new WC game starts with (kit NewGameConfig applies them at WC's start: the game's Config
    // menu opens only once a game runs). A player (2026-12-09, issue 10): "could you add these settings to the WC menu
    // so that they can be set from there before the seed starts, or at least have starting a new seed set them to
    // reasonable values (BS Fast, BTS Very Fast, DMS Run, CM On)". Both: the defaults are those, and the WC screen's
    // first page has a row for each (WcScreen.MainRows); a row's change is saved in the plugin's config ([NewGame]).
    static class WcNewGameSettings
    {
        static readonly string[] Speeds = { "Keep", "Very Slow", "Slow", "Normal", "Fast", "Very Fast" };
        static readonly string[] Movement = { "Run", "Walk", "Keep" };
        static readonly string[] OnOff = { "On", "Off", "Keep" };

        static ConfigEntry<string> battleSpeed, messageSpeed, movement, cursorMemory;

        public static void Init(ConfigFile cfg)
        {
            battleSpeed = cfg.Bind("NewGame", "BattleSpeed", "Fast",
                "Battle Speed a new Worlds Collide game starts with: Very Slow, Slow, Normal, Fast, Very Fast, or Keep (the game's own). Also on the WC screen.");
            messageSpeed = cfg.Bind("NewGame", "BattleTextSpeed", "Very Fast",
                "Battle Message Speed a new Worlds Collide game starts with: Very Slow .. Very Fast, or Keep. Also on the WC screen.");
            movement = cfg.Bind("NewGame", "Movement", "Run",
                "Movement a new Worlds Collide game starts with: Run (auto-dash on), Walk, or Keep. Also on the WC screen.");
            cursorMemory = cfg.Bind("NewGame", "CursorMemory", "On",
                "Cursor Memory a new Worlds Collide game starts with: On, Off, or Keep. Also on the WC screen.");
            Load();
        }

        // the config's values into what WC's start applies
        static void Load()
        {
            WcEvents.NewGameBattleSpeed = PrKit.NewGameConfig.Speed(battleSpeed.Value);
            WcEvents.NewGameMessageSpeed = PrKit.NewGameConfig.Speed(messageSpeed.Value);
            WcEvents.NewGameAutoDash = Is(movement.Value, "Run") ? true : Is(movement.Value, "Walk") ? false : (bool?)null;
            WcEvents.NewGameCursorMemory = Is(cursorMemory.Value, "On") ? true : Is(cursorMemory.Value, "Off") ? false : (bool?)null;
        }

        static bool Is(string v, string want) => string.Equals((v ?? "").Trim(), want, StringComparison.OrdinalIgnoreCase);

        // the screen's rows: (label, value shown, help, step)
        public static (string Label, string Value, string Help, Action<int> Step)[] Rows() => new (string, string, string, Action<int>)[]
        {
            ("Battle Speed", SpeedName(WcEvents.NewGameBattleSpeed),
             "The Battle Speed a new game of this seed starts with (Config > Battle Speed). Keep: the game's own setting.",
             d => Cycle(battleSpeed, Speeds, SpeedName(WcEvents.NewGameBattleSpeed), d)),
            ("Battle Message Speed", SpeedName(WcEvents.NewGameMessageSpeed),
             "The Battle Message Speed a new game starts with. Keep: the game's own setting.",
             d => Cycle(messageSpeed, Speeds, SpeedName(WcEvents.NewGameMessageSpeed), d)),
            ("Movement", WcEvents.NewGameAutoDash == true ? "Run" : WcEvents.NewGameAutoDash == false ? "Walk" : "Keep",
             "Run: the party runs without holding the dash button (Config > Auto-Dash). Keep: the game's own setting.",
             d => Cycle(movement, Movement, WcEvents.NewGameAutoDash == true ? "Run" : WcEvents.NewGameAutoDash == false ? "Walk" : "Keep", d)),
            ("Cursor Memory", WcEvents.NewGameCursorMemory == true ? "On" : WcEvents.NewGameCursorMemory == false ? "Off" : "Keep",
             "Battle menus open on the command last used (Config > Cursor Memory). Keep: the game's own setting.",
             d => Cycle(cursorMemory, OnOff, WcEvents.NewGameCursorMemory == true ? "On" : WcEvents.NewGameCursorMemory == false ? "Off" : "Keep", d)),
        };

        static string SpeedName(int i) => i >= 0 && i < PrKit.NewGameConfig.SpeedNames.Length ? PrKit.NewGameConfig.SpeedNames[i] : "Keep";

        static void Cycle(ConfigEntry<string> entry, string[] choices, string now, int dir)
        {
            int i = Array.FindIndex(choices, c => Is(c, now));
            i = ((i < 0 ? 0 : i) + (dir < 0 ? -1 : 1) + choices.Length) % choices.Length;
            entry.Value = choices[i];   // BepInEx saves the config file on a change
            Load();
        }
    }
}
