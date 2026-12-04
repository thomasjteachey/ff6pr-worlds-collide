using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WorldsCollide.PR
{
    // Archipelago's web host exposes the room's port through its status API. The room table
    // supplies the actual download link, including for custom worlds whose slot_file API link
    // says "Game download not supported."
    internal sealed class ApWebRoom
    {
        internal const string Host = "archipelago.gg", Game = "Final Fantasy 6 Worlds Collide";
        const int MaximumBytes = 8 * 1024 * 1024;
        static readonly Uri Site = new Uri("https://" + Host);
        static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);
        static readonly HttpClient Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        static readonly Regex RoomPath = new Regex(@"\A/room/([A-Za-z0-9_-]{22})/?\z");
        static readonly Regex Rows = new Regex(@"<tr\b[^>]*>(.*?)</tr\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, MatchTimeout);
        static readonly Regex Cells = new Regex(@"<td\b[^>]*>(.*?)</td\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, MatchTimeout);
        static readonly Regex Tags = new Regex(@"<[^>]+>", RegexOptions.None, MatchTimeout);
        static readonly Regex Links = new Regex(@"<a\b[^>]*?\bhref\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase, MatchTimeout);
        static readonly Regex PatchPath = new Regex(@"\A/(dl_patch|slot_file)/([A-Za-z0-9_-]{22})/([0-9]+)\z");

        internal sealed record Slot(int Number, string Name, Uri Patch);
        internal sealed record Download(string Path, Slot Player, int Port);

        readonly string id;
        internal readonly IReadOnlyList<Slot> Players;

        ApWebRoom(string id, List<Slot> players)
        {
            this.id = id;
            Players = players.AsReadOnly();
        }

        internal static Uri RoomUri(string text)
        {
            text = text.Trim();
            if (text.StartsWith(Host + "/", StringComparison.OrdinalIgnoreCase)) text = "https://" + text;
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || !OnSite(uri) || !RoomPath.IsMatch(uri.AbsolutePath))
                throw new InvalidDataException("Enter an archipelago.gg room link (https://archipelago.gg/room/...).");
            return new Uri(Site, uri.AbsolutePath.TrimEnd('/'));
        }

        static bool OnSite(Uri uri) => uri.Scheme == Uri.UriSchemeHttps && uri.Host == Host && uri.IsDefaultPort && uri.UserInfo == "";

        internal static async Task<ApWebRoom> Open(Uri room, HttpClient client = null)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var html = await Get(room, client ?? Http, deadline.Token).ConfigureAwait(false);
            return Read(room, Encoding.UTF8.GetString(html));
        }

        internal static ApWebRoom Read(Uri room, string html)
        {
            string id = RoomPath.Match(room.AbsolutePath).Groups[1].Value;
            var players = new List<Slot>();
            foreach (Match row in Rows.Matches(html))
            {
                var cells = Cells.Matches(row.Groups[1].Value);
                if (cells.Count < 4 || Text(cells[2]) != Game || !int.TryParse(Text(cells[0]), out int number) || number <= 0) continue;
                foreach (Match link in Links.Matches(cells[3].Groups[1].Value))
                {
                    if (!Uri.TryCreate(room, WebUtility.HtmlDecode(link.Groups[1].Value), out var patch) || !OnSite(patch)) continue;
                    var route = PatchPath.Match(patch.AbsolutePath);
                    if (!route.Success || route.Groups[2].Value != id || patch.Query != "" || patch.Fragment != "") continue;
                    if (route.Groups[1].Value == "slot_file" && route.Groups[3].Value != number.ToString()) continue;
                    players.Add(new Slot(number, Text(cells[1]), patch));
                    break;
                }
            }
            if (players.Count == 0) throw new InvalidDataException("This room has no Worlds Collide slot with a downloadable patch.");
            return new ApWebRoom(id, players);
        }

        static string Text(Match cell) => WebUtility.HtmlDecode(Tags.Replace(cell.Groups[1].Value, "")).Trim();

        internal async Task<Download> Fetch(Slot slot, string folder, HttpClient client = null)
        {
            client ??= Http;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            var token = deadline.Token;
            var bytes = await Get(slot.Patch, client, token).ConfigureAwait(false);
            ValidatePatch(bytes, slot);
            var status = new Uri(Site, "/api/room_status/" + id);
            int port;
            while (true)
            {
                using var data = JsonDocument.Parse(await Get(status, client, token).ConfigureAwait(false));
                if (!data.RootElement.TryGetProperty("last_port", out var value) || !value.TryGetInt32(out port))
                    throw new InvalidDataException("Archipelago did not return the room's port.");
                if (port > 0 && port <= 65535) break;
                await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(false);
            }

            // The web host's attachment filename and server field can change. Give each room and
            // slot a stable, local filename so a repeat join can select the seed its saves use.
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id))).Substring(0, 16).ToLowerInvariant();
            var path = Path.Combine(folder, $"ap-room-{key}-p{slot.Number}.apff6wc");
            Directory.CreateDirectory(folder);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temporary, bytes, token).ConfigureAwait(false);
                File.Move(temporary, path, true);
            }
            finally { File.Delete(temporary); }
            return new Download(path, slot, port);
        }

        static void ValidatePatch(byte[] bytes, Slot slot)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var manifest = zip.GetEntry("archipelago.json");
            var seed = zip.GetEntry("gen_data.json");
            if (manifest == null || seed == null || manifest.Length > MaximumBytes || seed.Length > MaximumBytes)
                throw new InvalidDataException("The room did not supply a Worlds Collide patch.");
            using var manifestData = manifest.Open();
            using var data = JsonDocument.Parse(manifestData);
            var json = data.RootElement;
            if (!json.TryGetProperty("game", out var game) || game.GetString() != Game ||
                !json.TryGetProperty("player_name", out var name) || name.GetString() != slot.Name ||
                !json.TryGetProperty("player", out var player) || !player.TryGetInt32(out int number) || number != slot.Number)
                throw new InvalidDataException($"The downloaded patch is for a different slot than {slot.Name}.");
        }

        static async Task<byte[]> Get(Uri uri, HttpClient client, CancellationToken token)
        {
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Archipelago returned HTTP {(int)response.StatusCode}. Check the room link and try again.");
            if (response.Content.Headers.ContentLength > MaximumBytes) throw new InvalidDataException("Archipelago's response is too large.");
            using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var result = new MemoryStream();
            var buffer = new byte[8192];
            int count;
            while ((count = await source.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) > 0)
            {
                if (result.Length + count > MaximumBytes) throw new InvalidDataException("Archipelago's response is too large.");
                result.Write(buffer, 0, count);
            }
            return result.ToArray();
        }
    }
}
