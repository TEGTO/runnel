namespace Runnel.Syntax;

// Finds what gets a colour. It doesn't understand the code, only as much as a reader takes in at a glance, and never fails: code in a diff may be anything.
internal sealed partial class Scanner
{
    // Tags and braces in each other. Nobody writes more by hand, and each takes a part of the stack.
    private const int MaxDepth = 60;

    private readonly string _text;
    private readonly List<(int Start, int End, TokenKind Kind)> _tokens = [];
    private int _at;
    private int _end;
    private int _depth;

    private Scanner(string text) => (_text, _end) = (text, text.Length);

    public static CodeColors Read(string text, Language? language)
    {
        var scanner = new Scanner(text);
        if (language != null)
        {
            scanner.Scan(language);
        }

        return new CodeColors(text, scanner._tokens);
    }

    private char Now => _at < _end ? _text[_at] : '\0';

    private char Next => _at + 1 < _end ? _text[_at + 1] : '\0';

    private bool IsAt(string what) => _at + what.Length <= _end && string.CompareOrdinal(_text, _at, what, 0, what.Length) == 0;

    private void Scan(Language language)
    {
        switch (language.Dialect)
        {
            case Dialect.Markup:
                ScanMarkup();
                break;
            case Dialect.Markdown:
                ScanMarkdown();
                break;
            case Dialect.Style:
                ScanStyle(language);
                break;
            case Dialect.Data:
                ScanData(language);
                break;
            case Dialect.Code or Dialect.Script or _:
                ScanCode(language, isInBraces: false);
                break;
        }
    }

    // Of another language, up to that place.
    private void ScanUntil(int end, Language language)
    {
        var outer = _end;
        _end = end;
        Scan(language);
        (_at, _end) = (end, outer);
    }

    private void Add(int start, TokenKind kind)
    {
        if (_at > start)
        {
            _tokens.Add((start, _at, kind));
        }
    }

    // In braces it stops at the one that closes them.
    private void ScanCode(Language language, bool isInBraces)
    {
        var braces = 0;
        // What stood before, which tells a division from a pattern and a tag from a comparison.
        var before = '\0';
        var isDefinition = false;
        while (_at < _end)
        {
            var letter = Now;
            if (char.IsWhiteSpace(letter))
            {
                _at++;
            }
            else if (Comment(language))
            {
                // It changes nothing for what follows.
            }
            else if (Text(language, TokenKind.String))
            {
                before = '"';
            }
            else if (char.IsAsciiDigit(letter))
            {
                Number();
                before = '0';
            }
            else if (IsNameStart(language, letter))
            {
                (before, isDefinition) = Name(language, before, isDefinition);
            }
            else if (IsExpected(before) && ((language.HasRegex && Pattern()) || (language.HasTags && Element(language))))
            {
                before = '"';
            }
            else
            {
                braces += letter switch
                {
                    '{' => 1,
                    '}' => -1,
                    _ => 0,
                };
                if (isInBraces && braces < 0)
                {
                    return;
                }

                _at++;
                before = letter;
                isDefinition = false;
            }
        }
    }

    // Whether a value begins here, and not something that is done with the one before.
    private static bool IsExpected(char before) => before is '\0' or 'k' || "(,=:[!&|?{};+-*%~^<>".Contains(before, StringComparison.Ordinal);

    private static bool IsNameStart(Language language, char letter) => char.IsLetter(letter) || letter == '_' || language.Sigils.Contains(letter, StringComparison.Ordinal) || language.NameLetters.Contains(letter, StringComparison.Ordinal);

    // Returns what it counts as for what follows: a keyword "k" or a value "a".
    private (char Before, bool IsDefinition) Name(Language language, char before, bool isDefinition)
    {
        var start = _at;
        var isVariable = language.Sigils.Contains(Now, StringComparison.Ordinal);
        _at++;
        if (isVariable && Now == '{')
        {
            SkipTo('}');
        }

        SkipName(language);
        var name = _text[start.._at];
        if (isVariable)
        {
            Add(start, TokenKind.Variable);
            return ('a', false);
        }

        // "x.default" is a name like any other.
        if (before != '.' && KindOf(language, name) is { } kind)
        {
            Add(start, kind);
            return (kind == TokenKind.Keyword ? 'k' : 'a', language.Definers.Contains(name));
        }

        if (isDefinition)
        {
            Add(start, TokenKind.Definition);
        }
        else if (language.ColorsNames && (before != '.' || language.PlainNames.Count == 0) && !language.PlainNames.Contains(name))
        {
            Add(start, TokenKind.Variable);
        }

        return ('a', false);
    }

    private static TokenKind? KindOf(Language language, string name)
    {
        if (language.Keywords.Contains(name))
        {
            return TokenKind.Keyword;
        }

        if (language.Atoms.Contains(name))
        {
            return TokenKind.Atom;
        }

        return language.Types.Contains(name) ? TokenKind.Type : null;
    }

    private void SkipName(Language language)
    {
        while (_at < _end && (char.IsLetterOrDigit(Now) || Now == '_' || language.NameLetters.Contains(Now, StringComparison.Ordinal)))
        {
            _at++;
        }
    }

    // With what follows without a space, such as "0x1F", "1.5e3" or "10px".
    private void Number()
    {
        var start = _at;
        while (char.IsLetterOrDigit(Now) || Now is '_' or '%' || (Now == '.' && char.IsAsciiDigit(Next)))
        {
            _at++;
        }

        Add(start, TokenKind.Number);
    }

    private bool Comment(Language language)
    {
        var start = _at;
        if (language.BlockComment is var (open, close) && IsAt(open))
        {
            _at += open.Length;
            SkipPast(close);
        }
        // "#" is a comment only where a word could begin: "$#" and "a#b" are none.
        else if (Array.Exists(language.LineComments, IsAt) && (Now != '#' || _at == 0 || char.IsWhiteSpace(_text[_at - 1]) || _text[_at - 1] == ';'))
        {
            SkipLine();
        }
        else
        {
            return false;
        }

        Add(start, TokenKind.Comment);
        return true;
    }

    private bool Text(Language language, TokenKind kind)
    {
        // The one in "it's", which needs no quotes around it.
        if (language.Dialect == Dialect.Data && _at > 0 && char.IsLetterOrDigit(_text[_at - 1]))
        {
            return false;
        }

        foreach (var quote in language.Quotes)
        {
            if (IsAt(quote.Open))
            {
                var start = _at;
                SkipText(quote);
                Add(start, kind);
                return true;
            }
        }

        return false;
    }

    // One that isn't closed ends with its line, unless it may go on.
    private void SkipText(Quote quote)
    {
        _at += quote.Open.Length;
        while (_at < _end && (quote.IsMultiLine || Now is not ('\n' or '\r')))
        {
            if (IsAt(quote.Close) && !(quote.Escape == quote.Close[0] && Next == quote.Escape))
            {
                _at += quote.Close.Length;
                return;
            }

            _at = Now == quote.Escape && Next is not ('\n' or '\r') ? Math.Min(_end, _at + 2) : _at + 1;
        }
    }

    // A regular expression, which ends in its line.
    private bool Pattern()
    {
        if (Now != '/')
        {
            return false;
        }

        var (start, isInSet) = (_at, false);
        for (_at++; _at < _end && Now is not ('\n' or '\r'); _at++)
        {
            if (Now == '\\')
            {
                _at++;
            }
            else if (Now == '/' && !isInSet)
            {
                _at++;
                while (char.IsAsciiLetter(Now))
                {
                    _at++;
                }

                Add(start, TokenKind.String);
                return true;
            }
            else
            {
                isInSet = Now == '[' || (isInSet && Now != ']');
            }
        }

        _at = start;
        return false;
    }

    private void SkipLine() => _at = _text.IndexOf('\n', _at, _end - _at) is >= 0 and var end ? end : _end;

    private void SkipPast(string what) => _at = _text.IndexOf(what, _at, _end - _at, StringComparison.Ordinal) is >= 0 and var found ? found + what.Length : _end;

    // Behind it, but not into the next line.
    private void SkipTo(char what)
    {
        while (_at < _end && Now is not ('\n' or '\r'))
        {
            if (_text[_at++] == what)
            {
                return;
            }
        }
    }

    private void SkipSpaces()
    {
        while (_at < _end && char.IsWhiteSpace(Now))
        {
            _at++;
        }
    }
}