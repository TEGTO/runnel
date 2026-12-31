using System.Globalization;

namespace Runnel.Window;

// How long something is past, in words.
internal static class Ago
{
    // Each unit is rounded from the one before, as Desktop Plus does it.
    public static string Text(DateTimeOffset at, DateTimeOffset now)
    {
        var past = now - at;
        var minutes = Rounded(past.TotalSeconds / 60);
        var hours = Rounded(minutes / 60.0);
        var days = Rounded(hours / 24.0);
        var months = Rounded(days / 30.0);
        return (past.TotalMinutes, minutes, hours, days, months) switch
        {
            ( < 1, _, _, _, _) => "just now",
            (_, < 45, _, _, _) => Count(minutes, "minute"),
            (_, _, < 24, _, _) => Count(hours, "hour"),
            (_, _, _, 1, _) => "yesterday",
            (_, _, _, < 30, _) => Count(days, "day"),
            (_, _, _, _, 1) => "last month",
            (_, _, _, _, < 18) => Count(months, "month"),
            _ => Count(Rounded(months / 12.0), "year"),
        };
    }

    // The same words everywhere, whatever language Windows has: the rest of Runnel is in English too.
    public static string Exact(DateTimeOffset at) => at.LocalDateTime.ToString("MMM d, yyyy HH:mm", CultureInfo.InvariantCulture);

    private static int Rounded(double number) => (int)Math.Round(number, MidpointRounding.AwayFromZero);

    private static string Count(int number, string unit) => number == 1 ? $"1 {unit} ago" : $"{number} {unit}s ago";
}