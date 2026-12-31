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

    // "Name <address>", or null for anything else.
    public static Person? Parse(string text)
    {
        var trimmed = text.Trim();
        var start = trimmed.LastIndexOf('<');
        return start > 0 && trimmed.EndsWith('>') && trimmed[..start].Trim() is { Length: > 0 } name && trimmed[(start + 1)..^1].Trim() is { Length: > 0 } address ? new Person(name, address) : null;
    }

    private static string FirstLetter(string word) => word.EnumerateRunes().FirstOrDefault(Rune.IsLetterOrDigit) is { Value: > 0 } letter ? Rune.ToUpperInvariant(letter).ToString() : string.Empty;
}