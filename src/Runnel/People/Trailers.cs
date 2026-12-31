namespace Runnel.People;

// The lines at the end of a commit message that say who else has made it, as Git and the hosts read them: "Co-Authored-By: Name <address>".
internal static class Trailers
{
    private const string CoAuthor = "Co-Authored-By: ";

    // The message without those lines, and who is in them.
    public static (string Text, IReadOnlyList<Person> CoAuthors) Split(string message)
    {
        var text = message.TrimEnd();
        var start = LastParagraph(text);
        if (!AreTrailers(text[start..]))
        {
            return (text, []);
        }

        var lines = text[start..].Split('\n');
        var people = lines.Select(CoAuthorIn).OfType<Person>();
        return ((text[..start] + string.Join('\n', lines.Where(l => CoAuthorIn(l) == null))).TrimEnd(), Distinct(people));
    }

    // The message begins with its summary, which may look like such a line too: "fix: something".
    public static string Append(string message, IReadOnlyList<Person> coAuthors)
    {
        if (coAuthors.Count == 0)
        {
            return message;
        }

        var text = message.TrimEnd();
        var start = LastParagraph(text);
        return $"{text}{(start > 0 && AreTrailers(text[start..]) ? "\n" : "\n\n")}{string.Join('\n', coAuthors.Select(p => CoAuthor + p))}";
    }

    public static IReadOnlyList<Person> Distinct(IEnumerable<Person> people) => [.. people.DistinctBy(p => p.Address.Length > 0 ? p.Address : p.Name, StringComparer.OrdinalIgnoreCase)];

    private static int LastParagraph(string text) => text.LastIndexOf("\n\n", StringComparison.Ordinal) is >= 0 and var end ? end + 2 : 0;

    private static Person? CoAuthorIn(string line) => line.StartsWith(CoAuthor, StringComparison.OrdinalIgnoreCase) ? Person.Parse(line[CoAuthor.Length..]) : null;

    // An indented line is the rest of the one above. Without one above it is something else, such as code.
    private static bool AreTrailers(string paragraph) => !paragraph.StartsWith(' ') && paragraph.Split('\n').All(l => l.StartsWith(' ') || IsTrailer(l));

    private static bool IsTrailer(string line) =>
        line.IndexOf(':', StringComparison.Ordinal) is > 0 and var colon && line[..colon].All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}