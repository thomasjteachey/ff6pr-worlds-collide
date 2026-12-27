using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using PrKit.Multiworld;

static partial class Program
{
    static readonly ApGame WcRoom = new ApGame("Final Fantasy 6 Worlds Collide", "Worlds Collide", new ApGame.PatchFile(".apff6wc", "gen_data.json"));

    static void ApRoomChecks()
    {
        const string roomId = "0123456789ABCDEFGHIJKL";
        var room = ApWebRoom.RoomUri($" archipelago.gg/room/{roomId}/?source=share ");
        Check(room.AbsoluteUri == $"https://archipelago.gg/room/{roomId}", "ap room: canonicalize a pasted room URL");
        try
        {
            ApWebRoom.RoomUri($"https://archipelago.gg.example.com/room/{roomId}");
            Check(false, "ap room: reject a URL outside the official site");
        }
        catch (InvalidDataException) { }

        string html = $@"<table id='slots-table'>
            <tr><td>1</td><td><a href='archipelago://PRPlayer@archipelago.gg'>PRPlayer</a></td>
                <td>{WcRoom.Name}</td><td><a href='/dl_patch/{roomId}/472'>Download Patch File...</a></td></tr>
            <tr><td>2</td><td>Starcraft Player</td><td>Starcraft 2</td><td>No file to download.</td></tr>
            <tr><td>3</td><td>Celes &amp; Terra</td><td>{WcRoom.Name}</td>
                <td><a href='/slot_file/{roomId}/3'>Download</a></td></tr>
            <tr><td>4</td><td>Other room</td><td>{WcRoom.Name}</td>
                <td><a href='/dl_patch/ABCDEFGHIJKLMNOPQRSTUV/473'>Download</a></td></tr>
            <tr><td>5</td><td>External</td><td>{WcRoom.Name}</td>
                <td><a href='https://example.com/dl_patch/{roomId}/474'>Download</a></td></tr></table>";

        using var patchStream = new MemoryStream();
        using (var zip = new ZipArchive(patchStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var manifest = new StreamWriter(zip.CreateEntry("archipelago.json").Open()))
                manifest.Write("{\"game\":\"Final Fantasy 6 Worlds Collide\",\"player_name\":\"PRPlayer\",\"player\":1}");
            using var data = new StreamWriter(zip.CreateEntry("gen_data.json").Open());
            data.Write("{\"flag_string\":[],\"locations\":{}}");
        }
        var bytes = patchStream.ToArray();
        int portRequests = 0;
        using var http = new HttpClient(new RoomResponses(request =>
        {
            string path = request.RequestUri.AbsolutePath;
            HttpContent content = path == $"/room/{roomId}" ? new StringContent(html)
                : path == $"/dl_patch/{roomId}/472" || path == $"/slot_file/{roomId}/3" ? new ByteArrayContent(bytes)
                : path == $"/api/room_status/{roomId}" ? new StringContent(++portRequests == 1 ? "{\"last_port\":-1}" : "{\"last_port\":62176}")
                : throw new InvalidOperationException("Unexpected request for " + request.RequestUri);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }));

        var discovered = ApWebRoom.Open(room, WcRoom, http).GetAwaiter().GetResult();
        Check(discovered.Players.Select(p => p.Name).SequenceEqual(new[] { "PRPlayer", "Celes & Terra" }),
            "ap room: find only the linked WC slots and decode their names");
        var folder = Path.Combine(Path.GetTempPath(), "wc-room-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var first = discovered.Fetch(discovered.Players[0], folder, http).GetAwaiter().GetResult();
            var again = discovered.Fetch(discovered.Players[0], folder, http).GetAwaiter().GetResult();
            Check(first.Port == 62176 && portRequests == 3, "ap room: wait for the room to get a port");
            Check(first.Path == again.Path && File.ReadAllBytes(first.Path).SequenceEqual(bytes), "ap room: reuse a stable file for the selected slot");
            try
            {
                discovered.Fetch(discovered.Players[1], folder, http).GetAwaiter().GetResult();
                Check(false, "ap room: reject a download from the wrong slot");
            }
            catch (InvalidDataException) { }
            Check(Directory.GetFiles(folder).SequenceEqual(new[] { first.Path }), "ap room: no file left by a mismatched patch");

            var liveRoom = Environment.GetEnvironmentVariable("WC_AP_TEST_ROOM_URL");
            if (!string.IsNullOrEmpty(liveRoom))
            {
                var live = ApWebRoom.Open(ApWebRoom.RoomUri(liveRoom), WcRoom).GetAwaiter().GetResult();
                var download = live.Fetch(live.Players.Single(), folder).GetAwaiter().GetResult();
                Console.WriteLine($"archipelago room download verified: {download.Player.Name} on {download.Port}");
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
                Directory.Delete(folder);
            }
        }
    }

    sealed class RoomResponses : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage, HttpResponseMessage> respond;
        internal RoomResponses(Func<HttpRequestMessage, HttpResponseMessage> respond) => this.respond = respond;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => Task.FromResult(respond(request));
    }
}
