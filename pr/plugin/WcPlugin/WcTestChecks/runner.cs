// The runner features' checks (WC 0.6.21), one per feature, each after the test's New Game:
//   tracker    the autotracker's file (tracker-test.json in tests) and its web server: the seed, checks,
//              characters and objectives match the Track pages', a check done shows within 2 s, CORS header
//   summary    the run's record (starting party, a check, a battle and a KO), the finish, the Summary page,
//              Copy for Discord's text, the spoiler log hidden during the run and shown after it
//   softreset  the combo held in a battle: back to the title, the run still running
//   race       a friend's run file: found, one of another seed and a broken one refused; behind and ahead at a split, in
//              the corner, the Race page, the tracker and the summary; this run saved as a file a friend can race
//   daily      the seed of the day's text and flags; made twice, the same hash
//   practice   practice mode marks the run, a warp and a boss refight once the field is free, a check
//              marked done / not done, no best time
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PrKit.Seeds;

namespace WorldsCollide.PR
{
    static partial class WcTest
    {
        // a step that waits (re-queued every 0.5 s) until cond holds or timeout seconds pass, then checks it
        static (float, Func<bool>) Until(float wait, float timeout, Func<bool> cond, Func<string> what, Action then = null)
        {
            float start = -1;
            Func<bool> step = null;
            step = () =>
            {
                float now = UnityEngine.Time.realtimeSinceStartup;
                if (start < 0) start = now;
                bool ok = false;
                try { ok = cond(); } catch (Exception) { }
                if (!ok && now - start < timeout) { plan.Insert(0, (0.5f, step)); return true; }
                Check(ok, what() + $" ({now - start:0.0} s)");
                then?.Invoke();
                return true;
            };
            return (wait, step);
        }

        static string HttpGet(int port, string path, out string head)
        {
            using var c = new TcpClient();
            c.ReceiveTimeout = c.SendTimeout = 3000;
            c.Connect("127.0.0.1", port);
            var s = c.GetStream();
            var req = Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: 127.0.0.1\r\nOrigin: https://tracker.example\r\n\r\n");
            s.Write(req, 0, req.Length);
            var all = new StreamReader(s, Encoding.UTF8).ReadToEnd();
            int i = all.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            head = i < 0 ? all : all.Substring(0, i);
            return i < 0 ? "" : all.Substring(i + 4);
        }

        static WcTrack.TrackCheck OpenCheck() => WcTrack.Checks.FirstOrDefault(k => k.Flag >= 0 && !WcTrack.Done(k));

        static List<(float, Func<bool>)> Plan_tracker(string name)
        {
            WcTrack.TrackCheck marked = null;
            int doneBefore = 0;
            JsonElement J() => JsonDocument.Parse(File.ReadAllText(WcTracker.FilePath)).RootElement;
            return new List<(float, Func<bool>)>
            {
                (0, () => { WcTracker.TestServer = true; return true; }),
                Until(1, 10, () => File.Exists(WcTracker.FilePath) && WcTracker.ServerPort > 0, () => $"tracker: file {WcTracker.FilePath} and server {WcTracker.ServerStatus}"),
                (0.5f, () =>
                {
                    var s = WcSeeds.Active;
                    var j = J();
                    var msg = $"tracker: seed {j.GetProperty("seed")} {j.GetProperty("hash")}, checks {j.GetProperty("checks").GetProperty("done")}/{j.GetProperty("checks").GetProperty("total")}, " +
                              $"characters {j.GetProperty("characters").GetProperty("found")}, espers {j.GetProperty("espers").GetProperty("found")}, objectives {j.GetProperty("objectives").GetArrayLength()}, " +
                              $"time {j.GetProperty("time").GetProperty("text")}";
                    Plugin.L.LogInfo("[wc test] " + msg);
                    Check(j.GetProperty("seed").GetString() == s.SeedText && j.GetProperty("hash").GetString() == s.Hash &&
                          j.GetProperty("checks").GetProperty("total").GetInt32() == WcTrack.Checks.Count &&
                          j.GetProperty("checks").GetProperty("list").GetArrayLength() == WcTrack.Checks.Count &&
                          j.GetProperty("characters").GetProperty("found").GetInt32() == WcTrack.CharactersFound() && WcTrack.CharactersFound() > 0 &&
                          j.GetProperty("objectives").GetArrayLength() == s.Objectives.Count &&
                          j.GetProperty("time").GetProperty("started").GetBoolean(), msg);
                    var body = HttpGet(WcTracker.ServerPort, "/tracker.json", out var head);
                    Check(head.StartsWith("HTTP/1.1 200") && head.Contains("Access-Control-Allow-Origin: *") &&
                          JsonDocument.Parse(body).RootElement.GetProperty("hash").GetString() == s.Hash,
                          $"tracker: http://127.0.0.1:{WcTracker.ServerPort}/tracker.json: {head.Split('\r')[0]}, {body.Length} bytes, CORS {head.Contains("Access-Control-Allow-Origin: *")}");
                    var page = HttpGet(WcTracker.ServerPort, "/", out var head2);
                    Check(head2.Contains("text/html") && page.Contains("/tracker.json"), $"tracker: the overlay page ({page.Length} bytes)");
                    marked = OpenCheck();
                    doneBefore = WcTrack.Checks.Count(WcTrack.Done);
                    Check(marked != null, "tracker: an open check to mark done: " + marked?.Name);
                    if (marked != null) Last.Interpreter.DataStorage.Instance.Set(Last.Interpreter.DataStorage.Category.kScenarioFlag4, marked.Flag, 1);
                    return true;
                }),
                Until(0, 3, () => J().GetProperty("checks").GetProperty("done").GetInt32() == doneBefore + 1 &&
                                  J().GetProperty("checks").GetProperty("list").EnumerateArray().Any(k => k.GetProperty("name").GetString() == marked.Name && k.GetProperty("done").GetBoolean()),
                      () => $"tracker: {marked?.Name} done shows in the file ({WcTracker.Writes} writes)",
                      () => { Plugin.L.LogInfo("[wc test] tracker json: " + WcTracker.Json.Replace("\n", " ").Substring(0, Math.Min(600, WcTracker.Json.Length))); WcTracker.TestStop(); }),
            };
        }

        static List<(float, Func<bool>)> Plan_summary(string name)
        {
            WcTrack.TrackCheck marked = null;
            return new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    var c = WcTimer.Clock;
                    var chars = c.Of("character").Select(e => e.Name).ToList();
                    Check(chars.Count == WcTrack.CharactersFound() && chars.Count > 0 && c.Of("character").All(e => e.Time < 30),
                          $"summary: the starting party in the record: {string.Join(", ", chars)} ({WcTrack.CharactersFound()} found)");
                    if (WcTimer.SpoilerPath != null)
                        Check(WcScreen.SpoilerFirstRow().Contains("hidden"), "summary: spoiler log hidden during the run: " + WcScreen.SpoilerFirstRow());
                    else Check(false, "summary: the test seed has a spoiler log (flags -sl)");
                    marked = OpenCheck();
                    if (marked != null) Last.Interpreter.DataStorage.Instance.Set(Last.Interpreter.DataStorage.Category.kScenarioFlag4, marked.Flag, 1);
                    return true;
                }),
                Until(0, 4, () => WcTimer.Clock.Of("check").Any(e => e.Name == marked.Name), () => $"summary: check {marked?.Name} in the record",
                      () => { WcTimer.TestBattle(); WcTimer.TestFinish(); }),
                (1, () =>
                {
                    var c = WcTimer.Clock;
                    var text = WcTimer.SummaryText();
                    var discord = WcTimer.SummaryText(1900);
                    Plugin.L.LogInfo("[wc test] summary:\n" + text);
                    Check(c.Finished && text.Contains("Final time " + RunClock.Format(c.Final)) && text.Contains("Battles 1, party KOs 1") &&
                          text.Contains(marked?.Name ?? "?") && text.Contains("Characters (") && !text.Contains("PRACTICE"), "summary: the text has the time, record and counts");
                    Check(discord.StartsWith("```") && discord.EndsWith("```") && discord.Length <= 1900, $"summary: Discord text, {discord.Length} chars");
                    var pages = WcScreen.RunPagesTest();
                    Plugin.L.LogInfo("[wc test] run pages: " + pages);
                    var m = Regex.Match(pages, @"summary (\d+), spoilers (\d+)");
                    Check(m.Success && int.Parse(m.Groups[1].Value) >= 8 && int.Parse(m.Groups[2].Value) > 10, "summary: the Summary and Spoilers pages: " + pages);
                    Check(WcScreen.SpoilerFirstRow() == "Open in a text editor", "summary: the spoiler log open after the run: " + WcScreen.SpoilerFirstRow());
                    Check(WcTimer.SummaryPath != null && !File.Exists(WcTimer.SummaryPath), "summary: a test run writes no run_summary.txt");
                    return true;
                }),
            };
        }

        static List<(float, Func<bool>)> Plan_softreset(string name)
        {
            int battles = 0;
            return new List<(float, Func<bool>)>
            {
                (0, () => { battles = WcTimer.Clock.Battles; WcBattles.Queue(7); return true; }),
                Until(0, 20, () => WcTimer.MainState() == "Battle", () => "softreset: a battle to reset from: " + WcTimer.MainState()),
                (2, () =>
                {
                    Check(WcTimer.Clock.Battles == battles + 1, $"softreset: the battle counted ({WcTimer.Clock.Battles})");
                    WcSoftReset.TestHold = true;
                    return true;
                }),
                Until(0, 45, () => WcSoftReset.Last == "title", () => $"softreset: back at the title from the battle ({WcSoftReset.Last})", () => WcSoftReset.TestHold = false),
                (2, () =>
                {
                    Check(WcTimer.Clock.Running && WcSoftReset.Resets == 1, $"softreset: the run carries on over the title ({RunClock.Format(WcTimer.Clock.Seconds)})");
                    return true;
                }),
            };
        }

        static List<(float, Func<bool>)> Plan_race(string name)
        {
            var run = WcTimer.Run;
            var dir = Path.Combine(WcDataDir.Root, "races-test");
            WcTrack.TrackCheck marked = null;
            RunFile Friend(double first, double second, double final)
            {
                var s = WcSeeds.Active;
                var f = new RunFile { Mod = run.ModId, ModVersion = "0.0.1", Seed = s.SeedText, Flags = s.Flags, Hash = s.Hash, Final = final };
                f.Items.Add(new RunFile.Item { Kind = "check", Key = "Somewhere else", Time = first });
                f.Items.Add(new RunFile.Item { Kind = "check", Key = "And another", Time = second });
                return f;
            }
            return new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    run.TestRacesDir = dir; run.TestShow = true; run.TestSplits = "Checks";
                    Directory.CreateDirectory(dir);
                    var good = Friend(0.5, 5000, 9000);
                    File.WriteAllText(Path.Combine(dir, "Dana.run.json"), good.Write());
                    var other = Friend(0.5, 5000, 9000); other.Seed = "another-seed";
                    File.WriteAllText(Path.Combine(dir, "Other.run.json"), other.Write());
                    File.WriteAllText(Path.Combine(dir, "Broken.run.json"), good.Write().Substring(0, 200));
                    var found = run.FindRuns();
                    string Why(string label) => found.FirstOrDefault(f => f.Label == label)?.Error ?? "";
                    Check(found.Count == 3 && Why("Dana") == "" && Why("Other").Contains("another seed: another-seed") && Why("Broken").Contains("isn't a run file"),
                          "race: three files, two refused: " + string.Join("; ", found.Select(f => $"{f.Label}: {f.Error ?? "ok"}")));
                    Check(run.SetRace(other) != null && run.Race == null, "race: another seed's run can't be picked");
                    Check(run.SetRace(found.First(f => f.Label == "Dana").Run, "Dana") == null && run.Racing, "race: racing Dana");
                    var corner = run.CornerRace();
                    Check(corner is (string t, int sign) && t.EndsWith(" behind") && sign > 0, $"race: behind once their first split's time has passed: {corner}");
                    marked = OpenCheck();
                    Last.Interpreter.DataStorage.Instance.Set(Last.Interpreter.DataStorage.Category.kScenarioFlag4, marked.Flag, 1);
                    return true;
                }),
                Until(0, 4, () => WcTimer.Clock.HasSplit("check:" + marked.Name), () => $"race: a split at {marked?.Name}"),
                (0, () =>
                {
                    // the same split against a slower friend: ahead
                    double at = WcTimer.Clock.Splits.Last().Time;
                    Check(run.SetRace(Friend(at + 90, 5000, 9000), "Dana") == null, "race: a slower friend");
                    var corner = run.CornerRace();
                    Check(corner is (string t, int sign) && t == "1:30.0 ahead" && sign < 0, $"race: ahead at the split: {corner}");
                    var page = WcScreen.RaceText();
                    Plugin.L.LogInfo("[wc test] race page: " + page);
                    Check(page.Contains("Racing Dana") && page.Contains("Now: 1:30.0 ahead") && page.Contains("Their split 2: at 1:23:20.00"), "race: the page");
                    WcTracker.TestServer = true;
                    return true;
                }),
                Until(1, 10, () => WcTracker.Json.Contains("\"race\"") && WcTracker.Json.Contains("1:30.0 ahead"), () => "race: the gap in the tracker", () =>
                {
                    WcTracker.TestStop();
                    WcTimer.TestFinish();
                }),
                (1, () =>
                {
                    var text = WcTimer.SummaryText();
                    Plugin.L.LogInfo("[wc test] race summary:\n" + text);
                    Check(text.Contains("Race against Dana (2:30:00.00): won, ") && text.Contains("Splits against Dana") && text.Contains("1:30.0 ahead"), "race: the summary");
                    var mine = RunFile.ReadFile(run.SaveRun() ?? "", out var error);
                    Check(mine != null && run.Refuse(mine) == null && mine.Items.Any(i => i.Key == marked.Name) && !WcTimer.Clock.Practice,
                          $"race: this run saved for a friend: {error ?? $"{mine?.Items.Count} events, {RunClock.Format(mine?.Final ?? 0)}"}");
                    foreach (var f in Directory.GetFiles(dir, "*" + RunFile.Extension)) File.Delete(f);
                    Directory.Delete(dir);
                    run.SetRace(null); run.TestRacesDir = null; run.TestShow = false; run.TestSplits = null;
                    return true;
                }),
            };
        }

        static List<(float, Func<bool>)> Plan_daily(string name)
        {
            var hashes = new List<string>();
            string text = WcRaceSeeds.Daily, flags = WcRaceSeeds.Flags();
            Func<bool> Gen(int n) => () =>
            {
                var id = WcSeeds.NewId(text) + $"-test{n}";
                made.Add(id);
                var err = WcGenerator.Start(text, flags, WcSeeds.DirFor(id));
                Check(err == null, $"daily: generation {n} of {text} started: {err ?? "ok"}");
                return err == null;
            };
            Action Take = () =>
            {
                WcGenerator.TakeResult(out _, out _, out _);
                var s = WcSeeds.Load(made.Last());
                hashes.Add(s?.Hash ?? "none");
                Plugin.L.LogInfo($"[wc test] daily: {made.Last()}: hash {s?.Hash}, flags {s?.Flags}");
            };
            return new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    var now = DateTime.UtcNow;
                    Check(Regex.IsMatch(text, @"^daily-\d{4}-\d{2}-\d{2}$") && text == "daily-" + now.ToString("yyyy-MM-dd") &&
                          Regex.IsMatch(WcRaceSeeds.Weekly, @"^weekly-\d{4}-W\d{2}$"), $"daily: {text}, {WcRaceSeeds.Weekly}");
                    Check(flags.Length > 10 && WcRaceSeeds.Preset == "moogle cup", $"daily: preset {WcRaceSeeds.Preset}: {flags}");
                    Check(WcScreen.RunPagesTest().Contains("race 3"), "daily: the Seed page's race rows: " + WcScreen.RunPagesTest());
                    return Gen(1)();
                }),
                Until(1, 150, () => !WcGenerator.Running, () => "daily: generation 1 done", Take),
                (0, Gen(2)),
                Until(1, 150, () => !WcGenerator.Running, () => "daily: generation 2 done", Take),
                (0, () =>
                {
                    Check(hashes.Count == 2 && hashes[0] != "none" && hashes[0] == hashes[1], $"daily: the same hash twice: {string.Join(" / ", hashes)}");
                    return true;
                }),
            };
        }

        static List<(float, Func<bool>)> Plan_practice(string name)
        {
            var (place, map, point) = TourWob.First(p => p.Name == "Figaro Castle");
            int party = 7;
            return new List<(float, Func<bool>)>
            {
                (0, () =>
                {
                    Check(!WcPractice.On && !WcTimer.Clock.Practice, "practice: off by default");
                    WcTimer.SetPractice();
                    Check(WcPractice.On && WcTimer.SummaryText().Contains("PRACTICE RUN") && WcTimer.LiveSplitStatus != "Connected",
                          $"practice: on, the run marked ({WcTimer.LiveSplitStatus})");
                    var pages = WcScreen.RunPagesTest();
                    var m = Regex.Match(pages, @"practice (\d+)");
                    Check(m.Success && int.Parse(m.Groups[1].Value) > 40, "practice: the Practice page: " + pages);
                    var k = OpenCheck();
                    WcPractice.ToggleCheck(k);
                    bool on = WcTrack.Done(k);
                    WcPractice.ToggleCheck(k);
                    Check(on && !WcTrack.Done(k), $"practice: {k.Name} marked done, then not done");
                    var s = WcSeeds.Active;
                    if (s.Bosses.Count > 0) party = s.Bosses[0].Party;
                    WcPractice.Do($"warp to {place}", () => WcEvents.GotoMap(map, point));
                    return true;
                }),
                Until(1, 15, () => WcPractice.Done == 1 && PrKit.MapScripts.MapId == map && WcTimer.MainState() == "Player",
                      () => $"practice: warped to {place} (map {PrKit.MapScripts.MapId})", () => WcPractice.Do($"fight party {party}", () => WcBattles.Queue(party))),
                Until(1, 20, () => WcTimer.MainState() == "Battle", () => $"practice: the refight started (party {party}, state {WcTimer.MainState()})"),
                (1, () =>
                {
                    WcTimer.TestFinish();
                    Check(WcTimer.Clock.Finished && WcTimer.Clock.Best == 0, $"practice: finished, no best time ({WcTimer.Clock.Best})");
                    return true;
                }),
            };
        }
    }
}
