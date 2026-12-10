using System;
using System.Collections.Generic;
using Last.Data.User;
using Last.Management;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // Older saves: abilities filed under a character's Magic command that aren't magic. A character's abilities are
    // held twice (OwnedAbilityList, and AbilityDictionary: command -> abilities, which the menus read and the save
    // keeps). Ports before 2026-11-28 gave Celes's desperation attack Tornado (ability 234) the PR's Tornado spell's
    // ability group 1 (Magic); a save made then keeps it in her Magic group though the ability is group 0 again, so
    // her Magic list showed Tornado at 0 MP with no description (the user's Deck, 2026-11-28). On the field, outside
    // battle, each Magic-group command's list loses abilities of another group; the owned list keeps them (Tornado
    // stays her desperation attack, ability_random_group 27).
    static class StrayMagic
    {
        const int MagicGroup = 1;   // command.ability_group_id of Magic (7) and its twin 31
        internal static string LastFix = "";

        internal static void Sync()
        {
            try
            {
                var bm = Last.Battle.BattlePlugManager.Instance();
                if (bm != null && bm.IsBattle()) return;
                if (global::PrKit.FieldMaps.Controller == null) return;
                var chars = UserDataManager.Instance()?.OwnedCharacterList;
                if (chars == null) return;
                var notes = new List<string>();
                foreach (var c in chars)
                {
                    var dict = c?.AbilityDictionary;
                    if (dict == null) continue;
                    foreach (var kv in dict)
                    {
                        if (kv.Key == null || kv.Key.AbilityGroupId != MagicGroup || kv.Value == null) continue;
                        var group = kv.Value;
                        for (int i = group.Count - 1; i >= 0; i--)
                        {
                            var ab = group[i]?.Ability;
                            if (ab == null || ab.AbilityGroupId == MagicGroup) continue;
                            notes.Add($"{c.Name}: ability {ab.Id} (group {ab.AbilityGroupId}, type {ab.TypeId}) out of command {kv.Key.Id}");
                            group.RemoveAt(i);
                        }
                    }
                }
                if (notes.Count == 0) return;
                LastFix = string.Join("; ", notes);
                Plugin.L.LogInfo("[magic] older save, non-magic abilities in Magic lists: " + LastFix);
            }
            catch (Exception e) { Hooks.WarnOnce("StrayMagic.Sync", e); }
        }
    }
}
