using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PrKit;
using PrKit.Multiworld;

namespace WorldsCollide.PR
{
    static partial class WcScreen
    {
        static Task<ApWebRoom> roomLookup;
        static Task<ApWebRoom.Download> roomDownload;
        static ApWebRoom roomToChoose;
        static int roomSlotIndex;
        static ApWebRoom.Download roomToConnect;
        static string roomSeedDir;

        static bool JoiningRoom => roomLookup != null || roomDownload != null || roomToConnect != null;
        static bool ChangingSeed => WcGenerator.Running || JoiningRoom;
        internal static string RoomJoinTestFolder => Path.Combine(Path.GetTempPath(), "wc-room-join-test-" + Environment.ProcessId);

        internal static void EnterRoomLinkForTest(string link)
        {
            StartEdit("ap_room", link);
            CommitEdit();
        }

        static void RoomJoinRows(List<UiRow> rows, bool title)
        {
            rows.Add(new UiRow
            {
                Label = "Join from room link", Indent = 1, Disabled = !title || ChangingSeed,
                Value = roomLookup != null ? "Reading room..." : roomDownload != null ? "Downloading patch..."
                    : roomToConnect != null ? "Loading seed..." : "",
                Help = !title ? "Return to the title screen to join a new room."
                    : "Paste the archipelago.gg room link and confirm. WC downloads your patch, loads the seed, and connects. " +
                      "If the room uses a password, enter it below first. On Deck, Steam + X opens the keyboard.",
                Activate = () => StartEdit("ap_room", WcArchipelago.LastRoomLink),
            });
            if (roomToChoose != null)
                rows.Add(new UiRow
                {
                    Label = "Room slot", Indent = 1, Disabled = !title || ChangingSeed,
                    Value = roomToChoose.Players[roomSlotIndex].Name,
                    Help = "This room has multiple Worlds Collide slots. Left/Right: choose yours. A: join.",
                    Step = (direction, _) => roomSlotIndex = (roomSlotIndex + direction + roomToChoose.Players.Count) % roomToChoose.Players.Count,
                    Activate = () => DownloadRoomPatch(roomToChoose, roomToChoose.Players[roomSlotIndex]),
                });
        }

        static void StartRoomJoin(string link)
        {
            if (!GameScene.OnTitle() || ChangingSeed) return;
            try
            {
                var uri = ApWebRoom.RoomUri(link);
                WcArchipelago.RememberRoomLink(uri);
                roomToChoose = null;
                roomLookup = ApWebRoom.Open(uri, WcArchipelago.Room);
            }
            catch (Exception error) { RoomJoinError(error); }
        }

        static void DownloadRoomPatch(ApWebRoom room, ApWebRoom.Slot slot)
        {
            if (!GameScene.OnTitle()) return;
            roomToChoose = null;
            roomDownload = room.Fetch(slot, WcTestState.Running ? RoomJoinTestFolder : WcArchipelago.PatchFolder);
        }

        static void PollRoomJoin()
        {
            if (roomLookup?.IsCompleted == true)
            {
                var done = roomLookup;
                roomLookup = null;
                try
                {
                    var room = done.GetAwaiter().GetResult();
                    if (!GameScene.OnTitle()) { Say("Return to the title screen to join the Archipelago room."); return; }
                    if (room.Players.Count == 1) DownloadRoomPatch(room, room.Players[0]);
                    else
                    {
                        roomToChoose = room;
                        roomSlotIndex = 0;
                        for (int i = 0; i < room.Players.Count; i++)
                            if (room.Players[i].Name == WcArchipelago.Slot) roomSlotIndex = i;
                        Say("Choose your Worlds Collide slot on the Room slot row.");
                    }
                }
                catch (Exception error) { RoomJoinError(error); }
            }

            if (roomDownload?.IsCompleted != true) return;
            var downloaded = roomDownload;
            roomDownload = null;
            try
            {
                var patch = downloaded.GetAwaiter().GetResult();
                if (!GameScene.OnTitle()) { Say("Patch downloaded. Return to the title screen to join the room."); return; }
                var cached = WcSeeds.All().FirstOrDefault(s => s.Archipelago?.Patch == Path.GetFileName(patch.Path) &&
                    s.Archipelago.Slot == patch.Player.Name && s.Id.EndsWith("-test", StringComparison.Ordinal) == WcTestState.Running);
                if (cached != null)
                {
                    var error = cached.Id == WcSeeds.Active?.Id ? null : WcSeeds.Apply(cached);
                    if (error != null) Say("Couldn't apply the room seed: " + error, 12);
                    else ConnectRoom(patch);
                    return;
                }
                var generatorError = WcArchipelago.Generate(patch.Path);
                if (generatorError != null) { Say("Couldn't generate the room seed: " + generatorError, 12); return; }
                roomSeedDir = WcGenerator.OutDir;
                roomToConnect = patch;
            }
            catch (Exception error) { RoomJoinError(error); }
        }

        static ApWebRoom.Download TakeRoomJoin(string seedDir)
        {
            if (roomToConnect == null || roomSeedDir != seedDir) return null;
            var patch = roomToConnect;
            roomToConnect = null;
            roomSeedDir = null;
            return patch;
        }

        static void ConnectRoom(ApWebRoom.Download patch)
        {
            if (WcArchipelago.Seed?.Slot != patch.Player.Name)
            {
                Say("The active seed is for a different Archipelago slot.", 12);
                return;
            }
            WcArchipelago.ConnectHosted(patch);
            Say($"Seed ready. Connecting as {patch.Player.Name}; choose New Game to play.", 12);
        }

        static void RoomJoinError(Exception error)
        {
            var message = error is OperationCanceledException ? "Archipelago took too long to respond. Try the room link again." : error.Message;
            Say("Couldn't join the Archipelago room: " + message, 14);
        }
    }
}
