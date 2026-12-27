using HarmonyLib;
using Last.Battle;
using Last.Data.User;
using PrKit;
using PrKit.Ff6;

namespace BraveNewWorld.PR
{
    static class MagitekMenu
    {
        internal static void Apply(Harmony harmony) =>
            Hooks.Patch(harmony, typeof(BattleStatusControl), nameof(BattleStatusControl.CreateBattlePlayerData),
                typeof(MagitekMenu), prefix: nameof(BeforePlayer),
                args: new[] { typeof(BattleSpriteEntity), typeof(OwnedCharacterData), typeof(Corps), typeof(int) });

        // The native armor menu reads owned abilities from the character. Those can still
        // contain all its original beams after the data porter removes them from the command group.
        public static void BeforePlayer(OwnedCharacterData __1)
        {
            if (!BnwGate.Active) return;
            try
            {
                StartSkills.Forget(__1, id => id >= 219 && id <= 225 && id != 222);
            }
            catch (System.Exception e)
            {
                Hooks.WarnOnce("MagitekMenu.BeforePlayer", e);
            }
        }
    }
}
