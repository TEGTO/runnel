using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// Sentences with names in them that stand out: "*main* is up to date". No branch can have an asterisk in its name.
internal static class RichText
{
    private const char Mark = '*';

    private readonly record struct Word(string Text, bool IsBold, bool HasSpace, int Width);

    public static int WidthOf(Canvas canvas, string text) => WidthOf(Lines(canvas, text, int.MaxValue)[0], canvas.Fonts.Text.Measure(" ")) + 1;

    public static int HeightOf(Canvas canvas, string text, int width) => Lines(canvas, text, width).Count * canvas.Scaled(18);

    // Where its last word ends, for what follows it.
    public static Point EndOf(Canvas canvas, string text, int width) =>
        Lines(canvas, text, width) is var lines ? new Point(WidthOf(lines[^1], canvas.Fonts.Text.Measure(" ")), (lines.Count - 1) * canvas.Scaled(18)) : default;

    public static void Draw(Canvas canvas, string text, Rectangle bounds, uint color, uint boldColor, bool isCentered = false, bool isOneLine = false)
    {
        var space = canvas.Fonts.Text.Measure(" ");
        var line = bounds with { Height = canvas.Scaled(18) };
        foreach (var words in Lines(canvas, text, isOneLine ? int.MaxValue : bounds.Width))
        {
            var x = bounds.X + (isCentered ? Math.Max(0, (bounds.Width - WidthOf(words, space)) / 2) : 0);
            var isCut = isOneLine && WidthOf(words, space) > bounds.Width;
            foreach (var word in words)
            {
                x += word.HasSpace && word != words[0] ? space : 0;
                var font = word.IsBold ? canvas.Fonts.Bold : canvas.Fonts.Text;
                if (isCut && x + word.Width + font.Measure("…") > bounds.Right)
                {
                    font.Draw(canvas.Dc, $"{word.Text}…", line with { X = x, Width = Math.Max(0, bounds.Right - x) }, word.IsBold ? boldColor : color, DRAW_TEXT_FORMAT.DT_LEFT);
                    return;
                }

                // One that is longer than the whole line ends in dots.
                font.Draw(canvas.Dc, word.Text, line with { X = x, Width = Math.Clamp(bounds.Right - x, 0, word.Width + 1) }, word.IsBold ? boldColor : color, DRAW_TEXT_FORMAT.DT_LEFT);
                x += word.Width;
            }

            line.Y += line.Height;
        }
    }

    private static List<List<Word>> Lines(Canvas canvas, string text, int width)
    {
        var space = canvas.Fonts.Text.Measure(" ");
        var lines = new List<List<Word>> { new() };
        var left = width;
        foreach (var word in Words(canvas, text))
        {
            if (word.HasSpace && lines[^1].Count > 0 && word.Width + space > left)
            {
                lines.Add([]);
                left = width;
            }

            left -= word.Width + (word.HasSpace && lines[^1].Count > 0 ? space : 0);
            lines[^1].Add(word);
        }

        return lines;
    }

    private static IEnumerable<Word> Words(Canvas canvas, string text)
    {
        var isBold = false;
        var hasSpace = false;
        foreach (var part in text.Split(Mark))
        {
            var font = isBold ? canvas.Fonts.Bold : canvas.Fonts.Text;
            foreach (var (word, i) in part.Split(' ').Select((w, i) => (w, i)))
            {
                hasSpace |= i > 0;
                if (word.Length > 0)
                {
                    yield return new Word(word, isBold, hasSpace, font.Measure(word));
                    hasSpace = false;
                }
            }

            isBold = !isBold;
        }
    }

    private static int WidthOf(List<Word> words, int space) => words.Sum(w => w.Width) + (space * words.Skip(1).Count(w => w.HasSpace));
}