using System;
using HarmonyLib;
using Last.Management;

namespace BraveNewWorld.PR
{
    // BNW's added scenes (tools/port_bnw_added_scenes.py, bnw-scenes 2026-11-20): harness commands their
    // headless tests need, so a test pays a fee or checks a gift at once instead of playing to it.
    //   gil [amount]            the party's gil (set it: the game's own OwnedItemClient AddGil / RemoveGil)
    //   partypick <in> <out>    the next party menu a script opens (SysCall パーティ編成：１パーティ =
    //                           SystemCall.Current.OrganizeOneParty) is stood in for: character <in> (status
    //                           id, owned) takes <out>'s place in the party, and the menu closes. A headless
    //                           run can't work the menu (WC's tests stand in the same way). Patched on first
    //                           use, so a player's game never has it.
    // Test runs only (the harness); they never save.
    static class SceneTests
    {
        static int pickIn = -1, pickOut = -1;
        static bool patched;
        internal static int Picks;

        public static void Register()
        {
            PrKit.Harness.Register("gil", Gil, "gil [amount]: the party's gil (set it to amount)");
            PrKit.Harness.Register("partypick", PartyPick, "partypick <in> <out>: the next party menu stood in for: " +
                "character <in> (status id) takes <out>'s place; 'partypick' alone: menus opened so far");
            PrKit.Harness.Register("operaparty", OperaParty, "operaparty [status ids]: the next opera party menu (SysCall " +
                "パーティ編成：オペラ入場) closes with the party kept and these characters added to its empty slots; 'operaparty' again: menus stood in for");
        }

        static bool operaPatched, operaArmed;
        static int operaPicks;
        static int[] operaFill = new int[0];

        // Zozo's sc_e_0307_1 opens the opera party menu (SystemCall.Current.OrganizeEnterOperaParty) before
        // its unequip SysCalls; a headless run can't work that menu, so this closes it with the party unchanged.
        static string OperaParty(string[] a)
        {
            if (!operaPatched)
            {
                var m = AccessTools.Method(typeof(Last.Interpreter.Instructions.SystemCall.Current), "OrganizeEnterOperaParty");
                if (m == null) return "error: no SystemCall.Current.OrganizeEnterOperaParty";
                new Harmony("bnw.scenetests.operaparty").Patch(m, prefix: new HarmonyMethod(typeof(SceneTests), nameof(Opera_Prefix)));
                operaPatched = true;
            }
            var fill = new System.Collections.Generic.List<int>();
            foreach (var x in a) { if (!int.TryParse(x, out int sid)) return "error: operaparty [status ids to add]"; fill.Add(sid); }
            operaFill = fill.ToArray();
            operaArmed = true;
            return $"operaparty: next opera menu stood in for ({operaPicks} so far), adding [{string.Join(" ", operaFill)}]";
        }

        public static bool Opera_Prefix(ref int __result)
        {
            if (!BnwGate.Active) return true;
            if (!PrKit.Harness.Active || !operaArmed) return true;
            operaArmed = false;
            operaPicks++;
            // the menu picks the opera party; a player's picks go into the empty slots (Zozo's walk-off moves
            // Cyan, Edgar, Sabin and Gau as NPCs, so a test adds others)
            var added = new System.Collections.Generic.List<string>();
            try
            {
                var udm = UserDataManager.Instance();
                var list = udm?.corpsList;
                var owned = udm?.OwnedCharacterList;
                if (list != null && owned != null)
                {
                    var inParty = new System.Collections.Generic.HashSet<int>();
                    for (int i = 0; i < list.Count; i++) if ((int)list[i].Id == 1 && list[i].CharacterId > 0) inParty.Add(list[i].CharacterId);
                    int next = 0;
                    for (int i = 0; i < list.Count && next < operaFill.Length; i++)
                    {
                        if ((int)list[i].Id != 1 || list[i].CharacterId > 0) continue;
                        int want = operaFill[next++];
                        foreach (var o in owned)
                        {
                            if (o == null || o.characterStatusId != want || !o.IsEnableCorps || inParty.Contains(o.Id)) continue;
                            list[i].CharacterId = o.Id;
                            inParty.Add(o.Id);
                            added.Add($"{o.Name}({o.characterStatusId})");
                            break;
                        }
                    }
                }
            }
            catch (Exception e) { Plugin.L.LogWarning($"[scenes test] opera party fill: {e.Message}"); }
            Plugin.L.LogInfo("[scenes test] opera party menu stood in for: party kept" +
                             (added.Count > 0 ? $", empty slots filled with {string.Join(", ", added)}" : ""));
            __result = 0;
            return false;
        }

        static string Gil(string[] a)
        {
            var udm = UserDataManager.Instance();
            if (udm == null) return "error: no user data (load or start a game first)";
            if (a.Length > 0)
            {
                if (!int.TryParse(a[0], out int want) || want < 0) return "error: gil [amount]";
                try
                {
                    int now = udm.OwendGil;
                    var items = new OwnedItemClient();
                    if (want > now) items.AddGil(want - now);
                    else if (want < now) items.RemoveGil(now - want);
                }
                catch (Exception e) { return $"error: {e.GetType().Name}: {e.Message}"; }
            }
            return $"gil {udm.OwendGil}";
        }

        static string PartyPick(string[] a)
        {
            if (a.Length == 0) return $"partypick: {Picks} menu(s) stood in for";
            if (a.Length != 2 || !int.TryParse(a[0], out int pin) || !int.TryParse(a[1], out int pout)) return "error: partypick <in> <out>";
            if (!patched)
            {
                var m = AccessTools.Method(typeof(Last.Interpreter.Instructions.SystemCall.Current), "OrganizeOneParty");
                if (m == null) return "error: no SystemCall.Current.OrganizeOneParty";
                new Harmony("bnw.scenetests.partypick").Patch(m, prefix: new HarmonyMethod(typeof(SceneTests), nameof(Organize_Prefix)));
                patched = true;
            }
            pickIn = pin;
            pickOut = pout;
            return $"partypick: next menu puts {pin} in for {pout}";
        }

        public static bool Organize_Prefix(ref int __result)
        {
            if (!BnwGate.Active) return true;
            if (!PrKit.Harness.Active || pickIn < 0) return true;
            Picks++;
            try
            {
                var list = UserDataManager.Instance()?.corpsList;
                bool selectable = false;
                var owned = UserDataManager.Instance()?.OwnedCharacterList;
                if (owned != null) foreach (var o in owned) if (o != null && o.characterStatusId == pickIn && o.IsEnableCorps) selectable = true;
                Plugin.L.LogInfo($"[scenes test] party menu opens: character {pickIn} {(selectable ? "selectable" : "NOT selectable")}");
                int cin = Last.Interpreter.Instructions.SystemCall.Current.GetCharacterIdFromStatusId(pickIn);
                int cout = Last.Interpreter.Instructions.SystemCall.Current.GetCharacterIdFromStatusId(pickOut);
                int at = -1;
                for (int i = 0; list != null && i < list.Count; i++) if (list[i].CharacterId == cout && (int)list[i].Id == 1) at = i;
                if (at >= 0) list[at].CharacterId = cin;
                var lead = UserDataManager.Instance()?.GetPartyMemberData();
                Plugin.L.LogInfo($"[scenes test] party menu stood in for: {pickIn} (id {cin}) in for {pickOut} (id {cout}, slot {at}); " +
                                 $"leader {(lead != null && lead.Count > 0 ? lead[0].characterStatusId : -1)}");
            }
            catch (Exception e) { Plugin.L.LogWarning($"[scenes test] party menu stand-in: {e.Message}"); }
            pickIn = pickOut = -1;
            __result = 0;
            return false;
        }
    }
}
