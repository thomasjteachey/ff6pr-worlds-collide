// WC 0.6.22 check plan: archipelago. A multiworld on this machine: Archipelago's own server (no window) on the
// fixture pr/tests/archipelago (slot 1 PRPlayer = this game's seed, made from its .apff6wc by the wctest spec's
// ap=; slot 2 Finder = ChecksFinder, played by an ApClient in this test). Steps:
//   the seed's check rewards are the patch's (Lete River someone else's item, Whelk our ZoneSeek)
//   connect from the game (WcArchipelago), the Track page's status row says so
//   Lete River's reward line names Finder's item, the server gets the check, Finder gets the item
//   Whelk gives ZoneSeek here and is sent; its echo from the server isn't given twice
//   Finder's checks: our items arrive and are given on the field (characters join, espers, items), the count
//   applied in ScenarioFlag4 115-126
//   a reconnect gives nothing twice; the goal reaches the other player
// Nothing the player keeps is written: the config isn't saved in tests, the offline-checks file is the -test one
// (deleted), the seed is a test seed (deleted), saves are blocked in test runs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Last.Data;
using Last.Management;
using PrKit.Multiworld;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<(float, Func<bool>)> RoomJoinPlan(string url, string slot)
        {
            ApClient first = null;
            string seed = null;
            bool Connected() => OnTitle() && WcArchipelago.Seed?.Slot == slot &&
                WcArchipelago.Client?.State == "connected" && WcArchipelago.Slot == slot;
            return new List<(float, Func<bool>)>
            {
                (0, () => { WcScreen.EnterRoomLinkForTest(url); return true; }),
                Until(0, 110, Connected, () => $"archipelago room: imported and connected on title ({WcArchipelago.Status()})"),
                (0, () =>
                {
                    first = WcArchipelago.Client;
                    seed = WcSeeds.Active.Id;
                    Check(seed.EndsWith("-test", StringComparison.Ordinal) && WcArchipelago.Seed.Locations.Count > 0,
                        "archipelago room: the slot's placements are in the active test seed");
                    WcScreen.EnterRoomLinkForTest(url);
                    return true;
                }),
                Until(0, 65, () => Connected() && WcArchipelago.Client != first && WcSeeds.Active.Id == seed,
                    () => "archipelago room: repeat join reuses the seed and reconnects"),
            };
        }

        static void CleanupRoomJoin()
        {
            WcArchipelago.Disconnect();
            if (WcSeeds.Active?.Id is string id && id.EndsWith("-test", StringComparison.Ordinal)) made.Add(id);
            var folder = WcScreen.RoomJoinTestFolder;
            if (!Directory.Exists(folder)) return;
            try
            {
                foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
                Directory.Delete(folder);
            }
            catch (IOException e) { Plugin.L.LogWarning($"[wc test] room join cleanup: {e.Message}"); }
        }

        internal static string ApTestPath(string rel)
        {
            if (Path.IsPathRooted(rel)) return rel;
            var root = WcGenerator.ProjectDir;
            return string.IsNullOrEmpty(root) ? Path.GetFullPath(rel) : Path.Combine(root, "pr", rel);
        }

        static List<(float, Func<bool>)> Plan_archipelago(string name)
        {
            Process server = null;
            ApTestServer own = null;         // apserver=FILE: the kit's server on that room, for a computer without Archipelago
            ApClient finder = null;
            int port = 38800 + Environment.ProcessId % 90;
            string work = Path.Combine(Path.GetTempPath(), "wc-ap-game-" + Environment.ProcessId);
            long lete = -1, whelk = -1;
            int finderHad = 0, zoneseek = -1, applied = 0;
            Dictionary<int, int> itemsBefore = null;
            var c = (Func<ApClient>)(() => WcArchipelago.Client);

            void Join()
            {
                WcArchipelago.SetForTest("localhost", port, "", "");
                WcArchipelago.Connect();
                finder = new ApClient { Game = "ChecksFinder", Host = "localhost", Port = port, Slot = "Finder", Log = l => Plugin.L.LogInfo("[wc test] finder " + l) };
                finder.Start();
            }

            void Cleanup()
            {
                WcArchipelago.Disconnect();
                finder?.Stop();
                try { server?.Kill(true); server?.WaitForExit(5000); } catch (Exception) { }
                own?.Stop();
                WcArchipelago.ForgetTestFiles();
                try { Directory.Delete(work, true); } catch (Exception) { }
            }

            return new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    var s = WcArchipelago.Seed;
                    Check(WcArchipelago.Active && s.Slot == "PRPlayer" && s.Locations.Count == 62,
                          $"archipelago: the seed is slot {s?.Slot} with {s?.Locations.Count} check locations");
                    var lr = WcSeeds.Active.Checks["lete_river"].Rewards[0];
                    var wk = WcSeeds.Active.Checks["whelk"].Rewards[0];
                    zoneseek = s.Items["ZoneSeek"].Id;
                    Check(lr.Kind == "ap" && wk.Kind == "esper" && wk.Id == zoneseek, $"archipelago: Lete River {lr.Kind}, Whelk {wk.Kind} {wk.Id} (ZoneSeek {zoneseek})");
                    // the server on the fixture multiworld
                    if (req.TryGetValue("apserver", out var room))
                    {
                        own = ApTestServer.OfRoom(File.ReadAllText(ApTestPath(room)));
                        own.Start(port);
                        Join();
                        return true;
                    }
                    var exe = Environment.GetEnvironmentVariable("AP_SERVER") ?? @"C:\ProgramData\Archipelago\ArchipelagoServer.exe";
                    var multi = ApTestPath(req.GetValueOrDefault("apmulti", "tests/archipelago/AP_13515657874892102023.archipelago"));
                    Check(File.Exists(exe) && File.Exists(multi), $"archipelago: server {exe}, multiworld {multi}");
                    Directory.CreateDirectory(work);
                    var copy = Path.Combine(work, Path.GetFileName(multi));
                    File.Copy(multi, copy, true);
                    var psi = new ProcessStartInfo(exe)
                    {
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                        RedirectStandardInput = true, WorkingDirectory = Path.GetDirectoryName(exe),
                    };
                    foreach (var a in new[] { copy, "--host", "127.0.0.1", "--port", port.ToString(), "--disable_save", "--loglevel", "warning" }) psi.ArgumentList.Add(a);
                    server = Process.Start(psi);
                    server.OutputDataReceived += (_, e) => { };
                    server.ErrorDataReceived += (_, e) => { };
                    server.BeginOutputReadLine();
                    server.BeginErrorReadLine();
                    Join();
                    return true;
                }),
                Until(1, 90, () => c()?.State == "connected" && finder.State == "connected" && c().HasData,
                      () => $"archipelago: connected ({WcArchipelago.Status()}; finder {finder?.State} {finder?.LastError})"),
                (0.5f, () =>
                {
                    Check(WcScreen.ApTrackTest().Contains("Archipelago: connected as PRPlayer"), "archipelago: the Track page's row: " + WcScreen.ApTrackTest());
                    lete = c().LocationId("Lete River");
                    whelk = c().LocationId("Whelk");
                    finderHad = finder.ReceivedCount;
                    return true;
                }),
                Until(0, 15, () => c().Scouted(lete) != null, () => "archipelago: our checks' items for others are scouted"),
                (0.5f, () =>
                {
                    WcEvents.TestReward("lete_river", 0);
                    var line = MessageManager.Instance.GetMessage("WC_REWARD", false);
                    Check(line.Contains("Finder's"), $"archipelago: Lete River's line: {line}");
                    return true;
                }),
                Until(0, 15, () => c().Checked.Contains(lete) && finder.ReceivedCount > finderHad && finder.Received.Last().Player == 1,
                      () => $"archipelago: Lete River sent, Finder got {(finder.ReceivedCount > 0 ? finder.OurItemName(finder.Received.Last().Item) : "nothing")}"),
                (0.5f, () =>
                {
                    WcEvents.TestReward("whelk", 0);
                    Check(UserDataManager.Instance().OwnedMagicStoneList.Contains(zoneseek), "archipelago: Whelk gave ZoneSeek here");
                    return true;
                }),
                Until(0, 15, () => c().Checked.Contains(whelk) && c().Received.Any(i => i.Location == whelk),
                      () => "archipelago: Whelk sent, its ZoneSeek echoed back by the server"),
                (0.5f, () =>
                {
                    itemsBefore = Inventory();
                    finder.Check(finder.Missing);
                    return true;
                }),
                Until(1, 40, () => c().Received.Count(i => i.Player == 2) > 0 && WcArchipelago.AppliedCount == c().ReceivedCount,
                      () => $"archipelago: Finder's items for us arrived and were given: {WcArchipelago.Report()}"),
                (0.5f, () =>
                {
                    var s = WcArchipelago.Seed;
                    var got = c().Received.Where(i => i.Player == 2).Select(i => c().OurItemName(i.Item)).ToList();
                    var after = Inventory();
                    var missingGrants = new List<string>();
                    foreach (var n in got.Distinct())
                    {
                        if (!s.Items.TryGetValue(n, out var r)) continue;
                        bool ok = r.Kind == "character" ? WcEvents.IsRecruited(r.Id)
                                : r.Kind == "esper" ? UserDataManager.Instance().OwnedMagicStoneList.Contains(r.Id)
                                : after.GetValueOrDefault(r.Id) >= itemsBefore.GetValueOrDefault(r.Id) + got.Count(x => x == n);
                        if (!ok) missingGrants.Add(n);
                    }
                    Check(missingGrants.Count == 0, $"archipelago: given in game: {string.Join(", ", got)}" + (missingGrants.Count > 0 ? $"; NOT given: {string.Join(", ", missingGrants)}" : ""));
                    applied = WcArchipelago.AppliedCount;
                    Check(applied == c().ReceivedCount && applied < (1 << WcArchipelago.CountBits), $"archipelago: {applied} items applied (ScenarioFlag4 115-126)");
                    itemsBefore = Inventory();
                    // a reconnect: everything again from the server, nothing given twice
                    c().Stop();
                    c().Start();
                    return true;
                }),
                Until(1, 30, () => c().State == "connected" && c().Generation >= 2, () => "archipelago: reconnected"),
                (2, () =>
                {
                    var now = Inventory();
                    Check(WcArchipelago.AppliedCount == applied && now.All(kv => itemsBefore.GetValueOrDefault(kv.Key) == kv.Value),
                          $"archipelago: nothing given twice after the reconnect ({WcArchipelago.AppliedCount} applied)");
                    finder.TakeMessages();
                    WcArchipelago.Goal();
                    return true;
                }),
                Until(0, 15, () => finder.TakeMessages().Any(m => m.Contains("PRPlayer") && m.Contains("goal")),
                      () => "archipelago: the other player saw our goal"),
                (0.5f, () =>
                {
                    Cleanup();
                    Check(WcArchipelago.Client == null, "archipelago: disconnected, server stopped");
                    return true;
                }),
            };
        }

        static Dictionary<int, int> Inventory()
        {
            var d = new Dictionary<int, int>();
            var list = UserDataManager.Instance()?.GetOwnedItemsClone();
            if (list != null) foreach (var i in list) if (i != null) d[i.ContentId] = d.GetValueOrDefault(i.ContentId) + i.Count;
            return d;
        }
    }

    static partial class WcScreen
    {
        internal static string ApTrackTest() => string.Join(" | ", ArchipelagoTrackRows().Select(r => r.Label));
    }
}
