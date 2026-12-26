using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using PrKit.Seeds;

namespace WorldsCollide.PR
{
    // The autotracker (WC 0.6.21): the kit's (PrKit/Seeds/RunTracker.cs) with what the Track pages compute (WcTrack):
    // every check (gate, done), the characters and espers found, the objectives with their conditions, bosses and
    // dragons. BepInEx/WorldsCollide/tracker.json and, with [Tracker] Server on, a local web server.
    static class WcTracker
    {
        internal static readonly RunTracker Run = new RunTracker
        {
            Mod = "Worlds Collide (Pixel Remaster)", Version = Plugin.Version, Timer = WcTimer.Run, Dir = () => WcDataDir.Root,
            FileSetting = "Write the run's state (seed, time, checks, characters, espers, objectives) to BepInEx/WorldsCollide/tracker.json once a second when it changes, for autotrackers.",
            Overlay = TrackerServer.OverlayPage(WcRunText.OverlayTitle, WcRunText.OverlayCounts),
            Fill = Fill,
        };

        public static void Init(ConfigFile cfg) => Run.Init(cfg);
        public static void Update(bool onTitle) => Run.Update(onTitle);

        // tests
        internal static string FilePath => Run.FilePath;
        internal static int ServerPort => Run.ServerPort;
        internal static string ServerStatus => Run.ServerStatus;
        internal static string Json => Run.Json;
        internal static int Writes => Run.Writes;
        internal static bool TestServer { get => Run.TestServer; set => Run.TestServer = value; }
        internal static void TestStop() => Run.TestStop();

        static void Fill(Dictionary<string, object> root, SeedInfo info)
        {
            var s = (WcSeeds.Seed)info;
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
        }
    }
}
