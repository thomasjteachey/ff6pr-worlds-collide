using System;
using System.Collections.Generic;
using System.Linq;
using Last.Data.Master;
using Last.Data.User;
using Last.Defaine;
using Last.Management;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> Plan_equipment_max(string name) => new List<(float, Func<bool>)>
        {
            (0f, (Func<bool>)(() =>
            {
                var mm = MasterManager.Instance;
                var who = PartyIds().Select(OwnedChar).FirstOrDefault(c => c?.Parameter != null);
                if (mm == null || who == null) { Check(false, "equipment_max: no master data or party member"); return true; }
                var head = EquipSlotType.Slot4;
                var prior = who.EquipmentData.ContainsKey(head) ? who.EquipmentData[head] : null;
                try
                {
                    OwnedItemData Hat(int armor)
                    {
                        int content = 0;
                        foreach (var c in mm.GetList<Content>().Values)
                            if (c != null && c.TypeId == 3 && c.TypeValue == armor) { content = c.Id; break; }
                        if (content == 0) throw new Exception($"no content for armor {armor}");
                        new OwnedItemClient().AddOwnedItem(content, 1);
                        return UserDataManager.Instance().SearchOwnedItem(content);
                    }
                    void Wear(int armor)
                    {
                        new OwnedCharacterClient().SetEquip(who.Id, head, Hat(armor), false, false);
                        if (who.EquipmentData[head]?.ItemId != armor) throw new Exception($"armor {armor} did not equip");
                    }
                    Wear(30); // no percentage bonus
                    int baseHp = who.Parameter.ConfirmedMaxHp(), baseMp = who.Parameter.ConfirmedMaxMp();
                    int hpEighth = who.Parameter.NaturalMaxHp() / 8, mpEighth = who.Parameter.NaturalMaxMp() / 8;
                    Wear(29); // vanilla function group 213: HP +12.5%
                    int hatHp = who.Parameter.ConfirmedMaxHp(), hatMp = who.Parameter.ConfirmedMaxMp();
                    Wear(28); // vanilla function group 212: MP +12.5%
                    int capHp = who.Parameter.ConfirmedMaxHp(), capMp = who.Parameter.ConfirmedMaxMp();
                    Check(hatHp == baseHp + hpEighth && hatMp == baseMp && capHp == baseHp && capMp == baseMp + mpEighth,
                        $"equipment_max: {who.Name} baseline {baseHp}/{baseMp}, HP hat {hatHp}/{hatMp}, MP hat {capHp}/{capMp}; natural eighths {hpEighth}/{mpEighth}");
                }
                catch (Exception e) { Check(false, "equipment_max: " + e.Message); }
                finally { try { new OwnedCharacterClient().SetEquip(who.Id, head, prior, false, false); } catch { } }
                return true;
            }))
        };
    }
}
