using System.Text;
using System.Text.Json;

namespace Runnel.Settings;

// Files mapped by hand with JsonDocument/Utf8JsonWriter: JsonSerializer (even source-generated) adds ~0.85 MB to the AOT exe.
internal static class JsonFile
{
    private static readonly JsonDocumentOptions ReadOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly JsonWriterOptions WriteOptions = new() { Indented = true };

    // Missing file: defaults, silently (first run). Unreadable file: defaults plus a warning; the next save replaces it.
    public static (T Value, string? Warning) Load<T>(string path, Func<string, T> read, T defaults)
    {
        if (!File.Exists(path))
        {
            return (defaults, null);
        }

        try
        {
            return (read(File.ReadAllText(path)), null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return (defaults, $"{Path.GetFileName(path)} is unreadable, using defaults: {ex.Message}");
        }
    }

    // Written next to the target, then swapped in, so a crash mid-write never leaves a truncated file.
    public static void Save(string path, string text)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }

    public static string Write(Action<Utf8JsonWriter> content)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, WriteOptions))
        {
            content(json);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static JsonDocument Parse(string text) => JsonDocument.Parse(text, ReadOptions);

    public static string? Text(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static bool? Flag(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    public static double? Number(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) ? number : null;

    // Without those that are not texts.
    public static IReadOnlyList<string> Texts(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString()!)] : [];

    public static T? Name<T>(JsonElement json, string name)
        where T : struct, Enum =>
        Enum.TryParse<T>(Text(json, name), ignoreCase: true, out var value) && Enum.IsDefined(value) ? value : null;
}