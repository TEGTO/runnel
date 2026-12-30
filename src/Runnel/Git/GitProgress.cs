using System.Globalization;

namespace Runnel.Git;

// Share is how much of everything is done, from 0 to 1, or null while that isn't known.
internal sealed record GitProgress(string Text, double? Share)
{
    // What Git does one after another, and roughly how much of the time each of it takes.
    private static readonly (string Name, double From, double To)[] Steps =
    [
        ("remote: Compressing objects", 0, 0.1),
        ("Compressing objects", 0, 0.1),
        ("Receiving objects", 0.1, 0.7),
        ("Writing objects", 0.1, 0.9),
        ("remote: Resolving deltas", 0.9, 1),
        ("Resolving deltas", 0.7, 0.8),
        ("Updating files", 0.8, 1),
    ];

    // Null for a line that says nothing about the progress.
    public static GitProgress? Parse(string line)
    {
        // "Rebasing (3/10)"
        if (line.StartsWith("Rebasing (", StringComparison.Ordinal) && line["Rebasing (".Length..].TrimEnd(')').Split('/') is [var done, var all] && Number(done) is { } at && Number(all) is > 0 and var count)
        {
            return new GitProgress($"Commit {done} of {all}", (at - 1) / count);
        }

        var colon = line.LastIndexOf(':');
        var percent = line.IndexOf('%', Math.Max(colon, 0));
        // "50% (5/10)": an error may have a percent sign in it too, and must not be taken for progress.
        if (colon < 0 || percent < 0 || !line.AsSpan(percent + 1).StartsWith(" (") || Number(line[(colon + 1)..percent]) is not { } share)
        {
            return null;
        }

        var (name, from, to) = Array.Find(Steps, s => line.StartsWith(s.Name, StringComparison.Ordinal));
        return new GitProgress(line.Replace("remote: ", string.Empty, StringComparison.Ordinal).Trim(), name == null ? null : from + ((to - from) * share / 100));
    }

    private static double? Number(string text) => double.TryParse(text, NumberStyles.AllowLeadingWhite, CultureInfo.InvariantCulture, out var number) ? number : null;
}