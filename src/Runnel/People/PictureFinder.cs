using Runnel.Native;
using Runnel.Settings;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Runnel.People;

// Looks up the pictures of people by their addresses: on the host of the repository, at Gravatar and at last at GitHub, which has one for everybody. What was found, and that there is none, is kept in the folder.
// Waits for the answers, so not for the window's thread.
internal sealed class PictureFinder(string folder, Func<Uri, WebAnswer?> get)
{
    // Enough for the largest circle at 250%.
    private const int Side = 64;
    private const string GitHub = "github.com";
    // Nobody can have it. GitHub answers with the same picture for everybody it doesn't know.
    private const string Nobody = "nobody@example.invalid";
    private static readonly TimeSpan Kept = TimeSpan.FromDays(7);
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(5);
    private static readonly byte[] None = [];

    private readonly ConcurrentDictionary<string, long> _silentUntil = [];
    private readonly Lock _gate = new();
    private bool _isCleaned;

    // Host is that of the repository, if it has one. Empty when there is no picture, null when that could not be found out now.
    public byte[]? Find(string address, string? host, PictureSource source)
    {
        Clean();
        var fromHost = host == null || source == PictureSource.None ? None : Known($"{host}|{address}", () => AskHost(host, address));
        if (fromHost is { Length: > 0 } || source != PictureSource.All)
        {
            return fromHost;
        }

        var fromGravatar = Known($"gravatar|{address}", () => AskGravatar(address));
        if (fromGravatar is { Length: > 0 })
        {
            return fromGravatar;
        }

        // As in Desktop Plus, for people it doesn't know too: a pattern.
        var fromGitHub = Known($"anybody|{address}", () => AskGitHub(address));
        return fromGitHub is { Length: > 0 } || (fromHost != null && fromGravatar != null) ? fromGitHub : null;
    }

    // Old ones may have been replaced by now.
    private void Clean()
    {
        lock (_gate)
        {
            if (_isCleaned)
            {
                return;
            }

            _isCleaned = true;
            try
            {
                foreach (var file in Directory.CreateDirectory(folder).EnumerateFiles().Where(f => DateTime.UtcNow - f.LastWriteTimeUtc > Kept))
                {
                    file.Delete();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // They are looked up again next time.
            }
        }
    }

    // The names of the files don't tell whose pictures they are.
    private byte[]? Known(string key, Func<byte[]?> ask)
    {
        var file = Path.Combine(folder, Hash(key));
        try
        {
            if (File.Exists(file))
            {
                return File.ReadAllBytes(file);
            }

            var answer = ask();
            if (answer != null)
            {
                File.WriteAllBytes(file, answer);
            }

            return answer;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private byte[]? AskHost(string host, string address)
    {
        if (host == GitHub || host.EndsWith($".{GitHub}", StringComparison.Ordinal))
        {
            return AskGitHub(address) is { } found && Known($"{GitHub}|{Nobody}", () => AskGitHub(Nobody)) is { } unknown ? WithoutUnknown(found, unknown) : null;
        }

        // A GitHub of a company answers only those who have signed in.
        return host.Contains("github", StringComparison.Ordinal) || Uri.CheckHostName(host) == UriHostNameType.Unknown ? None : AskGitLab(host, address);
    }

    private static byte[] WithoutUnknown(byte[] found, byte[] unknown) => found.AsSpan().SequenceEqual(unknown) ? None : found;

    private byte[]? AskGitHub(string address) => Ask(new Uri($"https://avatars.githubusercontent.com/u/e?email={Uri.EscapeDataString(address)}&s={Side}"));

    // Answers with the address of the picture. For people it doesn't know that is one of Gravatar, which is asked separately and only if the user wants it.
    private byte[]? AskGitLab(string host, string address)
    {
        var answer = Ask(new Uri($"https://{host}/api/v4/avatar?email={Uri.EscapeDataString(address)}&size={Side}"));
        if (answer is not { Length: > 0 })
        {
            return answer;
        }

        return PictureIn(answer) is { } picture && picture.Scheme == Uri.UriSchemeHttps && picture.Host == host ? Ask(picture) : None;
    }

    private static Uri? PictureIn(byte[] answer)
    {
        try
        {
            using var json = JsonDocument.Parse(answer);
            return json.RootElement.ValueKind == JsonValueKind.Object && Uri.TryCreate(JsonFile.Text(json.RootElement, "avatar_url"), UriKind.Absolute, out var picture) ? picture : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // Another kind of host, which has shown some page.
            return null;
        }
    }

    private byte[]? AskGravatar(string address) => Ask(new Uri($"https://gravatar.com/avatar/{Hash(address)}?d=404&s={Side}"));

    // One that doesn't answer is left alone for a while.
    private byte[]? Ask(Uri page)
    {
        if (_silentUntil.TryGetValue(page.Host, out var until) && Environment.TickCount64 < until)
        {
            return null;
        }

        switch (get(page))
        {
            case { Status: 200 } answer:
                return answer.Body;
            case { Status: >= 300 and < 500 and not 429 }:
                return None;
            default:
                _silentUntil[page.Host] = Environment.TickCount64 + (long)Pause.TotalMilliseconds;
                return null;
        }
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}