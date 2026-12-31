namespace Runnel.Syntax;

// Escape is the letter that keeps the next one from ending the text, or the closing quote itself when that is written twice. 0 for none.
internal readonly record struct Quote(string Open, string Close, char Escape, bool IsMultiLine = false);

internal enum Dialect
{
    Code,
    Script,
    Markup,
    Markdown,
    Style,
    // Lines of "key: value" or "key = value".
    Data,
}

// What the scanner has to know of a language.
internal sealed record Language(Dialect Dialect)
{
    public string[] LineComments { get; init; } = [];

    public (string Open, string Close)? BlockComment { get; init; }

    // Longer ones before those they begin with.
    public Quote[] Quotes { get; init; } = [];

    public IReadOnlySet<string> Keywords { get; init; } = new HashSet<string>();

    public IReadOnlySet<string> Atoms { get; init; } = new HashSet<string>();

    public IReadOnlySet<string> Types { get; init; } = new HashSet<string>();

    // Keywords that are followed by the name of something new.
    public IReadOnlySet<string> Definers { get; init; } = new HashSet<string>();

    // Whether all other names have the colour of variables, as in Desktop Plus.
    public bool ColorsNames { get; init; }

    // Names that have no colour even so.
    public IReadOnlySet<string> PlainNames { get; init; } = new HashSet<string>();

    // Besides letters, digits and "_".
    public string NameLetters { get; init; } = string.Empty;

    // Letters a variable begins with.
    public string Sigils { get; init; } = string.Empty;

    // Tags of HTML inside the code.
    public bool HasTags { get; init; }

    public bool HasRegex { get; init; }

    // Between the key and its value.
    public char Separator { get; init; }
}