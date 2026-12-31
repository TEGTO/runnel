using System.Buffers;

namespace Runnel.Diff;

// How wide letters of the code font are: the usual ones all the same, others as they are asked for. Texts begin at the left edge, which matters for tabs.
internal sealed class CodeText(int cell, Func<string, int> measure)
{
    private const int TabWidth = 4;
    private static readonly SearchValues<char> Usual = SearchValues.Create([.. Enumerable.Range(' ', 95).Select(c => (char)c)]);

    private readonly Dictionary<string, int> _widths = [];

    public int Cell => cell;

    // How many rows it takes when it is broken at any letter. At least one.
    public int CountRows(ReadOnlySpan<char> text, int width)
    {
        var (count, at) = (1, End(text, 0, width));
        while (at < text.Length)
        {
            (count, at) = (count + 1, End(text, at, width));
        }

        return count;
    }

    // Where a row ends that starts there. At least one letter further, however narrow it is.
    public int End(ReadOnlySpan<char> text, int start, int width)
    {
        var fitting = Math.Max(1, width / cell);
        var usual = text[start..Math.Min(text.Length, start + fitting)];
        if (!usual.ContainsAnyExcept(Usual))
        {
            return start + usual.Length;
        }

        var (at, x) = (start, 0);
        while (at < text.Length)
        {
            var (count, letter) = Letter(text[at..], x);
            if (x + letter > width && at > start)
            {
                break;
            }

            (at, x) = (at + count, x + letter);
        }

        return at;
    }

    // The letters at the beginning that can be drawn at once, and how wide they are: usual ones, other ones or a tab. X is where they begin.
    public (int Count, int Width) Run(ReadOnlySpan<char> text, int x)
    {
        var usual = text.IndexOfAnyExcept(Usual);
        if (usual != 0)
        {
            var length = usual < 0 ? text.Length : usual;
            return (length, length * cell);
        }

        var (count, width) = Letter(text, x);
        while (text[0] != '\t' && count < text.Length && text[count] != '\t' && !Usual.Contains(text[count]))
        {
            var (more, wider) = Letter(text[count..], x + width);
            (count, width) = (count + more, width + wider);
        }

        return (count, width);
    }

    public int WidthTo(ReadOnlySpan<char> text)
    {
        var x = 0;
        while (text.Length > 0)
        {
            var (count, width) = Run(text, x);
            x += width;
            text = text[count..];
        }

        return x;
    }

    // The first letter of which something can be seen when so much is scrolled out, and where it begins.
    public (int Place, int X) Skip(ReadOnlySpan<char> text, int width)
    {
        var usual = Math.Min(text.Length, width / cell);
        if (!text[..usual].ContainsAnyExcept(Usual))
        {
            return (usual, usual * cell);
        }

        var (at, x) = (0, 0);
        while (at < text.Length && Letter(text[at..], x) is var (count, letter) && x + letter <= width)
        {
            (at, x) = (at + count, x + letter);
        }

        return (at, x);
    }

    // The place between two letters that is nearest.
    public int PlaceAt(ReadOnlySpan<char> text, int width)
    {
        var (at, x) = Skip(text, Math.Max(0, width));
        return at < text.Length && Letter(text[at..], x) is var (count, letter) && width >= x + (letter / 2) ? at + count : at;
    }

    private (int Count, int Width) Letter(ReadOnlySpan<char> text, int x)
    {
        if (Usual.Contains(text[0]))
        {
            return (1, cell);
        }

        if (text[0] == '\t')
        {
            var tab = TabWidth * cell;
            return (1, tab - (x % tab));
        }

        var count = text.Length > 1 && char.IsSurrogatePair(text[0], text[1]) ? 2 : 1;
        var key = text[..count].ToString();
        if (!_widths.TryGetValue(key, out var width))
        {
            _widths[key] = width = measure(key);
        }

        return (count, width);
    }
}