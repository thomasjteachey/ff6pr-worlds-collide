using System.Collections.Generic;
using System.Linq;
using Last.Data.User;
using Last.Management;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    // WC's seed policy for natural magic. The kit reads the game's learning rows and
    // reconciles both ability copies on recruitment and when repairing older saves.
    static class WcSpells
    {
        internal const int First = SnesNaturalMagic.First, Last = SnesNaturalMagic.Last;
        internal const int Scan = 64, Warp = 82;
        internal static readonly Dictionary<int, int[]> BuiltIn = SnesNaturalMagic.BuiltIn;

        internal static bool IsSpell(int id) => SnesNaturalMagic.IsSpell(id);

        internal static HashSet<int> Natural(OwnedCharacterData c, int level)
        {
            var spells = SnesNaturalMagic.Natural(c, level, out var learner, out var cureRow);
            // Old seeds omitted Terra's level-1 Cure row because the PR built it in.
            var s = WcSeeds.Active;
            if (c != null && c.characterStatusId == 1 && s != null && !s.NaturalLv1 && learner && !cureRow &&
                !s.Flags.Split(' ').Contains("-rns1")) spells.Add(31);
            return spells;
        }

        internal static HashSet<int> Granted()
        {
            var set = new HashSet<int>();
            var s = WcSeeds.Active;
            if (s == null) return set;
            var flags = s.Flags.Split(' ');
            if (flags.Contains("-scan")) set.Add(Scan);
            if (flags.Contains("-warp")) set.Add(Warp);
            if (WcObjectives.Completed("Learn Spells")) set.UnionWith(s.SpellTable);
            return set;
        }

        internal static string Recruit(int statusId)
        {
            var c = UserDataManager.Instance()?.OwnedCharacterList?.ToArray()
                .FirstOrDefault(x => x != null && x.characterStatusId == statusId);
            if (c == null || c.OwnedAbilityList == null) return "";
            SnesNaturalMagic.Tag = "[wc]";
            int level = c.Parameter.ConfirmedLevel();
            return SnesNaturalMagic.Recruit(c, level, Natural(c, level), Granted());
        }

        internal static string RepairBuiltIns()
        {
            if (WcSeeds.Active == null) return "";
            SnesNaturalMagic.Tag = "[wc]";
            return SnesNaturalMagic.RepairBuiltIns(WcEvents.IsRecruited,
                c => Natural(c, c.Parameter.ConfirmedLevel()), Granted);
        }
    }
}
