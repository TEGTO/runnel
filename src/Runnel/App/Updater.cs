using Runnel.Native;
using Runnel.Settings;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Runnel.App;

// A newer version that is on this computer already.
internal sealed record Update(Version Version, string Package);

// Takes newer versions from the releases on GitHub. Velopack's own library would do the same, but adds about 4 MB to the exe.
// The Update.exe beside every installed copy does what a running program can't, which is to replace it.
internal sealed class Updater(string root, Version current, Func<Uri, Stream, int?> download)
{
    private const string Program = "Update.exe";

    // Null for a copy that was not installed.
    public static Updater? ForThisCopy(Version current, Func<Uri, Stream, int?> download)
    {
        var root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        return root != null && File.Exists(Path.Combine(root, Program)) ? new Updater(root, current, download) : null;
    }

    // Null when there is none. Throws IOException when that can't be found out.
    public Update? Fetch()
    {
        using var list = new MemoryStream();
        Read(new Uri($"{AppInfo.HomePage}/releases/latest/download/releases.win.json"), list);
        if (Newest(Encoding.UTF8.GetString(list.ToArray())) is not var (version, hash) || version <= current)
        {
            return null;
        }

        // Not under the name in the list, which could lead out of the folder.
        var name = $"Runnel-{version}-full.nupkg";
        var package = Path.Combine(root, "packages", name);
        if (File.Exists(package) && HashOf(package) == hash)
        {
            return new Update(version, package);
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(package)!);
        var part = package + ".part";
        using (var file = File.Create(part))
        {
            Read(new Uri($"{AppInfo.HomePage}/releases/download/v{version}/{name}"), file);
        }

        if (HashOf(part) != hash)
        {
            File.Delete(part);
            throw new IOException($"{name} is damaged");
        }

        File.Move(part, package, overwrite: true);
        return new Update(version, package);
    }

    // Once this program has ended.
    public void Install(Update update, bool restarts) => Shell.RunIn(root, Path.Combine(root, Program), Arguments(update, restarts, Environment.ProcessId));

    public static string[] Arguments(Update update, bool restarts, int process) =>
        ["--silent", "apply", "--waitPid", $"{process}", "--package", update.Package, .. restarts ? Array.Empty<string>() : ["--norestart"]];

    // Of the list that Velopack writes for each release. Null when there is nothing in it to install.
    public static (Version Version, string Hash)? Newest(string list)
    {
        try
        {
            using var document = JsonFile.Parse(list);
            var json = document.RootElement;
            return json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("Assets", out var assets) || assets.ValueKind != JsonValueKind.Array
                ? null
                : assets.EnumerateArray().Select(Read).Where(a => a != null).MaxBy(a => a!.Value.Version);
        }
        catch (JsonException)
        {
            return null;
        }

        static (Version Version, string Hash)? Read(JsonElement asset) =>
            asset.ValueKind == JsonValueKind.Object && JsonFile.Text(asset, "PackageId") == "Runnel" && JsonFile.Text(asset, "Type") == "Full"
            && Version.TryParse(JsonFile.Text(asset, "Version"), out var version) && version is { Build: >= 0, Revision: < 0 } && JsonFile.Text(asset, "SHA256") is { Length: 64 } hash
                ? (version, hash.ToUpperInvariant())
                : null;
    }

    private void Read(Uri address, Stream target)
    {
        if (download(address, target) is not 200 and var status)
        {
            throw new IOException($"{address} was not read: {(status == null ? "no answer" : $"{status}")}");
        }
    }

    private static string HashOf(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }
}