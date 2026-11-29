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
using Clock = WorldsCollide.PR.RunClock;

// The run timer (WcPlugin/RunClock.cs) and the LiveSplit client (WcPlugin/LiveSplitClient.cs),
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
        Console.WriteLine("timer + livesplit checks done");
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
