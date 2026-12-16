using System;
using System.Globalization;
using HarmonyLib;
using Last.Data;
using Last.Management;
using PrKit.Ff6;
using PrKit.Seeds;

namespace WorldsCollide.PR
{
    // WC's reward multipliers (Experience, Magic Points, Gold: -xpm / -mpm / -gpm; WC battle/multipliers.py:
    // each enemy's EXP / gold times the value, after enemy scaling). Where the PR pays a won battle's rewards
    // (BattleController.StartWinResult, tools/decomp/bnw_batchc; tools/decomp/genelate; callers from
    // tools/ghidra/callers.py, 2026-11-21):
    //  gil: SaveGil pays the wallet from BattleAddExpPlug.GetGil; StartWinResult calls GetGil again for the
    //       result (BattleResultProvider.Genelate: the screen's number, nothing paid). Those are GetGil's only
    //       two callers, so -gpm multiplies GetGil's answer (after WcScaling applies -xg) and
    //       the wallet and the screen get the same amount, once. (Genelate's gilValue used to be multiplied:
    //       the screen showed -gpm, the wallet got the plain amount.)
    //  EXP: StartWinResult hands GetExp's answer (its only caller) to Genelate, which pays it (each sharer's
    //       AdditionalExp, then OwnedCharacterClient.SetOwnedCharacter) and shows it: -xpm multiplies
    //       expValue there.
    //  magic points: StartWinResult builds BattleSkillUpInformation(AP = MonsterParty.GetAp, MagicPoint =
    //       MonsterParty.GetValue) and hands it to Genelate, which reads MagicPoint twice: once at its start
    //       for the result's GetMp (the screen's number), which it adds to each sharer's MagicLearningValue
    //       (the morph gauge), and once in each sharer's StatusUpProvider.Execution (an interface call; tools/
    //       decomp/genelate, statusup; Execution decompiled 2026-11-21), which adds learn rate x MagicPoint to
    //       each spell of the equipped esper (OwnedAbility.SkillLevel, to 100). WC (multipliers.py
    //       set_mp_multiplier): the battle's magic points x -mpm, at most 255; the morph gauge gets that / -mpm
    //       (the plain amount unless the 255 cap cut it). So -mpm sets MagicPoint to the morph's amount for
    //       Genelate's own read, to the multiplied amount while each Execution runs, puts it back after, and
    //       the result shows the multiplied amount. (BattleAddExpPlug.GetAp, hooked until 2026-11-21, has no
    //       callers.) -mpm 0: no magic points, the morph gauge as without the flag.
    // -nxppd (both presets): every survivor gets the battle's whole EXP, not a share (the PR splits
    // it between the party, BattleResultData.DistributionExpCount, before working out level-ups:
    // the total is multiplied by that count first).
    static class WcRewards
    {
        static string flagsFor;
        static int xp = 1, mp = 1, gp = 1;
        static bool noDivide;
        internal static string LastSplit = "";
        // the last battle's numbers, for the self-test (WcTest reward_wallet): GetGil's answer before and after
        // -gpm, Genelate's EXP in and out (-xpm, -nxppd) and what its result shows
        internal static int LastGilBase = -1, LastGilPaid = -1, LastExpBase = -1, LastExpPaid = -1, LastSharers = -1,
                            LastResultGil = -1, LastResultExp = -1;
        // (WcTest reward_mp) the battle's magic points, what each esper learning got (and how many times),
        // what the morph gauge's read got, and what the result shows
        internal static int LastMpBase = -1, LastMpPaid = -1, LastMpMorph = -1, LastMpPaidTimes = 0, LastResultMp = -1;
        public static void Patch(Harmony h) => SnesBattleRewards.Apply(h, new BattleRewardMod
        {
            ExperienceTotal = WcScaling.AdjustExperience,
            // -bnw: BNW's reward policy (boss EXP, EP, NoGainz / Veldt gil) first, then the seed's multipliers; the kit's
            // SnesBattleRewards keeps one policy, so BNW's own (BraveNewWorld.PR.BattleRewards.Mod) is asked from here
            GilTotal = gil => AdjustGil(WcBnwRules.On ? BraveNewWorld.PR.BattleRewards.Mod.GilTotal(gil) : gil),
            Prepare = PrepareWithBnw,
            SeparateMagicPoints = true,
            ObserveLearning = ObserveLearning,
        }, gilPriority: Priority.Low);

        static void Refresh()
        {
            var flags = WcSeeds.Active?.Flags ?? "";
            if (flags == flagsFor) return;
            flagsFor = flags;
            xp = mp = gp = 1;
            var v = new FlagValues(WcScreen.Defs);
            v.Parse(flags);
            int Get(string flag) => v.IsOn(flag) && v.Values(flag).Count > 0 && int.TryParse(v.Values(flag)[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 1;
            xp = Get("-xpm");
            mp = Get("-mpm");
            gp = Get("-gpm");
            noDivide = v.IsOn("-nxppd");
            Plugin.L.LogInfo($"[wc] reward multipliers: EXP x{xp}, magic points x{mp}, gil x{gp}{(noDivide ? ", EXP not split" : "")}");
        }

        // the seed's -gpm / -xpm (1 outside a WC game), for the self-test's expected amounts
        internal static int GilMultiplier { get { if (!Plugin.WcMode || WcSeeds.Active == null) return 1; Refresh(); return gp; } }
        internal static int ExpMultiplier { get { if (!Plugin.WcMode || WcSeeds.Active == null) return 1; Refresh(); return xp; } }
        internal static bool ExpNotSplit { get { if (!Plugin.WcMode || WcSeeds.Active == null) return false; Refresh(); return noDivide; } }
        internal static int MpMultiplier { get { if (!Plugin.WcMode || WcSeeds.Active == null) return 1; Refresh(); return mp; } }

        // WC's magic points for a battle's base amount b with -mpm m (multipliers.py: b x m, at most 255; the
        // flag left out (1): the game's amount) and what the morph gauge gets (that / m; -mpm 0: the plain amount)
        internal static int MpPaid(int b, int m) => m == 1 ? b : m <= 0 || b <= 0 ? 0 : (int)Math.Min(255L, (long)b * m);
        internal static int MpMorph(int b, int m) => m == 1 || m <= 0 ? b : MpPaid(b, m) / m;

        // the characters the PR splits a battle's EXP between: the result's targets (the battle
        // passes the ones still standing; Genelate divides by their count, DistributionExpCount)
        internal static int Sharers(Il2CppSystem.Collections.Generic.IEnumerable<global::Last.Data.User.OwnedCharacterData> targets)
        {
            if (targets == null) return 0;
            var list = targets.TryCast<Il2CppSystem.Collections.Generic.List<global::Last.Data.User.OwnedCharacterData>>();
            if (list != null) return list.Count;
            // (not a list: the party members standing, as the battle picks them)
            int n = 0;
            var party = UserDataManager.Instance()?.GetPartyMemberData();
            if (party != null) foreach (var c in party) if (c?.Parameter != null && c.Parameter.CurrentHP > 0) n++;
            return n;
        }

        static Action<BattleResultData> PrepareWithBnw(BattleRewardContext reward)
        {
            var bnw = WcBnwRules.On ? BraveNewWorld.PR.BattleRewards.Mod.Prepare(reward) : null;
            var wc = Prepare(reward);
            if (bnw == null) return wc;
            if (wc == null) return bnw;
            return result => { bnw(result); wc(result); };
        }

        static Action<BattleResultData> Prepare(BattleRewardContext reward)
        {
            if (!Plugin.WcMode || WcSeeds.Active == null) return null;
            Refresh();
            LastMpBase = LastMpPaid = LastMpMorph = LastResultMp = -1;
            LastMpPaidTimes = 0;
            if (reward.MagicPoints is int baseMp)
            {
                LastMpBase = baseMp;
                LastMpMorph = MpMorph(baseMp, mp);
                int paid = MpPaid(baseMp, mp);
                reward.SetMagicPoints(LastMpMorph, paid, paid);
            }

            LastExpBase = reward.Experience;
            LastSharers = -1;
            if (xp != 1) reward.Experience = (int)Math.Min(int.MaxValue / 2, (long)reward.Experience * xp);
            if (noDivide)
            {
                int n = Sharers(reward.Targets);
                LastSharers = n;
                if (n > 1) reward.Experience = (int)Math.Min(int.MaxValue / 2, (long)reward.Experience * n);
                LastSplit = $"EXP x{n} for {n} sharers";
            }
            LastExpPaid = reward.Experience;
            return ResultFinished;
        }

        static void ResultFinished(BattleResultData result)
        {
            if (result == null) return;
            LastResultGil = result.GetGil;
            LastResultExp = result.GetExp;
            LastResultMp = result.GetMp;
        }

        static void ObserveLearning(int points)
        {
            LastMpPaid = points;
            LastMpPaidTimes++;
        }

        // -gpm uses the total after -xg scaling for both the wallet and the result screen.
        static int AdjustGil(int gil)
        {
            gil = WcScaling.AdjustGil(gil);
            if (!Plugin.WcMode || WcSeeds.Active == null) return gil;
            Refresh();
            LastGilBase = gil;
            if (gp != 1) gil = (int)Math.Min(int.MaxValue / 2, (long)gil * gp);
            return LastGilPaid = gil;
        }
    }
}
