namespace Runnel.Window;

internal static class NameFilter
{
    // Names that contain the text; only if there are none, those that have its letters in this order.
    public static List<T> Matching<T>(IEnumerable<T> all, string filter, Func<T, string> name)
    {
        var items = all.ToList();
        var containing = items.FindAll(i => name(i).Contains(filter, StringComparison.CurrentCultureIgnoreCase));
        return containing.Count > 0 ? containing : items.FindAll(i => HasLetters(name(i), filter));
    }

    private static bool HasLetters(string name, string letters)
    {
        var next = 0;
        foreach (var letter in name)
        {
            if (next < letters.Length && char.ToUpperInvariant(letter) == char.ToUpperInvariant(letters[next]))
            {
                next++;
            }
        }

        return next == letters.Length;
    }
}