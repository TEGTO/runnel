namespace Runnel.Syntax;

// What is written in lines more than in words: data, styles and Markdown.
internal sealed partial class Scanner
{
    // The next one that ends a selector or a property, kept because every colon asks for it.
    private int _mark = -1;

    private void ScanData(Language language)
    {
        while (_at < _end)
        {
            var start = _at;
            if (char.IsWhiteSpace(Now))
            {
                _at++;
            }
            else if (Comment(language))
            {
                // Done.
            }
            else if (Now == '[' && language.Separator == '=' && IsFirstInLine())
            {
                // The heading of a section in TOML.
                SkipTo(']');
                Add(start, TokenKind.Heading);
            }
            else if (Text(language, TokenKind.String))
            {
                AsKey(language, start);
            }
            else if (char.IsAsciiDigit(Now) || (Now == '-' && char.IsAsciiDigit(Next)))
            {
                _at++;
                while (_at < _end && (char.IsLetterOrDigit(Now) || (Now is '.' or '-' or '+' or ':' && char.IsAsciiDigit(Next))))
                {
                    _at++;
                }

                if (!AsKey(language, start))
                {
                    Add(start, TokenKind.Number);
                }
            }
            else if (IsNameStart(language, Now))
            {
                Entry(language);
            }
            else
            {
                _at++;
            }
        }
    }

    private void Entry(Language language)
    {
        var start = _at;
        var isVariable = language.Sigils.Contains(Now, StringComparison.Ordinal);
        _at++;
        SkipName(language);
        if (isVariable)
        {
            Add(start, TokenKind.Variable);
        }
        else if (!AsKey(language, start) && KindOf(language, _text[start.._at]) is { } kind)
        {
            Add(start, kind);
        }
    }

    // Whether what was just read is the name of a value.
    private bool AsKey(Language language, int start)
    {
        var next = _at;
        while (next < _end && _text[next] is ' ' or '\t')
        {
            next++;
        }

        // "http://x" and "a == b" are none.
        var isKey = next < _end && _text[next] == language.Separator && (next + 1 >= _end || _text[next + 1] is not ('/' or '='));
        if (!isKey)
        {
            return false;
        }

        if (_tokens.Count > 0 && _tokens[^1].Start == start)
        {
            _tokens.RemoveAt(_tokens.Count - 1);
        }

        Add(start, TokenKind.Property);
        return true;
    }

    private bool IsFirstInLine()
    {
        var before = _at - 1;
        while (before >= 0 && _text[before] is ' ' or '\t')
        {
            before--;
        }

        return before < 0 || _text[before] == '\n';
    }

    private void ScanStyle(Language language)
    {
        // Behind the ":" of a property, until ";" or a brace.
        var isValue = false;
        while (_at < _end)
        {
            var (start, letter) = (_at, Now);
            if (char.IsWhiteSpace(letter))
            {
                _at++;
            }
            else if (Comment(language) || Text(language, TokenKind.String))
            {
                // Done.
            }
            else if (letter is '@' or '$' || IsAt("--"))
            {
                _at++;
                SkipName(language);
                Add(start, letter == '@' ? TokenKind.Keyword : TokenKind.Variable);
            }
            else if (letter is '#' or '.' && (char.IsLetterOrDigit(Next) || Next is '_' or '-'))
            {
                _at++;
                SkipName(language);
                Add(start, isValue ? TokenKind.Atom : TokenKind.Attribute);
            }
            else if (char.IsAsciiDigit(letter))
            {
                Number();
            }
            else if (IsNameStart(language, letter))
            {
                _at++;
                SkipName(language);
                Add(start, KindInStyle(isValue));
            }
            else
            {
                isValue = letter == ':' ? IsProperty() : isValue && letter is not (';' or '{' or '}');
                _at++;
            }
        }
    }

    private TokenKind KindInStyle(bool isValue)
    {
        if (isValue)
        {
            return TokenKind.Atom;
        }

        return Now == ':' && IsProperty() ? TokenKind.Property : TokenKind.Tag;
    }

    // "a:hover {" is a selector, and "color: red;" is not. What comes first decides.
    private bool IsProperty()
    {
        if (_mark < _at)
        {
            _mark = _text.AsSpan(_at, _end - _at).IndexOfAny(';', '{', '}') is >= 0 and var next ? _at + next : _end;
        }

        return _mark >= _end || _text[_mark] != '{';
    }

    private void ScanMarkdown()
    {
        while (_at < _end)
        {
            var start = _at;
            while (Now is ' ' or '\t')
            {
                _at++;
            }

            if (IsAt("```") || IsAt("~~~"))
            {
                Fence();
            }
            else if (Now == '#')
            {
                SkipLine();
                Add(start, TokenKind.Heading);
            }
            else if (Now == '>')
            {
                SkipLine();
                Add(start, TokenKind.Comment);
            }
            else
            {
                ListMark();
                Inline();
            }

            if (_at < _end)
            {
                _at++;
            }
        }
    }

    // Code in it has the colours of its language.
    private void Fence()
    {
        var (start, mark) = (_at, _text.Substring(_at, 3));
        SkipLine();
        Add(start, TokenKind.Atom);
        var name = _text[(start + 3).._at].Trim().Split(' ')[0];
        var close = _text.IndexOf($"\n{mark}", _at, _end - _at, StringComparison.Ordinal);
        var end = close < 0 ? _end : close;
        if (name.Length > 0 && Languages.Of(name) is { Dialect: not Dialect.Markdown } language)
        {
            ScanUntil(end, language);
        }

        _at = end;
        if (close >= 0)
        {
            _at++;
            start = _at;
            SkipLine();
            Add(start, TokenKind.Atom);
        }
    }

    private void ListMark()
    {
        var start = _at;
        if (Now is '-' or '*' or '+' && Next == ' ')
        {
            _at++;
            Add(start, TokenKind.Variable);
            return;
        }

        while (char.IsAsciiDigit(Now))
        {
            _at++;
        }

        if (_at > start && Now == '.')
        {
            _at++;
            Add(start, TokenKind.Variable);
        }
    }

    private void Inline()
    {
        var end = _text.IndexOf('\n', _at, _end - _at) is >= 0 and var found ? found : _end;
        // Not looked for again behind the last one.
        var lastLink = _text.LastIndexOf("](", Math.Max(0, end - 1), end - _at, StringComparison.Ordinal);
        while (_at < end)
        {
            var start = _at;
            if (Now == '`')
            {
                _at++;
                SkipTo('`');
                Add(start, TokenKind.String);
            }
            else if (Now == '[' && _at < lastLink && _text.IndexOf("](", _at, end - _at, StringComparison.Ordinal) is >= 0 and var middle)
            {
                _at = middle + 1;
                Add(start, TokenKind.Link);
                start = _at;
                SkipTo(')');
                Add(start, TokenKind.String);
            }
            else if (IsAt("**") && _text.IndexOf("**", _at + 2, Math.Max(0, end - _at - 2), StringComparison.Ordinal) is >= 0 and var close)
            {
                _at = close + 2;
                Add(start, TokenKind.Keyword);
            }
            else if (IsAt("<!--"))
            {
                SkipPast("-->");
                Add(start, TokenKind.Comment);
                return;
            }
            else
            {
                _at++;
            }
        }
    }
}