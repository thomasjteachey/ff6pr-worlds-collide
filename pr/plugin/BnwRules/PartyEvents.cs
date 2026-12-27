using System;
using System.Collections.Generic;
using System.Linq;
using Last.Defaine;
using Last.Management;
using Harness = PrKit.Harness;

namespace BraveNewWorld.PR
{
    // QA for BNW's party events (tools/port_bnw_party_events.py, batch C of the readme audit, 2026-11-21): the events
    // themselves are the port's (the PR's own SysCalls "控えメンバーの装備を外す", "最強装備：ティナ/エドガー" and
    // ShopCalls' "BNW:unequip 4"; Shadow's battle-end lottery taken out of the battle scripts), so this file only adds
    // a harness readout of everyone's gear, and a way to strip some first:
    //   bnwgear                 each character the game has (status ids 1-14): party (P), roster but not in the party
    //                           (R) or neither (-), and the content id in each equipment slot (1-6)
    //   bnwgear strip <ids>     those characters' equipment back to the bag first (the game's own
    //                           OwnedCharacterClient.RemoveAllEquip, as the scripts' unequips do), then the readout
    // Test runs only (the harness); they never save. No hooks.
    static class PartyEvents
    {
        static readonly string[] Names = { "", "Terra", "Locke", "Cyan", "Shadow", "Edgar", "Sabin", "Celes", "Strago", "Relm",
                                           "Setzer", "Mog", "Gau", "Gogo", "Umaro" };

        public static void Register()
        {
            Harness.Register("bnwgear", Gear, "bnwgear [strip <status ids>]: each character's place (P party, R roster, - gone) and " +
                "equipment content ids (slots 1-6); strip: those characters unequipped first (memory only)");
            Harness.Register("bnwequiplist", EquipList, "bnwequiplist <party index 0-3> <hand 1|2>: the weapons the equip menu " +
                "offers for that hand (the game's ItemFilters.GetEquipItems over the bag, BNW's spear / dual-wield filter included)");
            Harness.Register("bnwxpgain", XpGain, "bnwxpgain [on|off]: the Config menu's XP Gain row (off = BNW's NoGainz), " +
                "set in memory only (never saved)");
            Harness.Register("bnwjoin", Join, "bnwjoin <status id>: that character joins the party (the game's JoinCharacter; " +
                "guests such as Banon too, whom the kit's story join (1-14) can't add)");
            Harness.Register("bnwshadowwatch", ShadowWatch, "bnwshadowwatch: from now on, log every call of the game's Shadow " +
                "leave lottery (Current.LotSecedeShadow); BNW takes it out of the battle scripts, so a battle should log none");
        }

        // --- batch C play checks (2026-12-18): the spear ban, NoGainz and Shadow's leave need a lever the harness lacked

        static string EquipList(string[] a)
        {
            if (a.Length < 2 || !int.TryParse(a[0], out int idx) || !int.TryParse(a[1], out int hand) || hand < 1 || hand > 2)
                return "error: bnwequiplist <party index 0-3> <hand 1|2>";
            var udm = UserDataManager.Instance();
            if (udm == null) return "error: no save loaded";
            var party = udm.GetPartyMemberData();
            if (party == null || idx < 0 || idx >= party.Count || party[idx] == null) return $"error: no party member {idx}";
            Last.Data.User.OwnedCharacterData member = null;
            var all = udm._OwnedCharacterList_k__BackingField;
            if (all != null) foreach (var o in all) if (o != null && o.Id == party[idx].Id) { member = o; break; }
            if (member == null) return "error: member not in the owned list";
            try
            {
                var slot = hand == 1 ? EquipSlotType.Slot1 : EquipSlotType.Slot2;
                // a copy of the bag: the filter's result is lazy over it, and the game touches the bag meanwhile
                var copy = udm.GetOwnedItemsClone();
                var bag = copy.Cast<Il2CppSystem.Collections.Generic.IEnumerable<Last.Data.User.OwnedItemData>>();
                var offered = ItemFilters.GetEquipItems(bag, slot, member);
                var weapons = new List<string>();
                int n = 0;
                // BNW's filter returns a List: read it by index (walking a List's boxed enumerator through the
                // interop throws "Collection was modified"); the game's own sequence is walked
                var asList = offered?.TryCast<Il2CppSystem.Collections.Generic.List<Last.Data.User.OwnedItemData>>();
                if (asList != null)
                    for (int i = 0; i < asList.Count; i++)
                    {
                        n++;
                        var w = asList[i]?.Weapon;
                        if (w != null && w.TypeId != 2) weapons.Add(w.Id.ToString());
                    }
                else if (offered != null)
                {
                    var items = offered.GetEnumerator();
                    var walk = items.Cast<Il2CppSystem.Collections.IEnumerator>();
                    while (walk.MoveNext())
                    {
                        n++;
                        var w = items.Current?.Weapon;
                        if (w != null && w.TypeId != 2) weapons.Add(w.Id.ToString());
                    }
                }
                var eq = member.EquipmentData;
                int Held(EquipSlotType s) => eq != null && eq.ContainsKey(s) && eq[s]?.Weapon != null ? eq[s].Weapon.Id : 0;
                var line = $"bnwequiplist {member.Name} hand {hand} (hand1 {Held(EquipSlotType.Slot1)} hand2 {Held(EquipSlotType.Slot2)}): " +
                           $"{n} offered, weapons [{string.Join(" ", weapons)}]";
                Plugin.L.LogInfo("[equip] " + line);
                return line;
            }
            catch (Exception e) { return $"error: {e.GetType().Name}: {e.Message}"; }
        }

        static string XpGain(string[] a)
        {
            var e = BattleExtras.NoGainz;
            if (e == null) return "error: BNW's rules aren't on";
            if (a.Length > 0)
            {
                bool on = a[0].Equals("on", StringComparison.OrdinalIgnoreCase);
                e.ConfigFile.SaveOnConfigSet = false;   // a test run saves nothing of the player's
                e.Value = !on;
            }
            var line = $"bnwxpgain: XP Gain {(e.Value ? "off (NoGainz)" : "on")}";
            Plugin.L.LogInfo("[rewards] " + line);
            return line;
        }

        static string Join(string[] a)
        {
            if (a.Length < 1 || !int.TryParse(a[0], out int id) || id < 1) return "error: bnwjoin <status id>";
            try
            {
                Last.Interpreter.Instructions.SystemCall.Current.JoinCharacter(id, -1, (Last.Defaine.User.CorpsId)1, true, true, false);
                var party = UserDataManager.Instance()?.GetPartyMemberData();
                var ids = new List<string>();
                if (party != null) foreach (var m in party) if (m != null) ids.Add(m.characterStatusId.ToString());
                return $"bnwjoin {id}: party status ids [{string.Join(" ", ids)}]";
            }
            catch (Exception e) { return $"error: {e.GetType().Name}: {e.Message}"; }
        }

        static HarmonyLib.Harmony shadowHarmony;
        static int shadowCalls;

        static string ShadowWatch(string[] a)
        {
            if (shadowHarmony == null)
            {
                shadowHarmony = new HarmonyLib.Harmony("bnw.harness.shadowwatch");
                var t = typeof(Last.Interpreter.Instructions.SystemCall.Current);
                if (!PrKit.Hooks.Patch(shadowHarmony, t, "LotSecedeShadow", typeof(PartyEvents), prefix: nameof(LotSecedeShadow_Prefix)))
                    return "error: Current.LotSecedeShadow not patched";
            }
            var line = $"bnwshadowwatch: armed; Shadow leave lottery calls so far {shadowCalls}";
            Plugin.L.LogInfo("[party] " + line);
            return line;
        }

        public static void LotSecedeShadow_Prefix()
        {
            if (!BnwGate.Active) return;
            shadowCalls++;
            Plugin.L.LogInfo($"[party] Shadow leave lottery called ({shadowCalls})");
        }

        static string Name(int id) => id > 0 && id < Names.Length ? Names[id] : "#" + id;

        static string Gear(string[] a)
        {
            var udm = UserDataManager.Instance();
            var all = udm?._OwnedCharacterList_k__BackingField;
            if (udm == null || all == null) return "error: no user data (load or start a game first)";
            var stripped = new List<string>();
            try
            {
                if (a.Length > 0 && a[0].Equals("strip", StringComparison.OrdinalIgnoreCase))
                {
                    var want = a.Skip(1).Select(x => int.TryParse(x, out var v) ? v : 0).Where(v => v > 0).ToList();
                    var client = new OwnedCharacterClient();
                    foreach (var o in all)
                        if (o != null && want.Contains(o.characterStatusId)) { client.RemoveAllEquip(o.Id); stripped.Add(Name(o.characterStatusId)); }
                }
                var party = new HashSet<int>();
                var members = udm.GetPartyMemberData();
                if (members != null) foreach (var p in members) if (p != null) party.Add(p.Id);
                var roster = new HashSet<int>();
                var clone = udm.GetOwnedCharactersClone(false);
                if (clone != null) foreach (var c in clone) if (c != null) roster.Add(c.Id);
                var rows = new List<string>();
                foreach (var o in all)
                {
                    if (o == null || o.characterStatusId < 1 || o.characterStatusId > 14) continue;
                    string where = party.Contains(o.Id) ? "P" : roster.Contains(o.Id) ? "R" : "-";
                    var eq = o.EquipmentData;
                    var slots = new List<string>();
                    for (int s = 1; s <= 6; s++)
                    {
                        var slot = (EquipSlotType)s;
                        int id = eq != null && eq.ContainsKey(slot) && eq[slot] != null ? eq[slot].ContentId : 0;
                        slots.Add(id.ToString());
                    }
                    rows.Add($"{Name(o.characterStatusId)}({o.characterStatusId}) {where} [{string.Join(",", slots)}]");
                }
                return (stripped.Count > 0 ? $"stripped {string.Join(", ", stripped)}; " : "") + "bnwgear: " + string.Join("; ", rows);
            }
            catch (Exception e) { return $"error: {e.GetType().Name}: {e.Message}"; }
        }
    }
}
