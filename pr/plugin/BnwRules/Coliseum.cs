using System;
using System.Collections.Generic;
using System.Linq;
using Last.Battle;
using Last.Management;
using PrKit;
using PrKit.Ff6;   // SnesColiseum: the game's Coliseum lookups answered from a mod's table

namespace BraveNewWorld.PR
{
    // BNW's Coliseum: all 255 wagers changed (opponent, reward, shown or hidden). The porter writes
    // the rows (tools/bnw_plugin_data.coliseum, bnw_data.json "coliseum"; BNW hides a reward at
    // byte 3 = $00, reversible_bets.asm); the kit's SnesColiseum answers the PR's lookups. The
    // opponents' stats are BNW's through the porter (port.sync_monster_copies: the PR's Coliseum
    // copies of monsters). Not shown: BNW's arrow / trade-loop marks beside each bet.
    static class Coliseum
    {
        static Dictionary<int, int[]> table = new Dictionary<int, int[]>();
        [ThreadStatic] static int retainedWager;

        public static void Apply(HarmonyLib.Harmony h)
        {
            table = SnesColiseum.Table(EsperHooks.D?.ColiseumRows);
            if (table.Count == 0) { Plugin.L.LogWarning("[coliseum] no table in bnw_data.json: the PR's matches stay"); return; }
            SnesColiseum.Apply(h, new SnesColiseumMod
            {
                Name = "BNW",
                Match = w => table.TryGetValue(w, out var m) ? m : null,
            });
            SnesColiseum.ApplyPrize(h, wager => table.TryGetValue(wager, out var match) ? match[3] : null);
            Hooks.Patch(h, typeof(BattleController), "ResultStateMove", typeof(Coliseum),
                prefix: nameof(BeginResult), finalizer: nameof(EndResult));
            Hooks.Patch(h, typeof(OwnedItemClient), "RemoveOwnedItem", typeof(Coliseum),
                prefix: nameof(RemoveWager), args: new[] { typeof(int), typeof(int) });
            SnesColiseum.RegisterHarness();
            Harness.Register("bnwwager", StageWager, "bnwwager <content id>: stage a Coliseum wager on the current test battle");
        }

        // ResultStateMove bills the wager on both outcomes. Preserve the wager ID for other
        // Coliseum result behavior, and skip only the inventory debit in the loss transition.
        static void BeginResult(out int __state)
        {
            if (!BnwGate.Active) { __state = default; return; }
            __state = retainedWager;
            var battle = BattlePlugManager.Instance();
            retainedWager = battle?.BattleEndJugment?.GetEndJugment() == BattleEndJugment.ResultType.Lose && battle.IsColosseumBattle()
                ? battle.ColosseumBetItemId : 0;
        }

        static void EndResult(int __state)
        {
            if (!BnwGate.Active) return;
            retainedWager = __state;
        }

        static bool RemoveWager(int contentId, int count)
        {
            if (!BnwGate.Active) return true;
            if (retainedWager <= 0 || retainedWager != contentId || count != 1) return true;
            retainedWager = 0;
            Kit.Info($"[coliseum] kept wager {contentId} on a loss");
            return false;
        }

        static string StageWager(string[] args)
        {
            var battle = BattlePlugManager.Instance();
            if (battle?.IsBattle() != true || args.Length != 1 || !int.TryParse(args[0], out int wager) ||
                !table.ContainsKey(wager) || (UserDataManager.Instance()?.SearchOwnedItem(wager)?.Count ?? 0) < 1)
                return "error: bnwwager needs an owned wager item in a test battle";
            battle.ColosseumBetItemId = wager;
            return $"staged wager {wager}";
        }

        internal static string Check() =>
            table.Count == 0 ? "[coliseum] self-test: no table" :
            (SnesColiseum.Check(table.Keys.OrderBy(k => k), 255) is string bad ? $"[coliseum] self-test FAILED: {bad}" : "[coliseum] self-test ok");
    }
}
