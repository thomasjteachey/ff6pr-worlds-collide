using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using PrKit;

namespace WorldsCollide.PR
{
    // The copies of the game's own files Worlds Collide works from (the generator's vanilla folder,
    // its cache, the baseline, the Magicite folder) are made on the player's machine from their own
    // game: the mod is distributed and its zip carries none of them (tools/wc_gamedata.py,
    // PORTING.md "WC without the game's files"). generator/gamedata.json lists them; the setup
    // writes generator/vanilla/.complete (that manifest's id) last. Run from Plugin.Load before
    // anything reads them: this plugin loads before Magicite (BepInEx orders independent plugins
    // by GUID), so Magicite finds its folder made on the same start, no restart.
    static class WcGameData
    {
        const int TimeoutMs = 15 * 60 * 1000;
        public static string Error;     // the last setup's failure, for the Worlds Collide screen

        public static void EnsureSetUp()
        {
            var gen = WcDataDir.Generator;
            var manifest = Path.Combine(gen, "gamedata.json");
            if (!File.Exists(manifest)) return;     // a build from before the manifest: it carries the files
            string id;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                id = doc.RootElement.GetProperty("id").GetString() ?? "";
            }
            catch (Exception e)
            {
                Error = $"{manifest}: {e.Message}";
                Plugin.L.LogError("[wc] game data: " + Error);
                return;
            }
            var mark = Path.Combine(gen, "vanilla", ".complete");
            try
            {
                if (File.Exists(mark) && File.ReadAllText(mark).Trim() == id) return;
            }
            catch { }
            var script = Path.Combine(gen, "tools", "wc_gamedata.py");
            if (!File.Exists(script))
            {
                Error = $"no {script}";
                Plugin.L.LogError("[wc] game data can't be made: " + Error);
                return;
            }
            Plugin.L.LogInfo("[wc] game data: making Worlds Collide's copies of the game's files from this game (once, about ten seconds)");
            var output = new StringBuilder();
            var sw = Stopwatch.StartNew();
            // in the game's process when the bundle's Python allows (SeedGenerator.InProcess), else python.exe
            var code = WcGenerator.Gen.RunScript(script, new[] { "setup", "--game", BepInEx.Paths.GameRootPath, "--magicite", MagiciteDir.FolderPath("WorldsCollide") },
                                       TimeoutMs, line => { lock (output) output.AppendLine(line); }, out var runError);
            if (runError != null) Error = "the setup didn't run: " + runError;
            else if (code != 0) Error = $"the setup failed (exit {code})";
            string text;
            lock (output) text = output.ToString().TrimEnd();
            if (Error == null && File.Exists(mark))
            {
                Plugin.L.LogInfo($"[wc] game data made in {sw.Elapsed.TotalSeconds:0} s: {Last(text)}");
                return;
            }
            Error ??= "the setup didn't finish";
            Plugin.L.LogError($"[wc] game data: {Error}; seeds stay off until it works (it runs again next start):\n{Tail(text, 1500)}");
        }

        static string Last(string text)
        {
            var i = text.LastIndexOf('\n');
            return i < 0 ? text : text.Substring(i + 1);
        }

        static string Tail(string text, int n) => text.Length <= n ? text : text.Substring(text.Length - n);
    }
}
