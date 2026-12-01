using System;
using System.Collections.Generic;
using System.Linq;
using PrKit.Ff6;
using PrKit.Seeds;

namespace WorldsCollide.PR
{
    // The weapons that allow Runic and Bushido (WC's -stra: all of them; WC's item changes move
    // the SNES bits too). The PR keeps both lists in code (Serial.FF6.Management.BlockMagicSwordData
    // / KillingSwordData .ValidWeaponContentId, exactly vanilla's SNES bits): set to the seed's
    // (wc_seed.py command_weapons) while it's active, vanilla's back without a seed.
    static class WcItems
    {
        // WC's -ari: the auction's four normal sales (only they GetItem these contents) give the
        // seed's item, and their announcements name it
        static readonly Dictionary<int, string> AuctionAnnounce = new Dictionary<int, string>
        {
            [287] = "E0424_00_111_a_01", [288] = "E1055_00_111_a_01", [291] = "E0751_00_111_a_01", [300] = "E0752_00_111_a_01",
        };

        // WC's -scan: every enemy can be scanned (the PR's monster flag 1 = the SNES "can't scan",
        // enemy byte 19 bit 4; MonsterFlagGroupUtility answers it)
        const int CantScan = 1;

        public static void Flag_Postfix(int flagId, ref bool __result)
        {
            if (__result && flagId == CantScan && Plugin.WcMode && WcSeeds.Active?.Flags.Split(' ').Contains("-scan") == true) __result = false;
        }

        // WC's -frw / -frm (flash removal): the scripts' screen flashes (External.Fader.Flash:
        // iValues RGBA, rValues[0] seconds) keep their timing with no light: -frm all, -frw the
        // bright white ones
        static int? FlashOpacity(int red, int green, int blue, int opacity)
        {
            var s = WcSeeds.Active;
            if (!Plugin.WcMode || s == null || opacity == 0) return null;
            var flags = s.Flags.Split(' ');
            return flags.Contains("-frm") ||
                (flags.Contains("-frw") && red >= 200 && green >= 200 && blue >= 200 && opacity >= 150) ? 0 : null;
        }

        // WC's -ccrs (chest contents scaled by chests opened): a plain chest about to open
        // (EventAction.OpenTreasureBox: the coroutine reads its property later) holds the seed's
        // n-th item (or gil), n = the chests of its kind already open
        static void ScaleChest(global::Last.Entity.Field.FieldTresureBox entity)
        {
            try
            {
                var s = WcSeeds.Active;
                if (!WcGame() || s.ScaledItems.Length == 0) return;
                var p = entity.tresureBoxProperty;
                string what;
                int Opened(int[] flags) => flags.Count(f => f != p.FlagId && global::Last.Map.MapUIManager.GetTreasureFlag(f));
                if (p.ContentId == 1 && p.ContentNum > 0 && s.ScaledGold.Length > 0)
                {
                    int n = Opened(s.ScaledGoldFlags);
                    p.ContentNum = s.ScaledGold[Math.Min(n, s.ScaledGold.Length - 1)];
                    p.MessageKey = "T0001_03_01";   // Obtained (NUM) gil!
                    what = $"chest {p.FlagId}: gil chest {n + 1} -> {p.ContentNum} gil";
                }
                else if (p.ContentId > 1)
                {
                    int n = Opened(s.ScaledItemFlags);
                    p.ContentId = s.ScaledItems[Math.Min(n, s.ScaledItems.Length - 1)];
                    p.ContentNum = 1;
                    p.MessageKey = "T0001_01_01";   // Obtained (ITEM_N)!
                    what = $"chest {p.FlagId}: item chest {n + 1} -> content {p.ContentId}";
                }
                else return;
                Plugin.L.LogInfo("[wc] -ccrs " + what);
            }
            catch (Exception e) { WcRunner.WarnOnce("scaled-chest", e); }
        }

        public static void Patch(HarmonyLib.Harmony h)
        {
            ChestBattles.Chests = () => WcGame() ? WcSeeds.Active.MonsterChests : null;
            ChestBattles.OtherChest = ScaleChest;
            ChestBattles.ExtraBusy = () => WcEvents.Running;
            ChestBattles.Tag = "[wc]";
            ChestBattles.Patch(h);
            SnesCommandWeapons.SeedKey = WeaponSeedKey;
            SnesCommandWeapons.Seed = command =>
                WcSeeds.Active?.CommandWeapons.TryGetValue(command, out var list) == true ? list : null;
            SnesCommandWeapons.Tag = "[wc]";
            var flag = HarmonyLib.AccessTools.Method(typeof(global::Last.Systems.MonsterFlagGroupUtility), "IsMatcthingFlag");
            if (flag != null) h.Patch(flag, postfix: new HarmonyLib.HarmonyMethod(typeof(WcItems), nameof(Flag_Postfix)));
            PrKit.EventFlashes.Apply(h, FlashOpacity);
            var m = HarmonyLib.AccessTools.Method(typeof(global::Last.Interpreter.Instructions.External.Item), "GetItem");
            if (m != null) h.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(WcItems), nameof(GetItem_Prefix)),
                                   postfix: new HarmonyLib.HarmonyMethod(typeof(WcItems), nameof(GetItem_Postfix)));
        }

        static bool WcGame() => Plugin.WcMode && WcSeeds.Active != null &&
                                WcEvents.Flag(global::Last.Interpreter.DataStorage.Category.kScenarioFlag4, WcEvents.WcGameFlag) == 1;

        public static void GetItem_Prefix(global::Last.Interpreter.MainCore mc, out int __state)
        {
            __state = 0;
            try
            {
                var iv = mc?.op?.iValues;
                if (iv == null || iv.Length == 0 || !WcGame()) return;
                if (AuctionAnnounce.ContainsKey(iv[0])) WcTrack.SetQuest("Win An Auction");   // WC counts these sales too
                if (!WcSeeds.Active.AuctionItems.TryGetValue(iv[0], out int to)) return;
                __state = iv[0];
                iv[0] = to;
                Plugin.L.LogInfo($"[wc] -ari: auction item {__state} -> {to}");
            }
            catch (Exception e) { WcRunner.WarnOnce("auction-item", e); }
        }

        public static void GetItem_Postfix(global::Last.Interpreter.MainCore mc, int __state)
        {
            if (__state == 0) return;
            try { mc.op.iValues[0] = __state; } catch (Exception e) { WcRunner.WarnOnce("auction-item-restore", e); }
        }

        static void AuctionTexts(WcSeeds.Seed s)
        {
            if (s == null) return;
            foreach (var kv in s.AuctionItems)
                if (AuctionAnnounce.TryGetValue(kv.Key, out var key))
                    WcEvents.SetText(key, $"...a fine {WcEvents.ContentName(kv.Value)}!");
        }
        internal static string LastWeapons => SnesCommandWeapons.Last;
        static string appliedFor;
        static string WeaponSeedKey() => Plugin.WcMode ? WcSeeds.Active?.Id ?? "" : "";

        // every few seconds (WcObjectives.Poll): once per seed change
        internal static void Apply()
        {
            string key = WeaponSeedKey();
            if (key == appliedFor || !SnesCommandWeapons.Apply()) return;
            appliedFor = key;
            if (key != "") AuctionTexts(WcSeeds.Active);
        }
    }
}
