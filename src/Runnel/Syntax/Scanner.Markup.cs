namespace Runnel.Syntax;

// Tags: XML, HTML, and those inside JavaScript.
internal sealed partial class Scanner
{
    private void ScanMarkup()
    {
        while (_at < _end)
        {
            var start = _at;
            switch (Now)
            {
                case '<' when IsAt("<!--"):
                    SkipPast("-->");
                    Add(start, TokenKind.Comment);
                    break;
                case '<' when IsAt("<![CDATA["):
                    SkipPast("]]>");
                    Add(start, TokenKind.Atom);
                    break;
                case '<' when IsAt("<!") || IsAt("<?"):
                    SkipPast(">");
                    Add(start, TokenKind.Keyword);
                    break;
                case '<' when char.IsLetter(Next) || Next is '/' or '_':
                    var (name, isOpen) = Tag(null);
                    if (isOpen && (name.Equals("script", StringComparison.OrdinalIgnoreCase) || name.Equals("style", StringComparison.OrdinalIgnoreCase)))
                    {
                        var close = _text.IndexOf($"</{name}", _at, _end - _at, StringComparison.OrdinalIgnoreCase);
                        ScanUntil(close < 0 ? _end : close, Languages.ForTag(name));
                    }

                    break;
                case '&':
                    _at++;
                    while (char.IsAsciiLetterOrDigit(Now) || Now == '#')
                    {
                        _at++;
                    }

                    if (Now == ';')
                    {
                        _at++;
                        Add(start, TokenKind.Atom);
                    }

                    break;
                default:
                    _at++;
                    break;
            }
        }
    }

    // From "<" to behind ">". Code is the language of values in braces, or null where there are none. Returns whether something follows that its end belongs to.
    private (string Name, bool IsOpen) Tag(Language? code)
    {
        var start = _at;
        var isEnd = Next == '/';
        _at += isEnd ? 2 : 1;
        var nameStart = _at;
        SkipTagName();
        var name = _text[nameStart.._at];
        Add(start, TokenKind.Tag);
        while (_at < _end)
        {
            SkipSpaces();
            var part = _at;
            if (IsAt("/>") || Now == '>')
            {
                var isEmpty = Now == '/';
                _at += isEmpty ? 2 : 1;
                Add(part, TokenKind.Tag);
                return (name, !isEmpty && !isEnd);
            }

            if (Now is '"' or '\'')
            {
                var quote = Now;
                _at++;
                SkipPast(quote.ToString());
                Add(part, TokenKind.String);
            }
            else if (Now == '{' && code != null)
            {
                Braces(code);
            }
            else if (IsTagLetter(Now))
            {
                SkipTagName();
                Add(part, TokenKind.Attribute);
            }
            else if (Now == '<')
            {
                // The one before was never closed.
                break;
            }
            else
            {
                _at++;
            }
        }

        return (name, false);
    }

    private static bool IsTagLetter(char letter) => char.IsLetterOrDigit(letter) || letter is '_' or '-' or ':' or '.' or '@' or '#' or '*';

    private void SkipTagName()
    {
        while (_at < _end && IsTagLetter(Now))
        {
            _at++;
        }
    }

    private void Braces(Language code)
    {
        _at++;
        if (_depth < MaxDepth)
        {
            _depth++;
            ScanCode(code, isInBraces: true);
            _depth--;
        }

        if (Now == '}')
        {
            _at++;
        }
    }

    // A tag in JavaScript with everything in it. The text between is no code: "don't" doesn't begin one.
    private bool Element(Language code)
    {
        if (Now != '<' || !(char.IsLetter(Next) || Next is '>' or '_') || _depth >= MaxDepth)
        {
            return false;
        }

        var (_, isOpen) = Tag(code);
        _depth++;
        while (isOpen && _at < _end)
        {
            if (Now == '{')
            {
                Braces(code);
            }
            else if (IsAt("</"))
            {
                _ = Tag(code);
                break;
            }
            else if (!Element(code))
            {
                _at++;
            }
        }

        _depth--;
        return true;
    }
}