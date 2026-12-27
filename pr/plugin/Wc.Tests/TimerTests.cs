using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using WorldsCollide.PR;
using PrKit.Seeds;
using Clock = PrKit.Seeds.RunClock;

// The run timer and the LiveSplit client (the kit's PrKit/Seeds/RunClock.cs and LiveSplitClient.cs),
// the latter against a stand-in for LiveSplit's TCP server.
static partial class Program
{
    static void TimerChecks()
    {
        var c = new Clock();
        c.Tick(1, true);
        Check(c.Seconds == 0, "timer: nothing counts before a New Game");
        c.Start();
        for (int i = 0; i < 100; i++) c.Tick(0.016, true);
        Check(Math.Abs(c.Seconds - 1.6) < 1e-9, $"timer: 100 frames of 16 ms = 1.6 s ({c.Seconds})");
        c.Tick(2.5, true);
        Check(Math.Abs(c.Seconds - 1.7) < 1e-9, $"timer: a 2.5 s stall counts {Clock.MaxFrame} s ({c.Seconds})");
        c.Tick(1, false);
        Check(Math.Abs(c.Seconds - 1.7) < 1e-9, "timer: a load doesn't count");
        Check(c.AddSplit("objective:A", "Objective A") && !c.AddSplit("objective:A", "Objective A"), "timer: a split once per key");
        c.Tick(0.05, true);
        Check(c.Finish() && c.Finished && Math.Abs(c.Final - 1.75) < 1e-9 && c.Best == c.Final, $"timer: finish ({c.Final}, best {c.Best})");
        Check(c.Splits.Count == 2 && c.Splits[1].Key == "final" && !c.Finish(), "timer: the finish is the last split, once");
        c.Tick(1, true);
        Check(Math.Abs(c.Seconds - 1.75) < 1e-9, "timer: nothing counts after the finish");
        var back = Clock.FromJson(c.ToJson());
        Check(back.Finished && back.Final == c.Final && back.Best == c.Best && back.Runs == 1 && back.Splits.Count == 2 &&
              back.Splits[0].Name == "Objective A", "timer: json round trip");
        back.Start();
        for (int i = 0; i < 30; i++) back.Tick(0.1, true);
        back.Finish();
        Check(back.Runs == 2 && Math.Abs(back.Best - 1.75) < 1e-9 && Math.Abs(back.Final - 3) < 1e-9, $"timer: a slower run keeps the best ({back.Best})");
        Check(Clock.FromJson("not json").Started == false && Clock.FromJson("").Seconds == 0, "timer: a broken file is a fresh clock");
        Check(Clock.Format(3725.678) == "1:02:05.67" && Clock.Format(59.999) == "0:59.99" && Clock.Format(0) == "0:00.00" &&
              Clock.Format(3600, false) == "1:00:00", $"timer: format ({Clock.Format(3725.678)}, {Clock.Format(59.999)})");
        Check(Clock.LiveSplitTime(90061.5) == "25:01:01.500" && Clock.LiveSplitTime(12.5) == "0:00:12.500",
              $"timer: LiveSplit time ({Clock.LiveSplitTime(90061.5)})");

        // LiveSplit: a run from a New Game to the finish
        using (var server = new FakeLiveSplit("NotRunning"))
        {
            var ls = new LiveSplitClient { Port = server.Port, RetryMs = 100, Enabled = true };
            ls.NewRun(0, false);          // before the connect: the connect catches up
            ls.Start();
            Check(server.WaitConnected(3000), "livesplit: connects");
            Check(server.WaitFor("pausegametime", 3000), "livesplit: a New Game's commands arrive: " + server.Text);
            ls.Counting(true, 0);
            ls.Split(12.5);
            ls.Counting(false, 20);
            ls.Final(30);
            Check(server.WaitFor("setgametime 0:00:30.000", 3000) && server.WaitCount("pausegametime", 3, 3000), "livesplit: the finish arrives: " + server.Text);
            var want = new[]
            {
                "reset", "starttimer", "initgametime", "setgametime 0:00:00.000", "pausegametime",
                "setgametime 0:00:00.000", "unpausegametime",
                "setgametime 0:00:12.500", "split",
                "setgametime 0:00:20.000", "pausegametime",
                "setgametime 0:00:30.000", "split", "pausegametime",
            };
            Check(server.Lines.SequenceEqual(want), "livesplit: commands " + server.Text);
            Check(ls.Status.StartsWith("Connected"), "livesplit: status " + ls.Status);
            ls.Dispose();
        }
        // a loaded save mid-run: LiveSplit not running starts, running only takes the time, ended is left alone
        foreach (var (phase, expect) in new[]
                 {
                     ("NotRunning", "getcurrenttimerphase|starttimer|initgametime|setgametime 0:01:40.000|unpausegametime"),
                     ("Running", "getcurrenttimerphase|setgametime 0:01:40.000|unpausegametime"),
                     ("Ended", "getcurrenttimerphase"),
                 })
            using (var server = new FakeLiveSplit(phase))
            {
                var ls = new LiveSplitClient { Port = server.Port, RetryMs = 100, Enabled = true };
                ls.Resume(100, true);
                ls.Start();
                server.WaitFor(expect.Split('|').Last(), 3000);
                Thread.Sleep(150);
                Check(string.Join("|", server.Lines) == expect, $"livesplit: resume with LiveSplit {phase}: {server.Text}");
                ls.Dispose();
            }
        // no server: no exception, a status that says so
        {
            int port = FreePort();
            var ls = new LiveSplitClient { Port = port, RetryMs = 100, Enabled = true };
            ls.Start();
            ls.NewRun(0, true);
            ls.Split(1);
            Thread.Sleep(700);
            Check(ls.Status.StartsWith("Not connected"), "livesplit: without a server: " + ls.Status);
            ls.Dispose();
        }
        RunnerChecks();
        Console.WriteLine("timer + livesplit checks done");
    }

    // WC 0.6.21: the run's record and summary, practice runs, the race seeds' names, the tracker server
    static void RunnerChecks()
    {
        var c = new Clock();
        Check(!c.AddEvent("check", "a", "A") && c.Battles == 0, "record: nothing before a New Game");
        c.Start();
        Check(c.AddEvent("character", "1", "Terra") && c.AddEvent("esper", "54", "Ramuh"), "record: the start");
        c.Tick(0.1, true);
        for (int i = 0; i < 9; i++) c.Tick(0.1, true);
        Check(c.AddEvent("check", "Narshe Battle", "Narshe Battle") && !c.AddEvent("check", "Narshe Battle", "Narshe Battle") &&
              c.AddEvent("character", "2", "Locke"), "record: once per kind and key");
        c.AddBattle(); c.AddBattle(); c.AddDeath();
        Check(Math.Abs(c.Of("check").Single().Time - 1.0) < 1e-6 && c.Of("character").Count() == 2, "record: times and order");
        c.Finish();
        c.AddBattle();
        Check(c.Battles == 2 && c.Deaths == 1, "record: nothing counts after the finish");
        var back = Clock.FromJson(c.ToJson());
        Check(back.Events.Count == 4 && back.Battles == 2 && back.Deaths == 1 && !back.Practice && back.Events[2].Name == "Narshe Battle" &&
              back.Of("esper").Single().Key == "54", "record: json round trip");
        var old = Clock.FromJson("{\"seconds\":5,\"started\":true,\"finished\":false,\"final\":0,\"best\":0,\"runs\":1,\"splits\":[]}");
        Check(old.Running && old.Events.Count == 0 && old.Battles == 0, "record: a 0.6.20 run_timer.json still reads");
        var text = c.Summary("WC test", "Seed x  hash h");
        Check(text.Contains("Final time 0:01.00") && text.Contains("Battles 2, party KOs 1") && text.Contains("Checks (1)") &&
              text.Contains("Characters (2)") && text.IndexOf("Terra", StringComparison.Ordinal) < text.IndexOf("Locke", StringComparison.Ordinal) &&
              !text.Contains("PRACTICE") && !text.StartsWith("```"), "summary: text\n" + text);
        for (int i = 0; i < 400; i++) back.Events.Add(new Clock.Event { Kind = "check", Key = "k" + i, Name = "A rather long check name number " + i, Time = i });
        var discord = back.Summary("WC test", "Seed x  hash h", 1900);
        Check(discord.Length <= 1900 && discord.StartsWith("```\n") && discord.EndsWith("```") && discord.Contains("more"), $"summary: Discord cut to {discord.Length} chars");
        // practice: marked, no best time
        var p = new Clock { Best = 100 };
        p.Start();
        p.Practice = true;
        p.Tick(0.05, true);
        p.Finish();
        Check(p.Best == 100 && p.Summary("t", "s").Contains("PRACTICE RUN") && Clock.FromJson(p.ToJson()).Practice, "practice: marked, keeps the best");
        p.Start();
        Check(!p.Practice, "practice: a New Game is a normal run again");
        // the race seeds
        Check(RaceSeeds.Daily(new DateTime(2026, 11, 29, 23, 59, 0, DateTimeKind.Utc)) == "daily-2026-11-29", "race: daily");
        Check(RaceSeeds.Weekly(new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Utc)) == "weekly-2026-W48" &&
              RaceSeeds.Weekly(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)) == "weekly-2026-W53" &&
              RaceSeeds.Weekly(new DateTime(2024, 12, 30, 0, 0, 0, DateTimeKind.Utc)) == "weekly-2025-W01", "race: ISO weeks");
        // the tracker's server
        var srv = new TrackerServer { Overlay = TrackerServer.OverlayPage(WcRunText.OverlayTitle, WcRunText.OverlayCounts) };
        Check(srv.Start(0) && srv.Port > 0, "tracker: server on a free port " + srv.Port);
        srv.Json = "{\"seed\":\"abc\"}";
        string Get(string method, string path)
        {
            using var t = new TcpClient();
            t.Connect("127.0.0.1", srv.Port);
            var st = t.GetStream();
            var b = Encoding.ASCII.GetBytes($"{method} {path} HTTP/1.1\r\nHost: x\r\n\r\n");
            st.Write(b, 0, b.Length);
            return new StreamReader(st).ReadToEnd();
        }
        var r = Get("GET", "/tracker.json?t=1");
        Check(r.StartsWith("HTTP/1.1 200") && r.Contains("Access-Control-Allow-Origin: *") && r.EndsWith("{\"seed\":\"abc\"}") &&
              r.Contains("application/json"), "tracker: GET /tracker.json");
        Check(Get("GET", "/").Contains("<title>WC tracker</title>") && Get("OPTIONS", "/tracker.json").StartsWith("HTTP/1.1 204") &&
              Get("GET", "/nope").StartsWith("HTTP/1.1 404") && Get("POST", "/").StartsWith("HTTP/1.1 405"), "tracker: overlay, OPTIONS, 404, 405");
        srv.Json = "{\"seed\":\"def\"}";
        Check(Get("GET", "/json").EndsWith("{\"seed\":\"def\"}") && srv.Served == 6, "tracker: the new JSON at once");
        srv.Stop();
        Check(srv.Port == 0 && srv.Status == "Off", "tracker: stopped");
    }

    static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    // one client; records each line, answers getcurrenttimerphase with the given phase
    sealed class FakeLiveSplit : IDisposable
    {
        readonly TcpListener listener;
        readonly string phase;
        readonly List<string> lines = new List<string>();
        readonly ManualResetEventSlim connected = new ManualResetEventSlim();
        TcpClient client;
        public int Port;

        public FakeLiveSplit(string phase)
        {
            this.phase = phase;
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            new Thread(Serve) { IsBackground = true }.Start();
        }

        void Serve()
        {
            try
            {
                client = listener.AcceptTcpClient();
                connected.Set();
                var s = client.GetStream();
                var r = new StreamReader(s, Encoding.UTF8);
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    lock (lines) lines.Add(line);
                    if (line == "getcurrenttimerphase")
                    {
                        var b = Encoding.UTF8.GetBytes(phase + "\r\n");
                        s.Write(b, 0, b.Length);
                    }
                }
            }
            catch (Exception) { }
        }

        public string[] Lines { get { lock (lines) return lines.ToArray(); } }
        public string Text => "[" + string.Join(", ", Lines) + "]";
        public bool WaitConnected(int ms) => connected.Wait(ms);
        public bool WaitFor(string line, int ms) => WaitCount(line, 1, ms);

        public bool WaitCount(string line, int n, int ms)
        {
            var until = Environment.TickCount64 + ms;
            while (Environment.TickCount64 < until)
            {
                if (Lines.Count(l => l == line) >= n) return true;
                Thread.Sleep(20);
            }
            return false;
        }

        public void Dispose()
        {
            try { client?.Close(); } catch (Exception) { }
            listener.Stop();
        }
    }
}
