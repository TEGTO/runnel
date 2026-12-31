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

        if (name.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) is >= 0 and var start)
        {
            return [start..Math.Min(name.Length, start + filter.Length)];
        }

        var marks = new List<Range>();
        for (var i = 0; i < name.Length && marks.Count < filter.Length; i++)
        {
            if (char.ToUpperInvariant(name[i]) == char.ToUpperInvariant(filter[marks.Count]))
            {
                marks.Add(i..(i + 1));
            }
        }

        return marks.Count == filter.Length ? marks : [];
    }

    // What matched stands out, as long as all of it fits.
    public static void Draw(Canvas canvas, string name, string filter, Rectangle bounds, uint color, bool isBold = false)
    {
        var font = isBold ? canvas.Fonts.Bold : canvas.Fonts.Text;
        var marks = isBold ? [] : Marks(name, filter);
        marks = Measure(canvas, name, marks) > bounds.Width ? [] : marks;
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

    private static bool HasLetters(string name, string letters)
    {
        var next = 0;
        foreach (var letter in name)
        {
            if (next < letters.Length && char.ToUpperInvariant(letter) == char.ToUpperInvariant(letters[next]))
            {
                next++;
            }
        }

        return next == letters.Length;
    }
}