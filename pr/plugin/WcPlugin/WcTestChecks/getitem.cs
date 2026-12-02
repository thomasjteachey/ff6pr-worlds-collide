// The getitem check's plan: moved verbatim out of WcTest.cs's CheckPlans (roadmap item 5).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PrKit;
using Last.Battle;
using Last.Data.Master;
using Last.Data.User;
using Last.Interpreter;
using Last.Management;
using Last.Map;
using UnityEngine;
using Object = UnityEngine.Object;
using PrKit.Ff6;   // SnesAi: the kit's FF6 AI interpreter
using PrKit.Seeds;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Format = Last.Interpreter.Instructions.Format;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> Plan_auction_operand() => new()
        {
            (0, () =>
            {
                var sale = WcSeeds.Active.AuctionItems.FirstOrDefault(kv => kv.Key != kv.Value &&
                    MasterManager.Instance.GetData<Content>(kv.Value)?.TypeId is 1 or 2 or 3);
                Check(sale.Key > 0, "auction_operand: seed supplies a remapped sale");
                if (sale.Key <= 0) return false;

                var values = new Il2CppStructArray<int>(8);
                values[0] = sale.Key;
                values[1] = 2;
                var core = new MainCore
                {
                    currentInstruction = new Format.Mnemonic
                    {
                        mnemonic = "GetItem",
                        operands = new Format.Operands { iValues = values }
                    }
                };
                var udm = UserDataManager.Instance();
                int Before(int id) => udm.SearchOwnedItem(id)?.Count ?? 0;
                int original = Before(sale.Key), remapped = Before(sale.Value);
                var first = Last.Interpreter.Instructions.External.Item.GetItem(core);
                Check(values[0] == sale.Key && values[1] == 2, "auction_operand: restored the first call's operands");
                var second = Last.Interpreter.Instructions.External.Item.GetItem(core);
                Check(values[0] == sale.Key && values[1] == 2, "auction_operand: restored the reused operands");
                Check(Before(sale.Value) == remapped + 4 && Before(sale.Key) == original,
                    $"auction_operand: two grants delivered four copies of content {sale.Value}");
                Check(first == second, $"auction_operand: repeated interpreter result {first}");
                Check(WcTrack.QuestDone("Win An Auction"), "auction_operand: auction quest credited");
                return false;
            }),
        };

        static List<(float, Func<bool>)> Plan_getitem(string name)
        {
                // the game's own GetItem op in a script, as vanilla's story pick-ups give gil (the Cave to
                // the Sealed Gate's sc_e_0453: 293 gil): the porter's scripted chests give their contents
                // that way in mods without the WC plugin (BNW)
                int had = -1;
                return new List<(float, Func<bool>)>
                {
                    (0, () => { Check(WcEvents.GotoMap(408, 1), "getitem: to the Cave to the Sealed Gate (map 408)"); return true; }),
                    (4, () =>
                    {
                        had = UserDataManager.Instance()?.OwendGil ?? -1;
                        Check(WcEvents.RunScript("sc_e_0453"), "getitem: sc_e_0453 ran");
                        return true;
                    }),
                    (5, () =>
                    {
                        int now = UserDataManager.Instance()?.OwendGil ?? -1;
                        Check(now == had + 293, $"getitem: gil {had} -> {now} (GetItem [1, 293])");
                        return false;
                    }),
                };
            }
    }
}
