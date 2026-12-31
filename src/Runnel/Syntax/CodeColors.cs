namespace Runnel.Syntax;

internal enum TokenKind : byte
{
    Comment,
    String,
    Keyword,
    Atom,
    Number,
    Type,
    Variable,
    Definition,
    Property,
    Tag,
    Attribute,
    Heading,
    Link,
}

// Start counts from the beginning of the line.
internal readonly record struct Token(int Start, int Length, TokenKind Kind);

// A text with its lines and what is in them. Lines are counted from 1, like those of a diff. Tokens are empty where the language is not known.
internal sealed class CodeColors
{
    private readonly string _text;
    // Where each line starts, and one more behind the last.
    private readonly List<int> _starts = [0];
    private readonly List<Token> _tokens = [];
    // The first token of each line, and one more behind the last.
    private readonly List<int> _firsts = [0];

    // Tokens in the order they stand in the text, with their places in it.
    public CodeColors(string text, IEnumerable<(int Start, int End, TokenKind Kind)> tokens)
    {
        _text = text;
        for (var i = text.IndexOf('\n', StringComparison.Ordinal); i >= 0; i = text.IndexOf('\n', i + 1))
        {
            _starts.Add(i + 1);
        }

        if (_starts[^1] < text.Length)
        {
            _starts.Add(text.Length);
        }

        foreach (var (start, end, kind) in tokens)
        {
            Add(start, end, kind);
        }

        while (_firsts.Count < _starts.Count)
        {
            _firsts.Add(_tokens.Count);
        }
    }

    public int Count => _starts.Count - 1;

    // Without its line break.
    public ReadOnlySpan<char> Line(int number) => _text.AsSpan(_starts[number - 1].._starts[number]).TrimEnd("\r\n");

    public ReadOnlySpan<Token> Tokens(int number) =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_tokens)[_firsts[number - 1].._firsts[number]];

    // A comment over several lines becomes one token in each of them.
    private void Add(int start, int end, TokenKind kind)
    {
        while (start < end)
        {
            while (_firsts.Count < _starts.Count - 1 && _starts[_firsts.Count] <= start)
            {
                _firsts.Add(_tokens.Count);
            }

            var line = _starts[_firsts.Count - 1];
            var stop = Math.Min(end, _starts[_firsts.Count]);
            var length = Math.Min(stop - line, Line(_firsts.Count).Length) - (start - line);
            if (length > 0)
            {
                _tokens.Add(new Token(start - line, length, kind));
            }

            start = stop;
        }
    }
}