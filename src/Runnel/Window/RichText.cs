using Runnel.Native;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

internal readonly record struct RichStyle(uint Color, uint BoldColor, bool IsSmall = false, bool IsCentered = false, bool IsOneLine = false);

// Sentences with names in them that stand out: "*main* is up to date". No branch can have an asterisk in its name.
internal static class RichText
{
    private const char BoldMark = '*';
    // Neither a branch nor a path can have it.
    private const char NameMark = '\u0001';

    private enum Kind
    {
        Plain,
        Bold,
        Name,
    }

    // A name has room around it, where it starts and where it ends.
    private readonly record struct Word(string Text, Kind Kind, bool HasSpace, int Width, int Before = 0, int After = 0);

    // In the code font on a background of its own.
    public static string Name(string name) => $"{NameMark}{name}{NameMark}";

    public static int WidthOf(Canvas canvas, string text) => WidthOf(Lines(canvas, text, int.MaxValue, isSmall: false)[0], canvas.Fonts.Text.Measure(" ")) + 1;

    public static int HeightOf(Canvas canvas, string text, int width, bool isSmall = false) => Lines(canvas, text, width, isSmall).Count * LineHeight(canvas, isSmall);

    // Where its last word ends, for what follows it.
    public static Point EndOf(Canvas canvas, string text, int width) =>
        Lines(canvas, text, width, isSmall: false) is var lines ? new Point(WidthOf(lines[^1], canvas.Fonts.Text.Measure(" ")), (lines.Count - 1) * LineHeight(canvas, isSmall: false)) : default;

    public static void Draw(Canvas canvas, string text, Rectangle bounds, RichStyle style)
    {
        var space = FontOf(canvas, Kind.Plain, style.IsSmall).Measure(" ");
        var line = bounds with { Height = LineHeight(canvas, style.IsSmall) };
        foreach (var words in Lines(canvas, text, style.IsOneLine ? int.MaxValue : bounds.Width, style.IsSmall))
        {
            line.X = bounds.X + (style.IsCentered ? Math.Max(0, (bounds.Width - WidthOf(words, space)) / 2) : 0);
            line.Width = bounds.Right - line.X;
            DrawNames(canvas, words, line, space);
            DrawLine(canvas, words, line, space, style);
            line.Y += line.Height;
        }
    }

    // Once around all words of a name.
    private static void DrawNames(Canvas canvas, List<Word> words, Rectangle line, int space)
    {
        var (x, start) = (line.X, line.X);
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            x += word.HasSpace && i > 0 ? space : 0;
            start = i == 0 || word.Before > 0 || words[i - 1].Kind != Kind.Name ? x : start;
            x += word.Width;
            if (word.Kind == Kind.Name && (word.After > 0 || i == words.Count - 1))
            {
                var box = Rectangle.FromLTRB(start, line.Top - canvas.Scaled(1), Math.Min(x, line.Right), line.Bottom + canvas.Scaled(1));
                canvas.RoundBox(box, 6, canvas.Palette.PathBackground, canvas.Palette.PathBackground);
            }
        }
    }

    private static void DrawLine(Canvas canvas, List<Word> words, Rectangle line, int space, RichStyle style)
    {
        var x = line.X;
        var isCut = style.IsOneLine && WidthOf(words, space) > line.Width;
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            x += word.HasSpace && i > 0 ? space : 0;
            var (font, color) = (FontOf(canvas, word.Kind, style.IsSmall), word.Kind == Kind.Bold ? style.BoldColor : style.Color);
            // Small letters of the code font stand higher than those around them.
            var drop = word.Kind == Kind.Name && style.IsSmall ? canvas.Scaled(1) : 0;
            var place = line with { X = x + word.Before, Y = line.Y + drop, Width = Math.Max(0, line.Right - x - word.Before) };
            if (isCut && x + word.Width + font.Measure("…") > line.Right)
            {
                font.Draw(canvas.Dc, $"{word.Text}…", place, color, DRAW_TEXT_FORMAT.DT_LEFT);
                return;
            }

            font.Draw(canvas.Dc, word.Text, place with { Width = Math.Min(place.Width, word.Width - word.Before + 1) }, color, DRAW_TEXT_FORMAT.DT_LEFT);
            x += word.Width;
        }
    }

    private static TextPainter FontOf(Canvas canvas, Kind kind, bool isSmall) => (kind, isSmall) switch
    {
        (Kind.Name, true) => canvas.Fonts.Code,
        (Kind.Name, false) => canvas.Fonts.Path,
        (Kind.Bold, true) => canvas.Fonts.SmallBold,
        (Kind.Bold, false) => canvas.Fonts.Strong,
        (_, true) => canvas.Fonts.Small,
        _ => canvas.Fonts.Text,
    };

    private static int LineHeight(Canvas canvas, bool isSmall) => canvas.Scaled(isSmall ? 17 : 18);

    private static List<List<Word>> Lines(Canvas canvas, string text, int width, bool isSmall)
    {
        var space = FontOf(canvas, Kind.Plain, isSmall).Measure(" ");
        var words = Words(canvas, text, isSmall).ToList();
        var lines = new List<List<Word>> { new() };
        var left = width;
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            // What follows without a space, such as a full stop, stays with it.
            var together = word.Width + words.Skip(i + 1).TakeWhile(w => !w.HasSpace).Sum(w => w.Width);
            if (word.HasSpace && lines[^1].Count > 0 && together + space > left)
            {
                lines.Add([]);
                left = width;
            }

            left -= word.HasSpace && lines[^1].Count > 0 ? space : 0;
            // Longer than a whole line, such as a path.
            while (word.Width > left && word.Text.Length > 1)
            {
                var font = FontOf(canvas, word.Kind, isSmall);
                var count = Math.Clamp(font.Fitting(word.Text, Math.Max(0, left - word.Before)), lines[^1].Count > 0 ? 0 : 1, word.Text.Length - 1);
                if (count > 0)
                {
                    lines[^1].Add(word with { Text = word.Text[..count], Width = word.Before + font.Measure(word.Text[..count]), After = 0 });
                    word = word with { Text = word.Text[count..], Width = font.Measure(word.Text[count..]) + word.After, Before = 0, HasSpace = false };
                }

                lines.Add([]);
                left = width;
            }

            if (word.Width > left && lines[^1].Count > 0)
            {
                lines.Add([]);
                left = width;
            }

            left -= word.Width;
            lines[^1].Add(word);
        }

        return lines;
    }

    private static IEnumerable<Word> Words(Canvas canvas, string text, bool isSmall)
    {
        var hasSpace = false;
        foreach (var (part, kind) in Parts(text))
        {
            var (font, room) = (FontOf(canvas, kind, isSmall), kind == Kind.Name ? canvas.Scaled(3) : 0);
            var words = part.Split(' ');
            for (var i = 0; i < words.Length; i++)
            {
                hasSpace |= i > 0;
                if (words[i].Length > 0)
                {
                    var (before, after) = (i == 0 ? room : 0, i == words.Length - 1 ? room : 0);
                    yield return new Word(words[i], kind, hasSpace, before + font.Measure(words[i]) + after, before, after);
                    hasSpace = false;
                }
            }
        }
    }

    private static IEnumerable<(string Text, Kind Kind)> Parts(string text)
    {
        foreach (var (outer, i) in text.Split(NameMark).Select((p, i) => (p, i)))
        {
            if (i % 2 == 1)
            {
                yield return (outer, Kind.Name);
                continue;
            }

            foreach (var (part, j) in outer.Split(BoldMark).Select((p, j) => (p, j)))
            {
                yield return (part, j % 2 == 1 ? Kind.Bold : Kind.Plain);
            }
        }
    }

    private static int WidthOf(List<Word> words, int space) => words.Sum(w => w.Width) + (space * words.Skip(1).Count(w => w.HasSpace));
}