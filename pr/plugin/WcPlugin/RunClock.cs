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

        // the run's record for the end-of-run summary (WC 0.6.21): checks, characters, espers, bosses and
        // objectives in the order they were done, battles fought, party KOs, and whether it's a practice run
        public sealed class Event
        {
            public string Kind = "", Key = "", Name = "";
            public double Time;
        }
        public List<Event> Events = new List<Event>();
        public int Battles, Deaths;
        public bool Practice;            // practice mode was on in this run: no LiveSplit, no best time

        public void Start()
        {
            Seconds = 0;
            Started = true;
            Finished = false;
            Final = 0;
            Splits.Clear();
            Events.Clear();
            Battles = Deaths = 0;
            Practice = false;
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
            if (!Practice && (Best <= 0 || Final < Best)) Best = Final;   // a practice run never sets the seed's best
            return true;
        }

        // something done in the run (kind: check, character, esper, boss, objective), once per kind and key
        public bool AddEvent(string kind, string key, string name)
        {
            if (!Running || Events.Any(e => e.Kind == kind && e.Key == key)) return false;
            Events.Add(new Event { Kind = kind, Key = key, Name = name, Time = Seconds });
            return true;
        }

        public void AddBattle() { if (Running) Battles++; }
        public void AddDeath() { if (Running) Deaths++; }

        public IEnumerable<Event> Of(string kind) => Events.Where(e => e.Kind == kind);

        // the end-of-run summary as text (the .txt beside run_timer.json; maxChars > 0: cut to fit, for
        // Discord's 2000-character messages, as a code block)
        public string Summary(string title, string seedLine, int maxChars = 0)
        {
            var head = new List<string> { title, seedLine };
            head.Add((Finished ? "Final time " + Format(Final) : Started ? "Time so far " + Format(Seconds) + " (not finished)" : "Not started") +
                     " (load-free)" + (Practice ? "  PRACTICE RUN" : ""));
            if (Best > 0 && !Practice) head.Add("Best on this seed " + Format(Best));
            head.Add($"Battles {Battles}, party KOs {Deaths}");
            var parts = new List<(string Title, List<string> Lines)>();
            void Part(string kind, string heading)
            {
                var lines = Of(kind).Select(e => $"{Format(e.Time, false),8}  {e.Name}").ToList();
                if (lines.Count > 0) parts.Add(($"{heading} ({lines.Count})", lines));
            }
            Part("objective", "Objectives");
            Part("check", "Checks");
            Part("character", "Characters");
            Part("esper", "Espers");
            Part("boss", "Bosses");
            string Build(int keep)
            {
                var sb = new System.Text.StringBuilder();
                if (maxChars > 0) sb.Append("```\n");
                foreach (var h in head) sb.Append(h).Append('\n');
                foreach (var (t, lines) in parts)
                {
                    sb.Append('\n').Append(t).Append('\n');
                    foreach (var l in lines.Take(keep)) sb.Append(l).Append('\n');
                    if (lines.Count > keep) sb.Append($"  ... {lines.Count - keep} more").Append('\n');
                }
                if (maxChars > 0) sb.Append("```");
                return sb.ToString();
            }
            int most = parts.Count == 0 ? 0 : parts.Max(p => p.Lines.Count);
            var text = Build(most);
            for (int keep = most - 1; maxChars > 0 && text.Length > maxChars && keep >= 0; keep--) text = Build(keep);
            return text;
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
            public List<JsonEvent> events { get; set; } = new List<JsonEvent>();
            public int battles { get; set; }
            public int deaths { get; set; }
            public bool practice { get; set; }
        }

        sealed class JsonEvent
        {
            public string kind { get; set; } = "";
            public string key { get; set; } = "";
            public string name { get; set; } = "";
            public double time { get; set; }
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
            events = Events.Select(e => new JsonEvent { kind = e.Kind, key = e.Key, name = e.Name, time = e.Time }).ToList(),
            battles = Battles, deaths = Deaths, practice = Practice,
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
                if (j.events != null)
                    c.Events = j.events.Select(e => new Event { Kind = e.kind ?? "", Key = e.key ?? "", Name = e.name ?? "", Time = e.time }).ToList();
                c.Battles = j.battles; c.Deaths = j.deaths; c.Practice = j.practice;
            }
            catch (Exception) { }
            return c;
        }
    }

    // Seed of the day / week (WC 0.6.21): a seed text from the UTC date, made with a fixed preset, so
    // racers anywhere play the same seed with no organising and no server (same seed + flags = same hash)
    static class RaceSeeds
    {
        public static string Daily(DateTime utc) => "daily-" + utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // ISO 8601 weeks (Monday first; week 1 holds the year's first Thursday)
        public static string Weekly(DateTime utc) =>
            string.Format(CultureInfo.InvariantCulture, "weekly-{0}-W{1:00}", ISOWeek.GetYear(utc), ISOWeek.GetWeekOfYear(utc));
    }
}
