using System;
using System.Collections.Generic;
using System.Linq;
using PrKit.Ff6;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // The weapons that allow Runic and Bushido, moved to BNW's. The PR keeps both lists in code
    // (decompiled tools/decomp/runic, tools/decomp/bushido): Serial.FF6.Management
    // .BlockMagicSwordData and .KillingSwordData each hold a ValidWeaponContentId list, exactly
    // the SNES weapons with byte 19 bit 7 (Runic, 51 incl. spears, katanas, Magus Rod) and bit 1
    // (Bushido, 28). BNW's (bnw_data.json "command_weapons"): Runic 23 (daggers, swords, Atma
    // Weapon), Bushido 14. Without such a weapon the command is greyed out (BNW's "Swordless
    // Runic" / "Brushless Sketch" family). Each list is refilled once the providers are up, only
    // while it still holds vanilla's. Which spells Runic absorbs is data (port_flags, flag 3).
    // Sketch needs a brush in a hand (BNW "Brushless Sketch", c2.asm SketchBrshChk / BrushHand:
    // the item's name starts with the brush icon; bnw_data.json "sketch"). The PR lets any weapon
    // Sketch; its command check (CommandAvailableData.IsAvailable, decompiled tools/decomp/morph)
    // gets a postfix that turns Sketch off without a brush.
    static class CommandWeapons
    {
        internal static bool Enabled = true;

        public static void Patch(HarmonyLib.Harmony h)
        {
            if (!Enabled || EsperHooks.D.Brushes.Length == 0 || EsperHooks.D.SketchCommandId == 0) return;
            PrKit.Ff6.SnesCommandAvailability.Register(h, ChooseAvailability);
        }

        internal static bool HasBrush(Last.Data.User.OwnedCharacterData c)
        {
            var equipment = c?.EquipmentData;
            if (equipment == null) return false;
            var brushes = EsperHooks.D.Brushes;
            foreach (var it in equipment.Values)
                if (it != null && brushes.Contains(it.ContentId)) return true;
            return false;
        }

        static bool? ChooseAvailability(PrKit.Ff6.CommandUse check)
        {
            if (!BnwGate.Active) return null;
            var command = check.Command;
            var targetData = check.Character;
            if (!Enabled || !check.NativeAvailable || command == null || targetData == null) return null;
            try
            {
                if (command.Id != EsperHooks.D.SketchCommandId || HasBrush(targetData)) return null;
                Hooks.NoteOnce("sketch-brush", () => $"[sketch] Sketch off for {targetData.Name}: no brush (BNW)");
                return false;
            }
            catch (Exception e) { Hooks.WarnOnce("CommandWeapons.Sketch", e); }
            return null;
        }

        // Check once a save is loaded: the game's own IsAvailable for Sketch, per party member
        // (null while no characters are loaded).
        internal static string SketchCheck()
        {
            var d = EsperHooks.D;
            if (!Enabled || d.SketchCommandId == 0) return "[sketch] check: off";
            // a log-only check polled from BnwRunner: while a save loads the game rebuilds the roster, and
            // cloning it then throws ("Collection was modified"): try again on the next poll
            Il2CppSystem.Collections.Generic.List<Last.Data.User.OwnedCharacterData> owned;
            try { owned = Last.Management.UserDataManager.Instance()?.GetOwnedCharactersClone(false); }
            catch (Exception) { return null; }
            if (owned == null || owned.Count == 0) return null;
            var data = Serial.ProviderManager.Instance?.CommandAvailableProvider?.serialData
                ?.TryCast<Serial.FF6.Management.CommandAvailableData>();
            var command = Last.Data.Master.MasterManager.Instance?.GetData<Last.Data.Master.Command>(d.SketchCommandId);
            if (data == null || command == null) return null;
            var parts = new System.Collections.Generic.List<string>();
            foreach (var c in owned)
            {
                if (c == null || parts.Count >= 6) continue;
                bool ok = data.IsAvailable(c, command, null, null);
                parts.Add($"{c.Name} {(HasBrush(c) ? "brush" : "no brush")} -> {(ok ? "on" : "off")}");
            }
            return $"[sketch] check (command {d.SketchCommandId}, {d.Brushes.Length} brushes): {string.Join("; ", parts)}";
        }

        // Returns one log line once every list is handled, null while the providers aren't loaded.
        internal static string Apply()
        {
            var d = EsperHooks.D;
            if (!Enabled || d.CommandWeapons.Count == 0) return "[weapons] Runic/Bushido: the game's own lists";
            var notes = new List<string>();
            foreach (var kv in d.CommandWeapons)
            {
                var change = SnesCommandWeapons.Replace(kv.Key, kv.Value.Bnw, kv.Value.Vanilla, out var now);
                if (change == CommandWeaponListResult.Unavailable) return null;
                notes.Add(change switch
                {
                    CommandWeaponListResult.Replaced => $"{kv.Key} BNW's {kv.Value.Bnw.Length} (was vanilla's {now.Length})",
                    CommandWeaponListResult.Unexpected => $"{kv.Key} unknown list ({now.Length}: {string.Join(",", now)}), left alone",
                    _ => $"{kv.Key} BNW's {now.Length}",
                });
            }
            return "[weapons] " + string.Join("; ", notes);
        }
    }
}
