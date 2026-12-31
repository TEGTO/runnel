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
        var marks = isBold || font.Measure(name) + canvas.Scaled(filter.Length) > bounds.Width ? [] : Marks(name, filter);
        var (x, at) = (bounds.X, 0);
        foreach (var mark in marks)
        {
            Write(at..mark.Start.Value, font);
            Write(mark, canvas.Fonts.Bold);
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