using System.Text;

namespace Runnel.People;

// Somebody who has made a commit, or a part of it.
internal sealed record Person(string Name, string Address)
{
    private static readonly char[] Brackets = ['(', '['];
    private static readonly char[] Gaps = [' ', '.', '_', '-'];

    private const uint LargePrime = 65521;

    // Of the first and the last word of the name.
    public string Initials
    {
        get
        {
            // "Name (Company)" and "name[bot]"
            var words = Name.Split(Brackets)[0].Split(Gaps, StringSplitOptions.RemoveEmptyEntries).Select(FirstLetter).Where(l => l.Length > 0).ToList();
            return words.Count switch
            {
                0 => "?",
                1 => words[0],
                _ => words[0] + words[^1],
            };
        }
    }

    // Always the same for a name, also after a restart, which the hash codes of .NET are not. Its lower bits alone differ too little.
    public int ColorOf(int colors) => (int)(Name.Aggregate(2166136261u, (hash, letter) => unchecked((hash ^ letter) * 16777619)) % LargePrime % (uint)colors);

    public override string ToString() => $"{Name} <{Address}>";

    // "Name <address>", or null for anything else. The address may be missing between the brackets.
    public static Person? Parse(string text)
    {
        var trimmed = text.Trim();
        var start = trimmed.LastIndexOf('<');
        return start > 0 && trimmed.EndsWith('>') && trimmed[..start].Trim() is { Length: > 0 } name ? new Person(name, trimmed[(start + 1)..^1].Trim()) : null;
    }

    // Whatever was typed for somebody who is not in the history, or null for nothing. On GitHub a single word is taken for the name of an account, whose address there is known.
    public static Person? Typed(string text, string? host)
    {
        var typed = text.Trim().TrimStart('@');
        if (Parse(typed) is { } person)
        {
            return person;
        }

        // An address alone, or one that is still being typed after the name.
        var name = (typed.IndexOf('<') is > 0 and var start ? typed[..start] : typed.Trim('<', '>')).Trim();
        if (name.Length == 0)
        {
            return null;
        }

        if (name.IndexOf('@') is > 0 and var at && !name.Contains(' '))
        {
            return new Person(name[..at], name);
        }

        var isAccount = string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
        return new Person(name, isAccount ? $"{name}@users.noreply.github.com" : string.Empty);
    }

    private static string FirstLetter(string word) => word.EnumerateRunes().FirstOrDefault(Rune.IsLetterOrDigit) is { Value: > 0 } letter ? Rune.ToUpperInvariant(letter).ToString() : string.Empty;
}