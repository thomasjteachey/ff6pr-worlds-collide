using System.Linq;
using Last.Data.User;
using PrKit.Ff6;

namespace WorldsCollide.PR
{
    // WC shares the SNES's party-wide techniques between command holders.
    // The kit handles both copies of each character's ability data.
    static class WcSkills
    {
        internal static readonly (int Command, int First, int Last)[] Sets = StartSkills.Sets;
        internal static string LastSync => StartSkills.LastSync;

        internal static bool Knows(OwnedCharacterData c, int id) => StartSkills.Knows(c, id);
        internal static bool Teach(OwnedCharacterData c, int id) => StartSkills.Teach(c, id);
        internal static OwnedCharacterData Holder(int command) => StartSkills.Holders(command).FirstOrDefault();

        public static string Sync()
        {
            StartSkills.Tag = "[wc]";
            StartSkills.Warn = WcRunner.WarnOnce;
            return StartSkills.Sync();
        }
    }
}
