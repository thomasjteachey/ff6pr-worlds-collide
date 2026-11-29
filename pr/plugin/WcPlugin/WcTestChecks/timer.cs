// The timer check: the run timer (WcTimer) after the test's New Game: it started, a map change's
// load doesn't count, the Track menu's Timer page builds, and LiveSplit (a stand-in server in the
// game, WcTimer.TestPort) gets the run's commands: pause/unpause around the load, a split, the finish.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        static List<string> lsLines;
        static TcpListener lsListener;

        static void StartFakeLiveSplit()
        {
            lsLines = new List<string>();
            lsListener = new TcpListener(IPAddress.Loopback, 0);
            lsListener.Start();
            WcTimer.TestPort = ((IPEndPoint)lsListener.LocalEndpoint).Port;
            var listener = lsListener;
            new Thread(() =>
            {
                try
                {
                    using var c = listener.AcceptTcpClient();
                    var s = c.GetStream();
                    var r = new StreamReader(s, Encoding.UTF8);
                    string line;
                    while ((line = r.ReadLine()) != null)
                    {
                        lock (lsLines) lsLines.Add(line);
                        if (line == "getcurrenttimerphase") { var b = Encoding.UTF8.GetBytes("Running\r\n"); s.Write(b, 0, b.Length); }
                    }
                }
                catch (Exception) { }
            }) { IsBackground = true }.Start();
        }

        static string[] LsLines() { lock (lsLines) return lsLines.ToArray(); }

        static List<(float, Func<bool>)> Plan_timer(string name)
        {
            double real0 = 0, clock0 = 0, change0 = 0;
            double Change() => (WcTimer.StateSeconds.TryGetValue("ChangeMap", out var v) ? v : 0) +
                               (WcTimer.StateSeconds.TryGetValue("FieldReady", out var f) ? f : 0);
            return new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    var c = WcTimer.Clock;
                    Plugin.L.LogInfo("[wc test] timer: " + WcTimer.Report());
                    Check(c.Started && !c.Finished && c.Seconds > 0.5, "timer: running since the New Game: " + WcTimer.Report());
                    StartFakeLiveSplit();
                    return true;
                }),
                (3, () =>
                {
                    Check(WcTimer.LiveSplitStatus.StartsWith("Connected"), "timer: LiveSplit connected: " + WcTimer.LiveSplitStatus);
                    real0 = UnityEngine.Time.realtimeSinceStartup; clock0 = WcTimer.Clock.Seconds; change0 = Change();
                    Check(WcEvents.GotoMap(WcEvents.WobMap, 1), "timer: warp on foot to the WoB map (a map load)");
                    return true;
                }),
                (8, () =>
                {
                    double real = UnityEngine.Time.realtimeSinceStartup - real0, counted = WcTimer.Clock.Seconds - clock0, load = Change() - change0;
                    var msg = $"timer: {real:0.00} s real over the warp, {counted:0.00} s counted, {load:0.00} s loading (ChangeMap + FieldReady); {WcTimer.Report()}";
                    Plugin.L.LogInfo("[wc test] " + msg);
                    Check(load > 0.1 && counted < real - load + 0.25 && counted > 0.3 * (real - load), msg);
                    var lines = LsLines();
                    Check(lines.Contains("pausegametime") && lines.Contains("unpausegametime"), "timer: LiveSplit paused over the load: " + string.Join(", ", lines));
                    var track = WcScreen.TrackTest();
                    Plugin.L.LogInfo("[wc test] track pages: " + track);
                    var m = System.Text.RegularExpressions.Regex.Match(track, @"Timer:(\d+)");
                    Check(m.Success && int.Parse(m.Groups[1].Value) >= 5, "timer: the Track menu's Timer page: " + track);
                    WcTimer.TestSplit();
                    WcTimer.TestFinish();
                    return true;
                }),
                (1.5f, () =>
                {
                    var c = WcTimer.Clock;
                    var lines = LsLines();
                    var msg = $"timer: after the finish: {WcTimer.Report()}; LiveSplit got {string.Join(", ", lines)}";
                    Plugin.L.LogInfo("[wc test] " + msg);
                    Check(c.Finished && c.Final > 0 && c.Splits.Count == 2 && c.Splits.Last().Key == "final", msg);
                    Check(lines.Count(l => l == "split") == 2 && lines.Last() == "pausegametime", msg);
                    Check(WcTimer.CornerText() == null || WcTimer.CornerText().EndsWith("final"), "timer: corner text " + WcTimer.CornerText());
                    try { lsListener?.Stop(); } catch (Exception) { }
                    WcTimer.TestPort = 0;
                    return true;
                }),
            };
        }
    }
}
