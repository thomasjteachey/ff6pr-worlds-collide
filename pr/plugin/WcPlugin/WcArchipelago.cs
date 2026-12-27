using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BepInEx.Configuration;
using Last.Interpreter;
using Last.Management;
using PrKit.Multiworld;
using UnityEngine;

namespace WorldsCollide.PR
{
    // Archipelago (multiworld) games of Worlds Collide. The FF6 WC apworld is used as it is: the host makes the
    // multiworld, the player gets their .apff6wc patch (the room page / the host's zip) and puts it in
    // BepInEx/WorldsCollide/archipelago (or Downloads). "Generate from patch" on the WC screen makes the seed
    // from the patch's flags and placements (tools/wc_ap.py); "Connect" joins the server. The client, the room page
    // and the session's rules are the kit's (PrKit/Multiworld); here is what this game knows.
    //  checks: each check reward given (WcEvents.Reward) is its AP location (the seed's archipelago.locations)
    //          -> LocationChecks; rewards that are someone else's item are ["ap", 0] in the seed and show
    //          what they were (LocationScouts at connect), as the SNES ROM shows "ArchplgoItem"
    //  items:  ReceivedItems applied on the field (no menu, event or battle; not during the moogle defense):
    //          characters join, espers and items are added, as WC's checks give them. The count applied
    //          lives in the save (ScenarioFlag4 115-126, a 12-bit number: the SNES client keeps it in SRAM),
    //          so loading an older save gets the later items again, as on the SNES.
    //  goal:   final Kefka's defeat (the ending's first call) -> StatusUpdate 30 (not in practice runs)
    // Checks made while offline wait in the seed's archipelago_checks.json (tests: archipelago_checks-test.json)
    // and go out on connecting. Test runs never write the player's settings ([Archipelago] in the config).
    static class WcArchipelago
    {
        internal const string Game = "Final Fantasy 6 Worlds Collide";
        internal static readonly ApGame Room = new ApGame(Game, "Worlds Collide", new ApGame.PatchFile(".apff6wc", "gen_data.json"));
        internal const int CountFlag = 115, CountBits = 12;    // ScenarioFlag4 115..126 (free in WC's 0-131)
        const int MoogleOffered = 130;                          // ScenarioFlag4 (tools/wc_events.py MOOGLE_OFFERED)

        static ConfigEntry<string> hostCfg, slotCfg, lastRoomLinkCfg;
        static ConfigEntry<int> portCfg;
        static ConfigEntry<bool> autoCfg;
        internal static string Host = "localhost", Slot = "", Password = "";
        internal static int Port = 38281;
        static readonly Session session = new Session();
        static bool onTitle;

        internal static ApClient Client => session.Client;
        internal static string LastReceived => session.LastReceived;
        internal static string LastSent => session.LastSent;

        public static void Init(ConfigFile cfg)
        {
            hostCfg = cfg.Bind("Archipelago", "Host", "localhost", "The Archipelago server (archipelago.gg, localhost, an address; host:port works too).");
            portCfg = cfg.Bind("Archipelago", "Port", 38281, "The server's port (the room page shows it).");
            slotCfg = cfg.Bind("Archipelago", "Slot", "", "Your slot name (empty: the patch's).");
            lastRoomLinkCfg = cfg.Bind("Archipelago", "LastRoomLink", "", "The last room URL entered in Join from room link.");
            autoCfg = cfg.Bind("Archipelago", "AutoConnect", true, "Connect by itself when a game of an Archipelago seed is loaded.");
            Host = hostCfg.Value; Port = portCfg.Value; Slot = slotCfg.Value; session.AutoConnect = autoCfg.Value;
        }

        static void SaveSettings()
        {
            if (WcTestState.Running || hostCfg == null) return;   // test runs never write the player's files
            hostCfg.Value = Host; portCfg.Value = Port; slotCfg.Value = Slot; autoCfg.Value = session.AutoConnect;
        }

        internal static string LastRoomLink => lastRoomLinkCfg?.Value ?? "";

        internal static void RememberRoomLink(Uri room)
        {
            if (!WcTestState.Running && lastRoomLinkCfg != null) lastRoomLinkCfg.Value = room.AbsoluteUri;
        }

        internal static WcSeeds.ApSeed Seed => WcSeeds.Active?.Archipelago;
        internal static bool Active => Plugin.WcMode && Seed != null;
        static string SlotName => Slot != "" ? Slot : Seed?.Slot ?? "";

        // --- patch files ------------------------------------------------------------------------------

        internal static string PatchFolder => Path.Combine(WcDataDir.Root, "archipelago");

        internal static List<string> PatchFiles()
        {
            var dirs = new List<string> { PatchFolder };
            try
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(home)) { dirs.Add(Path.Combine(home, "Downloads")); dirs.Add(Path.Combine(home, "Desktop")); }
            }
            catch (Exception) { }
            var files = new List<string>();
            foreach (var d in dirs)
                try { if (Directory.Exists(d)) files.AddRange(Directory.GetFiles(d, "*.apff6wc")); }
                catch (Exception) { }
            return files.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(File.GetLastWriteTimeUtc).ToList();
        }

        // the seed's name for a patch: its multiworld seed and slot, so the same patch makes the same seed
        internal static string SeedFor(string patch)
        {
            var name = Path.GetFileNameWithoutExtension(patch);
            if (System.Text.RegularExpressions.Regex.IsMatch(name, @"\Aap-room-([a-f0-9]{16})-p(\d+)\z")) return name;
            var m = System.Text.RegularExpressions.Regex.Match(name, @"AP_?(\d+)_P(\d+)");
            var core = m.Success ? $"ap{m.Groups[1].Value.Substring(Math.Max(0, m.Groups[1].Value.Length - 8))}-p{m.Groups[2].Value}"
                                 : "ap-" + new string(name.Where(char.IsLetterOrDigit).Take(16).ToArray());
            return core.ToLowerInvariant();
        }

        internal static string Generate(string patch)
        {
            var seed = SeedFor(patch);
            var id = WcSeeds.NewId(seed) + (WcTestState.Running ? "-test" : "");
            return WcGenerator.Gen.Start(seed, "", WcSeeds.DirFor(id), ("ap", patch));
        }

        // --- the connection ---------------------------------------------------------------------------

        internal static void Connect()
        {
            if (!Active) { WcScreen.Toast("Archipelago: make or pick an Archipelago seed first."); return; }
            session.Connect();
        }

        internal static void ConnectHosted(ApWebRoom.Download patch)
        {
            Host = ApWebRoom.Host;
            Port = patch.Port;
            Slot = patch.Player.Name;
            SaveSettings();
            Connect();
        }

        internal static void Disconnect() => session.Disconnect();

        internal static string Status() => Active ? session.Status() : "not an Archipelago seed";

        internal static void Update(bool title)
        {
            try
            {
                onTitle = title;
                session.Update(Time.realtimeSinceStartup);
            }
            catch (Exception e) { WcRunner.WarnOnce("archipelago", e); }
        }

        // what the kit's session (PrKit/Multiworld/ApSession.cs) needs to know of this game
        sealed class Session : ApSession
        {
            protected override string Seed => Active ? WcSeeds.Active.Id : null;
            protected override string SlotName => WcArchipelago.SlotName;
            protected override string PendingFile => WcSeeds.Active?.Dir is { } dir ? PendingPath(dir) : null;
            protected override bool Playing => !onTitle && WcEvents.Flag(DataStorage.Category.kScenarioFlag4, WcEvents.WcGameFlag) == 1;
            protected override bool CanReceive => !WcScreen.Open && WcTimer.MainState() == "Player" && !WcEvents.EventBusy() &&
                                                  WcEvents.Flag(DataStorage.Category.kScenarioFlag4, MoogleOffered) != 1;
            protected override int Applied { get => AppliedCount; set => AppliedCount = value; }
            protected override ApClient NewClient() => new ApClient
            {
                Game = Game, Host = Host, Port = Port, Slot = SlotName, Password = Password,
                Log = line => Plugin.L.LogInfo(line),
            };
            protected override long LocationId(ApClient c, string name) => c.LocationId(name);
            protected override string Give(ApClient c, ApClient.NetItem i) => Apply(c, i);
            protected override void Show(string text) => WcScreen.Toast(text);
            protected override void Log(string line) => Plugin.L.LogInfo(line);
            protected override void Warn(string what, Exception e) => WcRunner.WarnOnce("ap " + what, e);
            protected override IEnumerable<string> ToScout() =>
                WcArchipelago.Seed is { } s ? s.Locations.Keys.Where(n => !s.Local.ContainsKey(n)) : Array.Empty<string>();

            // the checks the loaded save has done, by their events (one with several rewards can't be told apart)
            protected override IEnumerable<string> DoneInSave()
            {
                var s = WcArchipelago.Seed;
                foreach (var tc in WcTrack.Checks.Where(WcTrack.Done))
                {
                    var sc = WcSeeds.Active.Checks.Values.FirstOrDefault(k => k.Event == tc.Name);
                    if (sc == null) continue;
                    var names = s.Locations.Where(kv => kv.Value.Module == sc.Module).Select(kv => kv.Key).ToList();
                    if (names.Count == 1) yield return names[0];
                }
            }
        }

        // --- checks -----------------------------------------------------------------------------------

        // WcEvents.Reward gave check `module`'s n-th reward
        internal static void Rewarded(WcSeeds.Check check, int n)
        {
            if (!Active || check == null) return;
            var name = Seed.Locations.FirstOrDefault(kv => kv.Value.Module == check.Module && kv.Value.N == n).Key;
            if (name != null) session.Checked(name);
        }

        // the reward line for someone else's item at our check
        internal static string RemoteText(WcSeeds.Check check, int n)
        {
            var s = Seed;
            var name = s?.Locations.FirstOrDefault(kv => kv.Value.Module == check.Module && kv.Value.N == n).Key;
            var c = Client;
            var item = name == null || c == null ? null : c.Scouted(c.LocationId(name));
            if (item == null) return "<CT>Found an item for another world!";
            var who = c.PlayerOf(item.Player);
            return item.Player == c.MySlot ? $"<CT>Found your {c.NameFor(item)}!" : $"<CT>Found {who.Alias}'s {c.NameFor(item)}!";
        }

        internal static string RemoteName(WcSeeds.Check check, int n)
        {
            var t = RemoteText(check, n).Replace("<CT>", "");
            return t.StartsWith("Found ") ? t.Substring(6).TrimEnd('!') : "an Archipelago item";
        }

        static string PendingPath(string dir) => Path.Combine(dir, WcTestState.Running ? "archipelago_checks-test.json" : "archipelago_checks.json");

        internal static void ForgetTestFiles()
        {
            var dir = WcSeeds.Active?.Dir;
            if (dir == null) return;
            try { File.Delete(Path.Combine(dir, "archipelago_checks-test.json")); } catch (Exception) { }
        }

        // --- items ------------------------------------------------------------------------------------

        internal static int AppliedCount
        {
            get
            {
                int n = 0;
                for (int b = 0; b < CountBits; b++)
                    if (WcEvents.Flag(DataStorage.Category.kScenarioFlag4, CountFlag + b) == 1) n |= 1 << b;
                return n;
            }
            set
            {
                for (int b = 0; b < CountBits; b++)
                    DataStorage.Instance?.Set(DataStorage.Category.kScenarioFlag4, CountFlag + b, (value >> b) & 1);
            }
        }

        // An item of our own that our own check gave here (WcEvents.Reward adds it); a character or an esper joins once anyway.
        internal static bool GivenByCheck(ApClient.NetItem i, int mySlot, string kind) => kind == "item" && ApClient.FoundHere(i, mySlot);

        // gives one received item; the line to show, or null when nothing was given
        static string Apply(ApClient c, ApClient.NetItem i)
        {
            var name = c.OurItemName(i.Item);
            var s = Seed;
            if (s == null || !s.Items.TryGetValue(name, out var r))
            {
                Plugin.L.LogInfo($"[ap] received {name}: nothing to give in this game");
                return null;
            }
            if (GivenByCheck(i, c.MySlot, r.Kind)) return null;
            var from = i.Player == c.MySlot ? "" : $" from {c.PlayerOf(i.Player).Alias}";
            if (r.Kind == "character")
            {
                if (WcEvents.IsRecruited(r.Id)) return null;
                WcEvents.Join(r.Id);
                Plugin.L.LogInfo($"[ap] received character {name} ({r.Id}){from}");
                return $"{name} joined{from}!";
            }
            var udm = UserDataManager.Instance();
            var client = new OwnedItemClient();
            if (r.Kind == "esper")
            {
                if (udm.OwnedMagicStoneList.Contains(r.Id)) return null;
                client.AddMagicStone(r.Id);
                if (!udm.OwnedMagicStoneList.Contains(r.Id)) udm.OwnedMagicStoneList.Add(r.Id);
                Plugin.L.LogInfo($"[ap] received esper {name} ({r.Id}){from}");
                return $"Received {name} magicite{from}!";
            }
            client.AddOwnedItem(r.Id, 1);
            Plugin.L.LogInfo($"[ap] received item {name} ({r.Id}){from}");
            return $"Received {name}{from}!";
        }

        // --- the goal ---------------------------------------------------------------------------------

        // the ending began: final Kefka is down (WcEvents.SystemCall_Prefix)
        internal static void Goal()
        {
            if (!Active || WcPractice.On) return;
            session.Goal();
            Plugin.L.LogInfo("[ap] goal: final Kefka is down");
        }

        internal static string Report() => $"active {Active}, {session.Report()}";

        internal static void SetForTest(string host, int port, string slot, string password)
        {
            Host = host; Port = port; Slot = slot; Password = password;
        }

        // --- the WC screen's rows --------------------------------------------------------------------

        static int patchIndex;

        internal static void Edited(string what, string text)
        {
            text = (text ?? "").Trim();
            switch (what)
            {
                case "ap_host": Host = text == "" ? "localhost" : text; break;
                case "ap_port": if (int.TryParse(text, out int p) && p > 0 && p < 65536) Port = p; break;
                case "ap_slot": Slot = text; break;
                case "ap_password": Password = text; break;
            }
            SaveSettings();
        }

        internal static string ScreenPatch(List<string> files)
        {
            if (files.Count == 0) return "(none found)";
            patchIndex = Math.Max(0, Math.Min(patchIndex, files.Count - 1));
            return Path.GetFileName(files[patchIndex]);
        }

        internal static void StepPatch(int dir, int count)
        {
            if (count > 0) patchIndex = (patchIndex + dir + count) % count;
        }

        internal static string PickedPatch(List<string> files) => files.Count == 0 ? null : files[Math.Max(0, Math.Min(patchIndex, files.Count - 1))];
    }

    static partial class WcScreen
    {
        static List<UiRow> ArchipelagoRows(bool title)
        {
            var rows = new List<UiRow>();
            rows.Add(new UiRow { Header = true, Label = "Archipelago (multiworld)" });
            RoomJoinRows(rows, title);
            var files = WcArchipelago.PatchFiles();
            var patch = WcArchipelago.PickedPatch(files);
            rows.Add(new UiRow
            {
                Label = "Patch file",
                Value = WcArchipelago.ScreenPatch(files),
                Indent = 1,
                Help = $"Your .apff6wc from the multiworld (the room page or the host). Put it in {WcArchipelago.PatchFolder} " +
                       "(Downloads and Desktop are looked in too). Left/Right: another one.",
                Step = (d, _) => WcArchipelago.StepPatch(d, files.Count),
            });
            rows.Add(new UiRow
            {
                Label = WcGenerator.Running ? $"Generating... {WcGenerator.Status}" : "Generate from the patch",
                Indent = 1,
                Disabled = !title || ChangingSeed || patch == null,
                Help = !title ? "Return to the title screen to make a seed." : patch == null ? "No patch file found." :
                       "Makes the Worlds Collide seed of your slot (the patch's flags; its checks hold the multiworld's items). Then New Game and Connect.",
                Activate = () =>
                {
                    var err = WcArchipelago.Generate(patch);
                    Say(err ?? "Generating the Archipelago seed... (you can close this screen)", err == null ? 3 : 10);
                },
            });
            rows.Add(ApEdit("Server", "ap_host", WcArchipelago.Host, "The server's address: archipelago.gg, localhost, an IP (host:port works too). A: type it."));
            rows.Add(ApEdit("Port", "ap_port", WcArchipelago.Port.ToString(), "The room's port (the room page shows it). A: type it."));
            var seed = WcArchipelago.Seed;
            rows.Add(ApEdit("Slot name", "ap_slot", WcArchipelago.Slot == "" ? (seed?.Slot ?? "") : WcArchipelago.Slot,
                            "Your slot's name in the multiworld (empty: the patch's). A: type it."));
            rows.Add(ApEdit("Password", "ap_password", WcArchipelago.Password == "" ? "" : new string('*', WcArchipelago.Password.Length),
                            "The room's password, if it has one (not saved). A: type it.", WcArchipelago.Password));
            bool connected = WcArchipelago.Client != null;
            rows.Add(new UiRow
            {
                Label = connected ? "Disconnect" : "Connect",
                Value = WcArchipelago.Status(),
                Indent = 1,
                Disabled = !WcArchipelago.Active,
                Help = !WcArchipelago.Active ? "Generate or pick an Archipelago seed first." :
                       "Joins the multiworld: your checks go out, other players' items come in (on the field). Reconnects by itself.",
                Activate = () => { if (WcArchipelago.Client != null) WcArchipelago.Disconnect(); else WcArchipelago.Connect(); },
            });
            return rows;
        }

        static UiRow ApEdit(string label, string key, string value, string help, string editValue = null) => new UiRow
        {
            Label = label,
            Value = editing == key ? editBuffer + "_" : value == "" ? "(none)" : value,
            Indent = 1,
            Help = help,
            Activate = () => StartEdit(key, editValue ?? value),
        };

        // the Track menu's Checks page: the connection and the last item in and out
        static List<UiRow> ArchipelagoTrackRows()
        {
            var rows = new List<UiRow>();
            if (!WcArchipelago.Active) return rows;
            rows.Add(new UiRow { Header = true, Label = "Archipelago: " + WcArchipelago.Status() });
            if (WcArchipelago.LastReceived != "" || WcArchipelago.LastSent != "")
                rows.Add(new UiRow { Header = true, Label = $"Last in: {(WcArchipelago.LastReceived == "" ? "-" : WcArchipelago.LastReceived)}   Last out: {(WcArchipelago.LastSent == "" ? "-" : WcArchipelago.LastSent)}" });
            return rows;
        }
    }
}
