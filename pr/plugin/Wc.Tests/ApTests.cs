using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using PrKit.Multiworld;

static partial class Program
{
    // WC 0.6.22: Archipelago (ApClient). Offline parts always; the multiworld parts against a real server
    // (Archipelago's own ArchipelagoServer.exe, no window) on the fixture in pr/tests/archipelago: slot 1
    // PRPlayer (Final Fantasy 6 Worlds Collide), slot 2 Finder (ChecksFinder). Skipped without the server.
    static void ApChecks()
    {
        Check(ApClient.Urls("localhost", 38281).SequenceEqual(new[] { "ws://localhost:38281", "wss://localhost:38281" }), "ap: local address tries ws first");
        Check(ApClient.Urls("archipelago.gg", 38281)[0] == "wss://archipelago.gg:38281", "ap: a server tries wss first");
        Check(ApClient.Urls("archipelago.gg:51234", 38281)[1] == "ws://archipelago.gg:51234", "ap: host:port");
        Check(ApClient.Urls("wss://example.org:4000", 38281).Single() == "wss://example.org:4000", "ap: a full url as typed");
        var own = new ApClient.NetItem { Player = 1, Location = 6001 };
        Check(ApClient.FoundHere(own, 1) &&
              !ApClient.FoundHere(new ApClient.NetItem { Player = 1, Location = -2 }, 1) &&
              !ApClient.FoundHere(new ApClient.NetItem { Player = 2, Location = 6001 }, 1), "ap: own items given by our checks aren't given twice");

        var c0 = new ApClient();
        c0.Handle("[{\"cmd\":\"ReceivedItems\",\"index\":0,\"items\":[{\"item\":6001,\"location\":5,\"player\":2,\"flags\":1}]}]").Wait();
        c0.Handle("[{\"cmd\":\"ReceivedItems\",\"index\":1,\"items\":[{\"item\":6002,\"location\":6,\"player\":2,\"flags\":0}]}]").Wait();
        c0.Handle("[{\"cmd\":\"ReceivedItems\",\"index\":1,\"items\":[{\"item\":6002,\"location\":6,\"player\":2,\"flags\":0},{\"item\":6003,\"location\":7,\"player\":2,\"flags\":0}]}]").Wait();
        Check(c0.Received.Select(i => i.Item).SequenceEqual(new long[] { 6001, 6002, 6003 }), "ap: received items by index (an overlapping resend adds only the new)");

        var server = Environment.GetEnvironmentVariable("AP_SERVER") ?? @"C:\ProgramData\Archipelago\ArchipelagoServer.exe";
        var fixture = FindUp(Path.Combine("tests", "archipelago", "AP_13515657874892102023.archipelago"));
        if (!File.Exists(server) || fixture == null) { Console.WriteLine("ap: multiworld checks skipped (no ArchipelagoServer.exe or fixture)"); return; }

        var work = Path.Combine(Path.GetTempPath(), "wc-ap-test-" + Environment.ProcessId);
        Directory.CreateDirectory(work);
        var multi = Path.Combine(work, Path.GetFileName(fixture));
        File.Copy(fixture, multi, true);
        int port = 38900 + Environment.ProcessId % 90;
        var psi = new ProcessStartInfo(server)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            WorkingDirectory = Path.GetDirectoryName(server),
        };
        foreach (var a in new[] { multi, "--host", "127.0.0.1", "--port", port.ToString(), "--disable_save", "--loglevel", "warning" }) psi.ArgumentList.Add(a);
        var proc = Process.Start(psi);
        proc.OutputDataReceived += (_, e) => { };
        proc.ErrorDataReceived += (_, e) => { };
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        ApClient pr = null, finder = null, nobody = null;
        try
        {
            pr = new ApClient { Game = "Final Fantasy 6 Worlds Collide", Host = "localhost", Port = port, Slot = "PRPlayer" };
            finder = new ApClient { Game = "ChecksFinder", Host = "localhost", Port = port, Slot = "Finder" };
            // the server takes a few seconds to start: the clients retry by themselves
            pr.Start();
            finder.Start();
            Check(Wait(() => pr.State == "connected" && finder.State == "connected", 60), $"ap: both slots connect ({pr.State} {pr.LastError} / {finder.State})");
            Check(pr.MySlot == 1 && finder.MySlot == 2 && pr.PlayerOf(2).Game == "ChecksFinder", "ap: slots and games");
            long lete = pr.LocationId("Lete River"), whelk = pr.LocationId("Whelk");
            Check(lete >= 6000 && whelk >= 6000 && pr.ItemId("Terra") >= 6000, $"ap: the data package names our locations and items (Lete River {lete})");

            // Lete River holds Finder's item (the patch: "Archipelago Item"): scout it, check it, Finder gets it
            pr.Scout(new[] { lete });
            Check(Wait(() => pr.Scouted(lete) != null, 10), "ap: scouting names another world's item");
            var scouted = pr.Scouted(lete);
            Check(scouted != null && scouted.Player == 2, $"ap: Lete River's item is Finder's ({(scouted == null ? "none" : pr.NameFor(scouted))})");
            int finderHad = finder.ReceivedCount;
            pr.Check(new[] { lete, whelk });
            Check(Wait(() => pr.Checked.Contains(lete) && pr.Checked.Contains(whelk), 10), "ap: the server has our checks");
            Check(Wait(() => finder.ReceivedCount > finderHad, 10) && finder.Received.Last().Player == 1, "ap: Finder received our check's item");
            Check(Wait(() => pr.Received.Any(i => i.Player == 1 && i.Location == whelk), 10), "ap: our own item (Whelk's ZoneSeek) comes back to us (items_handling 7)");

            // Finder's checks: FF6WC items come to us
            int prHad = pr.ReceivedCount;
            finder.Check(finder.Missing);
            Check(Wait(() => pr.Received.Count(i => i.Player == 2) > 0, 15), $"ap: our items from Finder arrive ({pr.ReceivedCount - prHad} new)");
            var fromFinder = pr.Received.Where(i => i.Player == 2).Select(i => pr.OurItemName(i.Item)).ToList();
            Check(fromFinder.All(n => !n.StartsWith("item ")), $"ap: named ({string.Join(", ", fromFinder.Take(5))})");

            // a reconnect: the same items (index 0 resend), the checks still there, a pending check goes out
            int had = pr.ReceivedCount;
            pr.Stop();
            long zozo = pr.LocationId("Zozo");
            pr.Check(new[] { zozo });   // offline: kept until the server lists it
            Check(pr.PendingCount == 1, "ap: an offline check waits");
            pr.Start();
            Check(Wait(() => pr.State == "connected" && pr.Generation >= 2, 20), "ap: reconnects");
            Check(Wait(() => pr.ReceivedCount == had && pr.Checked.Contains(zozo) && pr.PendingCount == 0, 10),
                  $"ap: after the reconnect: {pr.ReceivedCount} of {had} items, the offline check sent");

            // the goal: the server tells everyone
            finder.TakeMessages();
            pr.Goal();
            Check(Wait(() => finder.TakeMessages().Any(m => m.Contains("PRPlayer") && m.Contains("goal")), 10) || pr.GoalSent, "ap: goal reached");

            // a wrong slot is refused and not retried
            nobody = new ApClient { Game = "Final Fantasy 6 Worlds Collide", Host = "localhost", Port = port, Slot = "Nobody" };
            nobody.Start();
            Check(Wait(() => nobody.State == "refused", 15) && nobody.LastError.Contains("InvalidSlot"), $"ap: a wrong slot is refused ({nobody.State} {nobody.LastError})");
        }
        finally
        {
            pr?.Stop(); finder?.Stop(); nobody?.Stop();
            try { proc.Kill(true); proc.WaitForExit(5000); } catch (Exception) { }
            try { Directory.Delete(work, true); } catch (Exception) { }
        }
        Console.WriteLine("archipelago checks done");
    }

    static bool Wait(Func<bool> ok, double seconds)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < end) { if (ok()) return true; Thread.Sleep(100); }
        return ok();
    }

    static string FindUp(string rel)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, rel);
            if (File.Exists(p)) return p;
            p = Path.Combine(d.FullName, "pr", rel);
            if (File.Exists(p)) return p;
        }
        return null;
    }
}
