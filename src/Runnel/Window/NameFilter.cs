using Runnel.Native;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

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

    // Which parts of a name made it match, for bold letters.
    public static List<Range> Marks(string name, string filter)
    {
        if (filter.Length == 0)
        {
            return [];
        }

        // The last one, because in a path that is the name of the file.
        if (name.LastIndexOf(filter, StringComparison.CurrentCultureIgnoreCase) is >= 0 and var start)
        {
            return [start..Math.Min(name.Length, start + filter.Length)];
        }

        return HasLetters(name, filter) ? MarkLetters(name, LettersOf(filter)) : [];
    }

    // What matched stands out.
    public static void Draw(Canvas canvas, string name, string filter, Rectangle bounds, uint color, bool isBold = false)
    {
        var font = isBold ? canvas.Fonts.Bold : canvas.Fonts.Text;
        var marks = isBold ? [] : Marks(name, filter);
        if (marks.Count > 0)
        {
            (name, marks) = Shorten(canvas, name, marks, bounds.Width, letters => (letters, name.Length));
        }

        Draw(canvas, name, marks, bounds, color, font);
    }

    public static void Draw(Canvas canvas, string name, List<Range> marks, Rectangle bounds, uint color) => Draw(canvas, name, marks, bounds, color, canvas.Fonts.Text);

    public static int Measure(Canvas canvas, string name, List<Range> marks)
    {
        var (width, at) = (0, 0);
        foreach (var mark in marks)
        {
            width += canvas.Fonts.Text.Measure(name[at..mark.Start.Value]) + canvas.Fonts.Strong.Measure(name[mark]);
            at = mark.End.Value;
        }

        return width + canvas.Fonts.Text.Measure(name[at..]);
    }

    // Of a part of the name.
    public static List<Range> Within(List<Range> marks, int start, int end) =>
        [.. marks.Where(m => m.End.Value > start && m.Start.Value < end).Select(m => (Math.Max(start, m.Start.Value) - start)..(Math.Min(end, m.End.Value) - start))];

    // As many letters as fit. Without says which part goes when so many stay.
    public static (string Name, List<Range> Marks) Shorten(Canvas canvas, string name, List<Range> marks, int width, Func<int, (int From, int To)> without)
    {
        if (Measure(canvas, name, marks) <= width)
        {
            return (name, marks);
        }

        // So many letters fit, and so many don't.
        var (fits, tooMany) = (0, name.Length);
        while (tooMany - fits > 1)
        {
            var middle = (fits + tooMany) / 2;
            var (text, inText) = Cut(middle);
            (fits, tooMany) = Measure(canvas, text, inText) <= width ? (middle, tooMany) : (fits, middle);
        }

        return Cut(fits);

        (string, List<Range>) Cut(int letters)
        {
            var (from, to) = without(letters);
            var after = Within(marks, to, name.Length).Select(m => (m.Start.Value + from + 1)..(m.End.Value + from + 1));
            return ($"{name[..from]}…{name[to..]}", [.. Within(marks, 0, from), .. after]);
        }
    }

    private static void Draw(Canvas canvas, string name, List<Range> marks, Rectangle bounds, uint color, TextPainter font)
    {
        var (x, at) = (bounds.X, 0);
        foreach (var mark in marks)
        {
            Write(at..mark.Start.Value, font);
            Write(mark, canvas.Fonts.Strong);
            at = mark.End.Value;
        }

        Write(at.., font);

        void Write(Range part, TextPainter painter)
        {
            var text = name[part];
            painter.Draw(canvas.Dc, text, Rectangle.FromLTRB(x, bounds.Top, bounds.Right, bounds.Bottom), color, DRAW_TEXT_FORMAT.DT_LEFT);
            x += painter.Measure(text);
        }
    }

    // What separates words may be left out of a name or stand elsewhere in it.
    private static string LettersOf(string filter) => string.Concat(filter.Where(c => !" _-:/\\".Contains(c)));

    public static bool HasLetters(string name, string filter)
    {
        var (letters, next) = (LettersOf(filter), 0);
        foreach (var letter in name)
        {
            if (next < letters.Length && IsSame(letter, letters[next]))
            {
                next++;
            }
        }

        return letters.Length > 0 && next == letters.Length;
    }

    // Of all the ways to find the letters, the one with most of them together or at the start of a word; the last of equals.
    private static List<Range> MarkLetters(string name, string letters)
    {
        const int Never = -1_000_000;
        // How good the rest can be from a place in the name and in the letters, not after and after a letter that was taken.
        var best = new (int Apart, int Joined)[name.Length + 1, letters.Length + 1];
        for (var i = name.Length; i >= 0; i--)
        {
            for (var j = 0; j < letters.Length; j++)
            {
                var skipped = i == name.Length ? Never : best[i + 1, j].Apart;
                best[i, j] = (Math.Max(skipped, Taken(i, j, false)), Math.Max(skipped, Taken(i, j, true)));
            }
        }

        var marks = new List<Range>();
        var (at, isJoined) = (0, false);
        for (var i = 0; i < name.Length && at < letters.Length; i++)
        {
            var taken = Taken(i, at, isJoined);
            if (taken <= best[i + 1, at].Apart)
            {
                isJoined = false;
                continue;
            }

            if (isJoined)
            {
                marks[^1] = marks[^1].Start..(i + 1);
            }
            else
            {
                marks.Add(i..(i + 1));
            }

            (at, isJoined) = (at + 1, true);
        }

        return marks;

        int Taken(int i, int j, bool isAfterOne)
        {
            if (i == name.Length || !IsSame(name[i], letters[j]))
            {
                return Never;
            }

            var isStart = i == 0 || !char.IsLetterOrDigit(name[i - 1]) || (char.IsUpper(name[i]) && char.IsLower(name[i - 1]));
            return (isAfterOne ? 2 : 0) + (isStart ? 1 : 0) + best[i + 1, j + 1].Joined;
        }
    }

    private static bool IsSame(char a, char b) => char.ToUpperInvariant(a) == char.ToUpperInvariant(b);
}