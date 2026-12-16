using System;
using HarmonyLib;
using Last.Battle;
using Last.Data.Master;
using Last.UI;
using Hooks = PrKit.Hooks;

namespace BraveNewWorld.PR
{
    // BNW's Morph has no gauge (c2.asm 308 "always available now", 450 and 894 skip the morph
    // gauge): once Morphed, Terra stays Morphed until she Reverts or the battle ends, and the
    // command can always be used. The PR (decompiled tools/decomp/morph): the Morph command
    // (id 8) needs MagicLearningValue > 7 (CommandAvailableData.IsAvailable), and
    // TranceConditionFunction drains a gauge (MagicLearningValue x 0.5 or x 1) by time unless
    // its isPermanent flag is set (then gauge 100, no drain). Both are switched to BNW's.
    // (Morph's damage multipliers are in BattleFormulas.StatusFactor.)
    static class MorphRules
    {
        internal static bool Enabled = true;
        const int MorphCommand = 8;

        public static void Apply(Harmony h)
        {
            if (!Enabled) return;
            Hooks.Patch(h, typeof(TranceConditionFunction), "Start", typeof(MorphRules), prefix: nameof(Start_Prefix));
            Hooks.Patch(h, typeof(BattleUIManager), nameof(BattleUIManager.UpdateTranceView), typeof(MorphRules),
                prefix: nameof(ShowTranceGauge));
            PrKit.Ff6.SnesCommandAvailability.Register(h, ChooseAvailability);
        }

        // Permanent Morph still sends a full timer to the HUD. Keep the timer hidden and let the
        // game's normal hide/reset calls through when Terra reverts or the battle ends.
        public static bool ShowTranceGauge(bool isEnable)
        {
            if (!BnwGate.Active) return true;
            return !Enabled || !isEnable;
        }

        public static void Start_Prefix(TranceConditionFunction __instance)
        {
            if (!BnwGate.Active) return;
            if (!Enabled || __instance == null) return;
            try
            {
                __instance.isPermanent = true;
                Hooks.NoteOnce("morph-permanent", () => "[morph] Morph without a gauge: lasts until Revert or the battle's end (BNW)");
            }
            catch (Exception e) { Hooks.WarnOnce("MorphRules.Start", e); }
        }

        static bool? ChooseAvailability(PrKit.Ff6.CommandUse check)
        {
            if (!BnwGate.Active) return null;
            var command = check.Command;
            if (!Enabled || check.NativeAvailable || command == null) return null;
            try
            {
                if (command.Id == MorphCommand) return true;
            }
            catch (Exception e) { Hooks.WarnOnce("MorphRules.Available", e); }
            return null;
        }
    }
}
