using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace WorldsCollide.PR
{
    // A Worlds Collide run's clock, without the game (WcTimer feeds it; Wc.Tests tests it).
    // Load-free time: the frames the game is loading don't count, and one long frame (a stall
    // while something loads, slower on the Steam Deck) counts as at most MaxFrame, so a PC and a
    // Deck racing the same seed get comparable times. One run per seed: it starts at a New Game,
    // carries on across saves, loads and restarts (loading an older save never takes time back)
    // and ends when final Kefka falls.
    sealed class RunClock
    {
        public const double MaxFrame = 0.1;

        public sealed class Split
        {
            public string Key = "", Name = "";
            public double Time;
        }

        public double Seconds;           // load-free time so far
        public bool Started, Finished;
        public double Final;             // the finished time
        public double Best;              // the seed's best finished time (0: none yet)
        public int Runs;                 // runs started on this seed
        public List<Split> Splits = new List<Split>();

        public void Start()
        {
            Seconds = 0;
            Started = true;
            Finished = false;
            Final = 0;
            Splits.Clear();
            Runs++;
        }

        public bool Running => Started && !Finished;

        // one frame: dt seconds of real time; counting false = a load, the title screen and so on
        public void Tick(double dt, bool counting)
        {
            if (!Running || !counting || double.IsNaN(dt) || dt <= 0) return;
            Seconds += Math.Min(dt, MaxFrame);
        }

        public bool HasSplit(string key) => Splits.Any(s => s.Key == key);

        // a split at the current time (once per key and run)
        public bool AddSplit(string key, string name)
        {
            if (!Running || HasSplit(key)) return false;
            Splits.Add(new Split { Key = key, Name = name, Time = Seconds });
            return true;
        }

        public bool Finish(string name = "Kefka")
        {
            if (!Running) return false;
            AddSplit("final", name);
            Finished = true;
            Final = Seconds;
            if (Best <= 0 || Final < Best) Best = Final;
            return true;
        }

        // 1:23:45.67 (h:mm:ss.ff; under an hour m:ss.ff)
        public static string Format(double seconds, bool hundredths = true)
        {
            if (seconds < 0 || double.IsNaN(seconds)) seconds = 0;
            long cs = (long)Math.Floor(seconds * 100 + 1e-6);
            long h = cs / 360000, m = cs / 6000 % 60, s = cs / 100 % 60, f = cs % 100;
            var main = h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}";
            return hundredths ? $"{main}.{f:00}" : main;
        }

        // LiveSplit's game time: h:mm:ss.fff, hours past 24 as they are
        public static string LiveSplitTime(double seconds)
        {
            if (seconds < 0 || double.IsNaN(seconds)) seconds = 0;
            long ms = (long)Math.Floor(seconds * 1000 + 1e-6);
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}.{3:000}",
                ms / 3600000, ms / 60000 % 60, ms / 1000 % 60, ms % 1000);
        }

        sealed class Json
        {
            public double seconds { get; set; }
            public bool started { get; set; }
            public bool finished { get; set; }
            public double final { get; set; }
            public double best { get; set; }
            public int runs { get; set; }
            public List<JsonSplit> splits { get; set; } = new List<JsonSplit>();
        }

        sealed class JsonSplit
        {
            public string key { get; set; } = "";
            public string name { get; set; } = "";
            public double time { get; set; }
        }

        public string ToJson() => JsonSerializer.Serialize(new Json
        {
            seconds = Seconds, started = Started, finished = Finished, final = Final, best = Best, runs = Runs,
            splits = Splits.Select(s => new JsonSplit { key = s.Key, name = s.Name, time = s.Time }).ToList(),
        }, new JsonSerializerOptions { WriteIndented = true });

        public static RunClock FromJson(string text)
        {
            var c = new RunClock();
            if (string.IsNullOrWhiteSpace(text)) return c;
            try
            {
                var j = JsonSerializer.Deserialize<Json>(text);
                if (j == null) return c;
                c.Seconds = j.seconds; c.Started = j.started; c.Finished = j.finished; c.Final = j.final;
                c.Best = j.best; c.Runs = j.runs;
                if (j.splits != null)
                    c.Splits = j.splits.Select(s => new Split { Key = s.key ?? "", Name = s.name ?? "", Time = s.time }).ToList();
            }
            catch (Exception) { }
            return c;
        }
    }
}
