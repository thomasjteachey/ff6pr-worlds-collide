using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BepInEx.Configuration;

namespace WorldsCollide.PR
{
    // The autotracker (WC 0.6.21): the run's state as JSON, so community trackers and OBS overlays update
    // themselves. BepInEx/WorldsCollide/tracker.json (written whole to a .tmp then moved over, only when it
    // changed, at most once a second) and, with [Tracker] Server on, http://127.0.0.1:<Port>/tracker.json
    // plus an overlay page at / (TrackerServer). What it says is what the Track pages compute (WcTrack):
    // the seed, the time, every check (gate, done), the characters and espers found, the objectives with
    // their conditions, bosses and dragons.
    static class WcTracker
    {
        static ConfigEntry<bool> fileEntry, serverEntry;
        static ConfigEntry<int> portEntry;
        static readonly TrackerServer server = new TrackerServer();
        static string last = "";
        static float next;
        internal static int Writes;           // tests
        internal static bool TestServer;      // tests: a server on a free port, the file as tracker-test.json

        internal const string FileName = "tracker.json", TestFileName = "tracker-test.json";
        internal static string FilePath => Path.Combine(WcDataDir.Root, WcTestState.Running ? TestFileName : FileName);
        internal static int ServerPort => server.Port;
        internal static string ServerStatus => server.Status;
        internal static string Json => last;

        public static void Init(ConfigFile cfg)
        {
            fileEntry = cfg.Bind("Tracker", "File", true,
                "Write the run's state (seed, time, checks, characters, espers, objectives) to BepInEx/WorldsCollide/tracker.json once a second when it changes, for autotrackers.");
            serverEntry = cfg.Bind("Tracker", "Server", false,
                "Serve the same JSON at http://127.0.0.1:<Port>/tracker.json (CORS open) and an overlay page at http://127.0.0.1:<Port>/ for OBS browser sources. This computer only.");
            portEntry = cfg.Bind("Tracker", "Port", 16840, "The tracker server's port.");
            server.Log = m => Plugin.L.LogInfo(m);
        }

        internal static bool FileOn => fileEntry?.Value ?? false;
        internal static bool ServerOn => serverEntry?.Value ?? false;
        internal static int Port => portEntry?.Value ?? 16840;
        internal static void ToggleFile() { if (fileEntry != null) fileEntry.Value = !fileEntry.Value; }
        internal static void ToggleServer() { if (serverEntry != null) serverEntry.Value = !serverEntry.Value; }

        public static void Update(bool onTitle)
        {
            if (!Plugin.WcMode) return;
            float now = UnityEngine.Time.unscaledTime;
            if (now < next) return;
            next = now + 1;
            bool test = WcTestState.Running;
            bool serve = test ? TestServer : ServerOn;
            if (serve && server.Port == 0) server.Start(test ? 0 : Port);
            else if (!serve && server.Port != 0) server.Stop();
            if (!(test ? TestServer : FileOn) && !serve) return;
            string json;
            try { json = Build(onTitle); }
            catch (Exception e) { WcRunner.WarnOnce("tracker-build", e); return; }
            if (json == last) return;
            last = json;
            server.Json = json;
            if (!(test ? TestServer : FileOn)) return;
            try
            {
                var path = FilePath;
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                Writes++;
            }
            catch (Exception e) { WcRunner.WarnOnce("tracker-write", e); }
        }

        internal static void TestStop()
        {
            TestServer = false;
            server.Stop();
            try { if (File.Exists(Path.Combine(WcDataDir.Root, TestFileName))) File.Delete(Path.Combine(WcDataDir.Root, TestFileName)); } catch (Exception) { }
        }

        static string Build(bool onTitle)
        {
            var s = WcSeeds.Active;
            var c = WcTimer.Clock;
            var root = new Dictionary<string, object>
            {
                ["mod"] = "Worlds Collide (Pixel Remaster)",
                ["version"] = Plugin.Version,
                ["onTitle"] = onTitle,
                ["seed"] = s?.SeedText ?? "",
                ["hash"] = s?.Hash ?? "",
                ["preset"] = s?.Preset ?? "",
                ["flags"] = s?.Flags ?? "",
                ["practice"] = c.Practice,
                ["time"] = new Dictionary<string, object>
                {
                    ["started"] = c.Started, ["running"] = c.Running, ["finished"] = c.Finished,
                    ["seconds"] = Math.Floor(c.Seconds), ["final"] = Math.Round(c.Final, 2), ["best"] = Math.Round(c.Best, 2),
                    ["text"] = c.Started ? RunClock.Format(c.Finished ? c.Final : c.Seconds, c.Finished) : "",
                },
            };
            if (s != null && !onTitle)
            {
                var checks = WcTrack.Checks;
                root["checks"] = new Dictionary<string, object>
                {
                    ["done"] = checks.Count(WcTrack.Done), ["total"] = checks.Count, ["ported"] = WcTrack.Ported, ["gated"] = WcTrack.Gating,
                    ["list"] = checks.Select(k => new Dictionary<string, object>
                    {
                        ["name"] = k.Name, ["gate"] = k.Gate > 0 ? WcTrack.CharacterNames[k.Gate] : "", ["done"] = WcTrack.Done(k), ["ported"] = k.Flag >= 0,
                    }).ToList(),
                };
                var found = Enumerable.Range(1, 14).Where(WcEvents.IsRecruited).ToList();
                root["characters"] = new Dictionary<string, object>
                {
                    ["found"] = found.Count,
                    ["list"] = Enumerable.Range(1, 14).Select(id => new Dictionary<string, object> { ["id"] = id, ["name"] = WcTrack.CharacterNames[id], ["found"] = found.Contains(id) }).ToList(),
                };
                var espers = WcTrack.EsperIds();
                root["espers"] = new Dictionary<string, object> { ["found"] = espers.Count, ["list"] = espers.Select(WcEvents.ContentName).ToList() };
                root["objectives"] = s.Objectives.Select((o, i) => new Dictionary<string, object>
                {
                    ["letter"] = o.Letter, ["result"] = o.Result, ["required"] = o.Required,
                    ["met"] = o.Conditions.Count(k => WcTrack.Met(k) == true),
                    ["complete"] = WcObjectives.IsComplete(i) || WcTrack.Complete(o),
                    ["conditions"] = o.Conditions.Select(k => new Dictionary<string, object>
                    {
                        ["type"] = k.Type, ["text"] = k.Text, ["met"] = WcTrack.Met(k), ["progress"] = WcTrack.Progress(k),
                    }).ToList(),
                }).ToList();
                root["bosses"] = new Dictionary<string, object> { ["defeated"] = WcTrack.BossesDefeated(), ["total"] = s.Bosses.Count };
                root["dragons"] = new Dictionary<string, object> { ["defeated"] = WcTrack.DragonsDefeated(), ["total"] = 8 };
                root["battles"] = c.Battles;
                root["deaths"] = c.Deaths;
            }
            return JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true });
        }
    }
}
