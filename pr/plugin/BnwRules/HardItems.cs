using System;
using System.Collections.Generic;
using System.Linq;
using BraveNewWorld.Rules;
using HarmonyLib;
using Last.Data.User;
using PassiveProvider = Serial.FF6.Management.PassiveContentProvider;
using Last.Management;
using PrKit.Ff6;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // The PR keys some equipment effects on item ids inside its code (static members such
    // as CalcExecuteCorrection.MagicCorrectionAccessoryIds or SpcialFlagData.NonEncountItemId).
    // BNW gave those effects to other items and reused the slots, so left alone the port
    // would give e.g. "no random encounters" to BNW's Moogle Charm. Each list in
    // bnw_data.json hard_items names the vanilla items it should hold now and BNW's items
    // for that effect. The kit's ItemTables owns the interop (hooks.md "FF6 hard-coded item
    // tables"): it rewrites a static list only if it holds the expected vanilla items (as
    // weapon/armor ids or content ids), and remaps a compile-time constant at a reader it has
    // verified (Dragon Horn, Tintinabar). The encounter relics' constants have no safe reader
    // (BnwEncounters redoes those checks with BNW's items).
    static class HardItems
    {
        internal static bool Enabled = true;
        internal const string Owner = "BNW";
        static BnwData D => EsperHooks.D;
        static Harmony harmony;
        static bool claimed;

        public static void Apply(Harmony h)
        {
            harmony = h;
            var t = typeof(PassiveProvider);
            Hooks.Patch(h, t, "GetExp", typeof(HardItems), postfix: nameof(GetExp_Postfix));
            Hooks.Patch(h, t, "GetGil", typeof(HardItems), postfix: nameof(GetGil_Postfix));
        }

        internal static bool Wears(OwnedCharacterData c, HardItem[] items)
        {
            var equipment = c?.EquipmentData;
            if (equipment == null || items.Length == 0) return false;
            foreach (var it in equipment.Values)
                if (it != null && items.Any(i => i.ContentId == it.ContentId)) return true;
            return false;
        }


        // x2 EXP (Exp. Egg) and x2 gil (Cat Hood): BNW has no item with either, but the PR
        // would still give them to whatever BNW put in those slots (Daryl's Soul).
        static bool Removed(string passive) => D != null && D.Passives.TryGetValue(passive, out var items) && items.Length == 0;

        public static void GetExp_Postfix(PassiveProvider __instance, int baseValue, ref int __result)
        {
            if (!BnwGate.Active) return;
            if (Enabled && __result != baseValue && Removed("exp_x2") && Hooks.IsA<PassiveProvider>(__instance))
            {
                int was = __result;
                Hooks.NoteOnce("exp-x2", () => $"[items] x2 EXP from an old Exp. Egg slot cancelled ({baseValue} -> {was})");
                __result = baseValue;
            }
        }

        public static void GetGil_Postfix(PassiveProvider __instance, int baseValue, ref int __result)
        {
            if (!BnwGate.Active) return;
            if (Enabled && __result != baseValue && Removed("gil_x2") && Hooks.IsA<PassiveProvider>(__instance))
            {
                int was = __result;
                Hooks.NoteOnce("gil-x2", () => $"[items] x2 gil from an old Cat Hood slot cancelled ({baseValue} -> {was})");
                __result = baseValue;
            }
        }

        internal static ItemTable Table(HardList l) => new ItemTable(l.Type, l.Member,
            l.Kind == "dict" ? ItemTableKind.Dict : l.Kind == "array" ? ItemTableKind.Array : ItemTableKind.Id, l.Key,
            l.Vanilla.Select(Ref).ToArray(), l.Bnw.Select(Ref).ToArray());

        static ItemRef Ref(HardItem i) => new ItemRef(i.ItemId, i.ContentId, i.Name);

        // Called every few seconds: claims BNW's tables once, then lets the kit retry lists whose
        // class initialises late (a static constructor can put vanilla's values back).
        internal static void Fix()
        {
            if (!Enabled || D == null) return;
            if (claimed) { ItemTables.Update(); return; }
            claimed = true;
            foreach (var list in D.HardItems)
            {
                if (list.Kind == "dict" && list.Key == null)
                {
                    Plugin.L.LogWarning($"[items] {list.Type}.{list.Member}: a dict list needs a key; left alone");
                    continue;
                }
                ItemTables.Remap(harmony, Owner, Table(list));
            }
        }
    }
}
