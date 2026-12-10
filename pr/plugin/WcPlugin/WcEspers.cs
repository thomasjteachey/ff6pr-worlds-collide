using System;
using System.Linq;
using HarmonyLib;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    static class WcEspers
    {
        public static void Patch(Harmony h)
        {
            PrKit.Ff6.SnesEsperEquip.Apply(h, new PrKit.Ff6.SnesEsperEquipMod
            {
                Name = "seed esper restrictions",
                On = () => Plugin.WcMode && !WcBnwRules.On,   // -bnw: BNW's esper users
                CanEquip = CanEquip,
                Rejected = EquipRejected,
            });
            // -bnw: BNW's esper levels replace the level-up bonuses (its EsperHooks)
            SnesEsperBonus.Seed = () => Plugin.WcMode && !WcBnwRules.On ? WcSeeds.Active?.EsperBonus : null;
            SnesEsperBonus.Vanilla = () => Plugin.WcMode && !WcBnwRules.On ? WcSeeds.Active?.EsperBonusVanilla : null;
            SnesEsperBonus.SetText = WcEvents.SetText;
            SnesEsperBonus.Tag = "[wc]";
            SnesEsperBonus.Patch(h, extendedLevels: false);
            var hooks = new PrKit.HookGroup(h, typeof(WcEspers), "esper UI and summoning");
            // The Magic command: WC randomizes only a character's second command (data/commands.py
            // sets commands[1]); Fight, Magic and Item stay, so every character but Gogo and Umaro
            // has Magic in the SNES and casts (and summons) once they know a spell or hold an
            // esper. The PR's rows give Magic up front only to Terra and Celes and add it on a
            // character's first magicite equip (MagicStoneDetailsControllerBase.EquipMagicStone,
            // never removed), the same thing; that is left as it is. RestoreMagicCommands gives it
            // back where an earlier plugin took it away, and to WC's natural-magic learners
            // (-nm1/-nm2 random), who may never equip magicite.
            // The PR also treats the Magic command as permission to display an esper's learnable
            // spells, so before a character's first equip the list would be empty. Let only this
            // calculation see a temporary Magic command; it is never saved or used in battle.
            hooks.Add(typeof(Serial.FF6.UI.MagicStoneDetailsControllerBase), "CreateLearnigAbilitys",
                prefix: nameof(CreateLearning_Prefix), postfix: nameof(CreateLearning_Postfix));
            hooks.Add(typeof(global::Last.Battle.BattlePlugManager), "IsUsedMagicStoneAbilityInBattle",
                postfix: nameof(Used_Postfix));
            var report = hooks.Apply();
            if (!report.Success) Plugin.L.LogWarning($"[wc] {report.RequiredFailed} esper hooks unavailable");
        }

        internal static bool HasCommand(global::Last.Data.User.OwnedCharacterData c, int id)
        {
            if (c?.CommandList == null) return false;
            foreach (var command in c.CommandList)
                if (command != null && command.Id == id) return true;
            return false;
        }

        public static void CreateLearning_Prefix(global::Last.Data.User.OwnedCharacterData __0,
                                                  out global::Last.Data.Master.Command __state)
        {
            var characterData = __0;
            __state = null;
            if (!Plugin.WcMode || characterData?.CommandList == null || HasCommand(characterData, 7) || HasCommand(characterData, 31)) return;
            try
            {
                var masters = global::Last.Data.Master.MasterManager.Instance;
                var magic = masters?.GetData<global::Last.Data.Master.Command>(7);
                if (magic == null) return;
                characterData.CommandList.Add(magic);
                __state = magic;
            }
            catch (Exception e) { WcRunner.WarnOnce("esper-learning-command", e); }
        }

        public static void CreateLearning_Postfix(global::Last.Data.User.OwnedCharacterData __0,
                                                   global::Last.Data.Master.Command __state)
        {
            var characterData = __0;
            if (__state == null || characterData?.CommandList == null) return;
            try { characterData.CommandList.Remove(__state); }
            catch (Exception e) { WcRunner.WarnOnce("esper-learning-command-remove", e); }
        }

        // a spell (PR abilities 31-84: the 54 of SNES 0-53) learned to 100%
        internal static bool KnowsSpell(global::Last.Data.User.OwnedCharacterData c)
        {
            var list = c?.OwnedAbilityList;
            if (list == null) return false;
            foreach (var a in list)
                if (a?.Ability != null && a.Ability.Id >= 31 && a.Ability.Id <= 84 && a.SkillLevel >= 100) return true;
            return false;
        }

        // Magic for whoever can use it, as in WC's SNES (see Patch): characters 1-13 (Umaro has no
        // Magic) holding magicite or knowing a spell, without Magic (7) or X-Magic (31). Saves
        // from WC plugin 0.6.0 and earlier had it taken away after every equip (the user's Deck
        // save, 2026-11-12: espers couldn't be summoned). Run every few seconds in the field
        // (WcObjectives.Poll), so natural magic learned in a battle shows up after it.
        internal static int RestoreMagicCommands()
        {
            if (!Plugin.WcMode || WcSeeds.Active == null) return 0;
            var owned = global::Last.Management.UserDataManager.Instance()?.OwnedCharacterList;
            if (owned == null) return 0;
            int restored = 0;
            var who = new System.Collections.Generic.List<int>();
            global::Last.Management.OwnedCharacterClient client = null;
            foreach (var c in owned)
            {
                if (c == null || c.characterStatusId < 1 || c.characterStatusId > 13 || HasCommand(c, 7) || HasCommand(c, 31)) continue;
                if (c.MagicStoneId <= 0 && !KnowsSpell(c)) continue;
                client ??= new global::Last.Management.OwnedCharacterClient();
                client.AddCommand(c.Id, 7);                     // what EquipMagicStone does
                client.UpdateChangeCommandForAccessory(c.Id);
                if (!HasCommand(c, 7) && !HasCommand(c, 31)) continue;
                restored++;
                who.Add(c.characterStatusId);
            }
            if (restored > 0) Plugin.L.LogInfo($"[wc] magicite: Magic command restored for character(s) {string.Join(",", who)} (magicite or spells)");
            return restored;
        }

        // WC's -eer / -eebr (esper restrictions): only the seed's characters may equip an esper
        // (data/espers.py equipable_*); others get a note instead (WcScreen.Toast)
        static bool CanEquip(global::Last.Data.User.OwnedCharacterData c, int contentId)
        {
            var s = WcSeeds.Active;
            return s == null || s.EsperEquip.Count == 0 ||
                   !s.EsperEquip.TryGetValue(contentId, out var who) ||
                   c.characterStatusId > 14 || who.Contains(c.characterStatusId);
        }

        static void EquipRejected(global::Last.Data.User.OwnedCharacterData c, int contentId)
        {
            WcScreen.Toast($"{c.Name} can't equip {WcEvents.ContentName(contentId)} in this seed");
            var s = WcSeeds.Active;
            if (s != null && s.EsperEquip.TryGetValue(contentId, out var who))
                Plugin.L.LogInfo($"[wc] -eer: {c.characterStatusId} can't equip {contentId} (only {string.Join(",", who)})");
        }

        // WC's -ems (esper multi-summon): a character may summon again in the same battle
        public static void Used_Postfix(ref bool __result)
        {
            if (!__result) return;
            var s = WcSeeds.Active;
            if (Plugin.WcMode && s != null && s.Flags.Split(' ').Contains("-ems")) __result = false;
        }
    }
}
