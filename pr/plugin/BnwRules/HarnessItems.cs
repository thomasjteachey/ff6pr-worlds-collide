using System.Collections.Generic;
using Last.Data.Master;
using Last.Management;
using Last.Map;
using Harness = PrKit.Harness;

namespace BraveNewWorld.PR
{
    // Harness helpers for item and EXP checks (QA bnw-gaps-a, 2026-11-21): give items by PR item id, and print each
    // character's level, EXP and the EXP table's total for the next level. Memory only: test runs never save.
    static class HarnessItems
    {
        public static void Register()
        {
            Harness.Register("bnwdual", Dual, "bnwdual <party index 0-3> <PR weapon A> <PR weapon B>: equip A in hand 1, then B in " +
                "hand 2 through the game's equip call, and print both hands and HasTwoSwordStyle (memory only)");
            Harness.Register("bnwgive", Give, "bnwgive <PR item id> [count]: add that item to the inventory (memory only)");
            Harness.Register("exp", Exp, "exp: each party member's level, EXP and the EXP table's total for the next level");
            Harness.Register("bnwhurt", a => Hurt(), "bnwhurt: every party member to 1 HP and 0 MP (memory only), for heal checks (QA recovery points)");
            Harness.Register("bnwhp", a => Hp(), "bnwhp: each party member's HP and MP");
            Harness.Register("bnwunit", UnitMax, "bnwunit <p<n>|e<n>> <hp> <mp>: a fighter's HP and MP, raising its max to them " +
                "(the kit's unithp stops at the max: a monster with 0 max MP can't be given MP to cast with; bnw-runic)");
            RecoveryPoints.RegisterHarness();
            Harness.Register("bnwability", Ability, "bnwability <party index> +<id>|-<id>: add or remove an equipment ability "+
                "(e.g. 253 Offering) on that member (memory only; a battle's fighter reads the same data)");
            Harness.Register("bnwnpcs", a => Npcs(), "bnwnpcs: the current map's NPCs: entity id, action (2 runs the script, 4 only " +
                "talks), script id, message key (QA: Bob's cabin NPC must be action 2 with script 9963)");
            Harness.Register("bnwsave", a => SavePoint(), "bnwsave: the leader's position and the game's save-point / save-menu " +
                "permission (FieldMapProvisionInformation), for BNW's added save points");
            Harness.Register("bnwfocus", Focus, "bnwfocus <field entity id>: stage the party at an existing map entity for a background scene capture (memory only)");
            Harness.Register("bnwequip", Equip, "bnwequip <party index 0-3> <PR weapon id> [hand slot 1|2]: put that weapon in the " +
                "member's hand (given first if not owned; memory only), for weapon-effect checks (QA bnw-weapons)");
            Harness.Register("bnwesper", EquipEsper, "bnwesper <party index 0-3> <esper content id|0>: put that esper on the member, past BNW's " +
                "own equip limits (memory only), for the espers' damage bonuses");
            Harness.Register("bnwattack", _ => Attack(), "bnwattack: total and per-hand Attack for the current party");
            Harness.Register("bnwhorn", a =>
            {
                if (a.Length > 0) RelicRules.ForceBounce = a[0] == "bounce" ? true : a[0] == "none" ? false : (bool?)null;   // (no argument: report only)
                return $"bnwhorn: Dragon Horn extra jump {(RelicRules.ForceBounce == null ? "rolled (25%)" : RelicRules.ForceBounce.Value ? "forced" : "never")}; " +
                       $"checks {RelicRules.HornChecks}, extra jumps queued {RelicRules.HornQueued}, landed {RelicRules.HornLanded} ({RelicRules.HornLast}); " +
                       $"extra jumps landed at once so far: {WaitGauge.ExtraJumps}, airborne targets checked/dropped/re-aimed: " +
                       $"{PrKit.Ff6.AirborneTargets.Seen}/{PrKit.Ff6.AirborneTargets.Dropped}/{PrKit.Ff6.AirborneTargets.Reaimed}; last checked: {PrKit.Ff6.AirborneTargets.Last}";
            }, "bnwhorn [bounce|none|roll]: force or forbid the Dragon Horn's extra jump (test only); counts of the jump fixes");
        }

        static string Attack()
        {
            var parts = new List<string>();
            void Add(string name, Last.Data.CharacterParameterBase parameter)
            {
                var p = parameter?.TryCast<Last.Data.PlayerCharacterParameter>();
                if (p == null) return;
                int right = p.GetArmConfirmedAttack(Last.Battle.BattleActData.ArmType.Right);
                int left = p.GetArmConfirmedAttack(Last.Battle.BattleActData.ArmType.Left);
                parts.Add($"{name} Attack {p.ConfirmedAttack()} (right {right}, left {left})");
            }
            var battle = Last.Battle.BattlePlugManager.Instance();
            if (battle?.IsBattle() == true)
                foreach (var unit in battle.GetPlayerUnits()) Add(Harness.Who(unit), unit?.BattleUnitDataInfo?.Parameter);
            else
                foreach (var c in Members()) Add(c.Name, c.Parameter);
            return "bnwattack: " + string.Join("; ", parts);
        }

        static string SavePoint()
        {
            var player = UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController?.player;
            var field = FieldMapProvisionInformation.Instance;
            if (player == null || field == null) return "error: no field player";
            var p = player.GetEntityPosition();
            return $"bnwsave: position ({p.x:0.#},{p.y:0.#}); on point {field.IsSavePoint()}; can save {field.CanSave()}";
        }

        static string Focus(string[] a)
        {
            if (a.Length != 1 || !int.TryParse(a[0], out int id)) return "error: bnwfocus <field entity id>";
            var fc = UnityEngine.Object.FindObjectOfType<FieldMap>()?.fieldController;
            var target = fc?.GetFieldEntity(id);
            var player = fc?.player;
            if (player == null || target == null) return $"error: field player or entity {id} unavailable";
            var before = player.GetEntityPosition();
            var at = target.GetEntityPosition();
            player.OverwriteEntityPosition(target);
            return $"bnwfocus: party {before.x:0.#},{before.y:0.#} -> entity {id} at {at.x:0.#},{at.y:0.#}";
        }

        // the party's own data (UserDataManager's list, not the clones)
        static List<Last.Data.User.OwnedCharacterData> Members()
        {
            var udm = UserDataManager.Instance();
            var party = udm?.GetPartyMemberData();
            var all = udm?._OwnedCharacterList_k__BackingField;
            var out_ = new List<Last.Data.User.OwnedCharacterData>();
            if (party == null || all == null) return out_;
            foreach (var p in party)
                if (p != null)
                    foreach (var o in all)
                        if (o != null && o.Id == p.Id) { out_.Add(o); break; }
            return out_;
        }

        static string Hp()
        {
            var parts = new List<string>();
            foreach (var o in Members())
            {
                var p = o.Parameter;
                if (p == null) continue;
                parts.Add($"{o.Name} HP {p.CurrentHP}/{p.ConfirmedMaxHp()} MP {p.CurrentMP}/{p.ConfirmedMaxMp()}");
            }
            return parts.Count == 0 ? "error: no party" : "hp: " + string.Join("; ", parts);
        }

        static string UnitMax(string[] a)
        {
            if (a.Length < 3 || a[0].Length < 2 || !int.TryParse(a[0].Substring(1), out int i) || !int.TryParse(a[1], out int hp) ||
                !int.TryParse(a[2], out int mp)) return "error: bnwunit <p<n>|e<n>> <hp> <mp>";
            var bm = Last.Battle.BattlePlugManager.Instance();
            if (bm == null || !bm.IsBattle()) return "error: not in a battle";
            var units = new List<Last.Battle.BattleUnitData>();
            if (a[0][0] == 'p') foreach (var u in bm.GetPlayerUnits()) { if (u != null) units.Add(u); }
            else if (a[0][0] == 'e') foreach (var u in bm.GetEnemyUnits()) { if (u != null) units.Add(u); }
            if (i < 0 || i >= units.Count) return $"error: no unit {a[0]}";
            var p = units[i].BattleUnitDataInfo?.Parameter;
            if (p == null) return $"error: {a[0]} has no parameter";
            if (p.BaseMaxHp < hp) p.BaseMaxHp = hp;
            if (p.BaseMaxMp < mp) p.BaseMaxMp = mp;
            p.CurrentHP = hp;
            p.CurrentMP = mp;
            return $"bnwunit: {a[0]} {PrKit.Harness.Who(units[i])} HP {p.CurrentHP}/{p.ConfirmedMaxHp()} MP {p.CurrentMP}/{p.ConfirmedMaxMp()}";
        }

        static string Npcs()
        {
            var parts = new List<string>();
            try
            {
                int map = UserDataManager.Instance()?.CurrentMapId ?? -1;
                foreach (var e in UnityEngine.Object.FindObjectsOfType<Last.Entity.Field.FieldEntity>())
                {
                    var p = e?.Property;
                    if (p == null || p.ObjectType != 6) continue;
                    var t = p.TryCast<PropertyTalk>();
                    var ev = p.TryCast<Last.Map.PropertyEvent>();
                    parts.Add($"{p.EntityId}: action {(ev != null ? ev.ActionId : -1)} script {(ev != null ? ev.ScriptId : 0)} msg {t?.MessageKey ?? "-"}");
                }
                return $"npcs on map {map}: " + (parts.Count == 0 ? "none" : string.Join("; ", parts));
            }
            catch (System.Exception ex) { return "error: " + ex.Message; }
        }

        static string Ability(string[] a)
        {
            var ms = Members();
            if (a.Length < 2 || !int.TryParse(a[0], out int i) || i < 0 || i >= ms.Count || a[1].Length < 2 ||
                !int.TryParse(a[1].Substring(1), out int id)) return "error: bnwability <party index> +<id>|-<id>";
            var list = ms[i].EquipmentAbilitys;
            if (list == null) return "error: no equipment abilities";
            if (a[1][0] == '+') { if (!list.Contains(id)) list.Add(id); }
            else list.Remove(id);
            return $"bnwability: {ms[i].Name} {(list.Contains(id) ? "has" : "lacks")} equipment ability {id}";
        }

        static string Hurt()
        {
            foreach (var o in Members())
            {
                var p = o.Parameter;
                if (p == null) continue;
                p.CurrentHP = 1;
                p.CurrentMP = 0;
            }
            return "bnwhurt: " + Hp();
        }

        // the member's own data (UserDataManager's list, not GetOwnedCharactersClone's copies), so a battle started next
        // builds its parameters with the weapon
        // the user's Deck, 2026-11-22: a second Boomerang in the other hand took the first one off. Equips weapon A
        // then weapon B the way the equip menu does (OwnedCharacterClient.SetEquip by character id: the path whose
        // SetEquip#b1da50 empties the other hand unless HasTwoSwordStyle), and reports both hands and the flag
        static string Dual(string[] a)
        {
            if (a.Length < 3 || !int.TryParse(a[0], out int idx) || !int.TryParse(a[1], out int wa) || !int.TryParse(a[2], out int wb))
                return "error: bnwdual <party index 0-3> <PR weapon A> <PR weapon B>";
            var udm = UserDataManager.Instance();
            var mm = MasterManager.Instance;
            if (udm == null || mm == null) return "error: no save loaded";
            var party = udm.GetPartyMemberData();
            if (party == null || idx < 0 || idx >= party.Count || party[idx] == null) return $"error: no party member {idx}";
            Last.Data.User.OwnedCharacterData member = null;
            var all = udm._OwnedCharacterList_k__BackingField;
            if (all != null) foreach (var o in all) if (o != null && o.Id == party[idx].Id) { member = o; break; }
            if (member == null) return "error: member not in the owned list";
            Last.Data.User.OwnedItemData Owned(int weapon)
            {
                int cid = -1;
                foreach (var ct in mm.GetList<Content>().Values)
                    if (ct != null && ct.TypeId == 2 && ct.TypeValue == weapon) { cid = ct.Id; break; }
                if (cid < 0) return null;
                new OwnedItemClient().AddOwnedItem(cid, 2);
                return udm.SearchOwnedItem(cid);
            }
            string Hands()
            {
                var eq = member.EquipmentData;
                int W(Last.Defaine.EquipSlotType s) => eq != null && eq.ContainsKey(s) && eq[s]?.Weapon != null ? eq[s].Weapon.Id : 0;
                var eqa = member.EquipmentAbilitys;
                var ids = new List<string>();
                if (eqa != null) foreach (var x in eqa) ids.Add(x.ToString());
                int t12 = 0, n = 0;
                var own = member.OwnedAbilityList;
                var equipOwned = new List<int>();   // the equipment abilities the game really keeps (240-299)
                if (own != null) foreach (var o in own)
                {
                    n++;
                    if (o?.Ability != null && o.Ability.TypeId == 12) t12++;
                    if (o?.Ability != null && o.Ability.Id >= 240 && o.Ability.Id < 300) equipOwned.Add(o.Ability.Id);
                }
                equipOwned.Sort();
                return $"hand1 {W(Last.Defaine.EquipSlotType.Slot1)} hand2 {W(Last.Defaine.EquipSlotType.Slot2)} dual {member.HasTwoSwordStyle} " +
                       $"grip {member.HasTwohand}, has 251/252/253 {PrKit.Ff6.EquipAbilitySlots.Has(member, 251)}/" +
                       $"{PrKit.Ff6.EquipAbilitySlots.Has(member, 252)}/{PrKit.Ff6.EquipAbilitySlots.Has(member, 253)} (equip abilities [{string.Join(" ", ids)}], owned equip abilities [{string.Join(" ", equipOwned)}], " +
                       $"owned abilities {n}, type 12: {t12})";
            }
            var ia = Owned(wa);
            var ib = Owned(wb);
            if (ia == null || ib == null) return $"error: no content for weapon {(ia == null ? wa : wb)}";
            var client = new OwnedCharacterClient();
            string start = Hands();
            client.SetEquip(member.Id, Last.Defaine.EquipSlotType.Slot1, ia, false, false);
            string first = Hands();
            bool refresh = a.Length > 3 && a[3] == "refresh";
            if (refresh) member.UpdateEquipParameter();
            string firstR = refresh ? Hands() : "-";
            client.SetEquip(member.Id, Last.Defaine.EquipSlotType.Slot2, ib, false, false);
            string line = $"bnwdual {member.Name} {wa}+{wb}: start {start}; after A {first}; refreshed {firstR}; after B {Hands()}";
            Plugin.L.LogInfo("[equip] " + line);
            return line;
        }

        static string EquipEsper(string[] a)
        {
            if (a.Length != 2 || !int.TryParse(a[0], out int index) || !int.TryParse(a[1], out int esper)) return "error: bnwesper <party index 0-3> <esper content id|0>";
            var members = Members();
            if (index < 0 || index >= members.Count) return $"error: no party member {index}";
            int was = members[index].MagicStoneId;
            members[index].MagicStoneId = esper;
            return $"bnwesper: {members[index].Name} esper {was} -> {members[index].MagicStoneId}";
        }

        static string Equip(string[] a)
        {
            // "a<id>": a piece of armor (content type 3) in that equip slot (1-6; a shield goes in hand slot 2), e.g. the
            // Flame Shield's fire absorb for the Runic element check (bnw-runic)
            bool armor = a.Length > 1 && a[1].StartsWith("a");
            if (a.Length < 2 || !int.TryParse(a[0], out int idx) || !int.TryParse(armor ? a[1].Substring(1) : a[1], out int weapon))
                return "error: bnwequip <party index 0-3> <PR weapon id | a<PR armor id>> [slot]";
            int slot = a.Length > 2 && int.TryParse(a[2], out int s) && s >= 1 && s <= (armor ? 6 : 2) ? s : 1;
            var udm = UserDataManager.Instance();
            var mm = MasterManager.Instance;
            if (udm == null || mm == null) return "error: no save loaded";
            int contentId = -1;
            foreach (var ct in mm.GetList<Content>().Values)
                if (ct != null && ct.TypeId == (armor ? 3 : 2) && ct.TypeValue == weapon) { contentId = ct.Id; break; }
            if (contentId < 0) return $"error: no content for weapon {weapon}";
            var party = udm.GetPartyMemberData();
            if (party == null || idx < 0 || idx >= party.Count || party[idx] == null) return $"error: no party member {idx}";
            int charId = party[idx].Id;
            Last.Data.User.OwnedCharacterData member = null;
            var all = udm._OwnedCharacterList_k__BackingField;
            if (all != null) foreach (var o in all) if (o != null && o.Id == charId) { member = o; break; }
            if (member == null) return $"error: member {charId} not in the owned list";
            var item = udm.SearchOwnedItem(contentId);
            if (item == null)
            {
                new OwnedItemClient().AddOwnedItem(contentId, 1);
                item = udm.SearchOwnedItem(contentId);
            }
            if (item == null) return $"error: weapon {weapon} (content {contentId}) not in the inventory after giving it";
            // armor through the equip menu's call (a dictionary write left the Flame Shield's fire absorb off in battle)
            if (armor) new OwnedCharacterClient().SetEquip(member.Id, (Last.Defaine.EquipSlotType)slot, item, false, false);
            else member.EquipmentData[(Last.Defaine.EquipSlotType)slot] = item;
            var eq = member.EquipmentData;
            var equipSlot = (Last.Defaine.EquipSlotType)slot;
            int actual = eq != null && eq.ContainsKey(equipSlot) ? eq[equipSlot]?.ItemId ?? 0 : 0;
            return $"bnwequip: {member.Name} holds {(armor ? "armor" : "weapon")} {weapon} (content {contentId}) in slot {slot}; " +
                   $"actual item {actual}, HP/MP {member.Parameter?.ConfirmedMaxHp()}/{member.Parameter?.ConfirmedMaxMp()}";
        }

        static string Give(string[] a)
        {
            // "w<id>": a weapon (content type 2) instead of an item (type 1), e.g. a spare sword for the battle equip change
            int type = a.Length > 0 && a[0].StartsWith("w") ? 2 : 1;
            if (a.Length < 1 || !int.TryParse(type == 2 ? a[0].Substring(1) : a[0], out int item)) return "error: bnwgive <PR item id | w<weapon id>> [count]";
            int count = a.Length > 1 && int.TryParse(a[1], out int c) ? c : 1;
            var mm = MasterManager.Instance;
            if (mm == null) return "error: no master data";
            foreach (var ct in mm.GetList<Content>().Values)
                if (ct != null && ct.TypeId == type && ct.TypeValue == item)
                {
                    new OwnedItemClient().AddOwnedItem(ct.Id, count);
                    return $"bnwgive: {(type == 2 ? "weapon" : "item")} {item} (content {ct.Id}) x{count}";
                }
            return $"error: no content for item {item}";
        }

        static string Exp(string[] a)
        {
            var udm = UserDataManager.Instance();
            var mm = MasterManager.Instance;
            if (udm == null || mm == null) return "error: no save loaded";
            var total = new Dictionary<int, int>();
            foreach (var kv in mm.GetList<ExpTable>())
                if (kv.Value != null && kv.Value.GroupId == 1) total[kv.Value.Lv] = kv.Value.TotalExp;
            var parts = new List<string>();
            var party = udm.GetOwnedCharactersClone(false);
            if (party == null) return "error: no party";
            foreach (var o in party)
            {
                if (o == null) continue;
                int lv = o.Parameter?.BaseLevel ?? 0;
                int next = total.TryGetValue(lv + 1, out int t) ? t : -1;
                parts.Add($"{o.Name} Lv {lv} EXP {o.CurrentExp} next at {next}");
            }
            return "exp: " + string.Join("; ", parts) + $" | table lv2 {(total.TryGetValue(2, out int l2) ? l2 : -1)}";
        }
    }
}
