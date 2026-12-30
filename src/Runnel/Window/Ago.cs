using System.Globalization;

namespace Runnel.Window;

// How long something is past, in words.
internal static class Ago
{
    public static string Text(DateTimeOffset at, DateTimeOffset now) => (now - at) switch
    {
        { TotalMinutes: < 1 } => "just now",
        { TotalHours: < 1 } past => Count((int)past.TotalMinutes, "minute"),
        { TotalDays: < 1 } past => Count((int)past.TotalHours, "hour"),
        { TotalDays: < 2 } => "yesterday",
        { TotalDays: < 31 } past => Count((int)past.TotalDays, "day"),
        _ => at.LocalDateTime.ToString("MMM d, yyyy", CultureInfo.InvariantCulture),
    };

    private static string Count(int number, string unit) => number == 1 ? $"1 {unit} ago" : $"{number} {unit}s ago";
}