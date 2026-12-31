using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Native;

// One font. The size is for 96 dpi.
internal sealed unsafe class TextPainter : IDisposable
{
    public const string Interface = "Segoe UI";
    // A font of its own. Asked for a heavier "Segoe UI", GDI only knows the bold one.
    public const string SemiBold = "Segoe UI Semibold";
    public const string Code = "Consolas";
    public const int Normal = 400;
    public const int Heavy = 700;
    // CLEARTYPE_NATURAL_QUALITY, which the metadata of Windows lacks. Letters are as far apart as in Desktop Plus, instead of being squeezed to whole pixels.
    private const FONT_QUALITY ClearTypeNatural = (FONT_QUALITY)6;

    // Its darkest channel.
    private const int LightText = 0xD8;

    private const int TabWidth = 4;
    // No window is wide enough for more, and minified files have lines of megabytes.
    private const int MaxLetters = 2048;

    // Of Segoe UI, in parts of its size: how far it reaches above and below the line it stands on.
    private const float Ascent = 1.079f;
    private const float Descent = 0.251f;

    // How much lower than in the middle of its height Desktop Plus puts a line.
    private readonly int _lower;

    // To measure with. Letters are as wide as on the window's own picture only on one of the same kind.
    private readonly DibSurface _picture = new(new Size(1, 1));
    private readonly HDC _measure;

    public TextPainter(float scale, string face, float size, bool isItalic = false, int weight = Normal)
    {
        _measure = _picture.Dc;
        fixed (char* name = face)
        {
            // Halves are rounded down: up, the headings are wider than those of Desktop Plus at 125%.
            Font = PInvoke.CreateFont(-(int)MathF.Ceiling((scale * size) - 0.5f), 0, 0, 0, weight, isItalic ? 1u : 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET,
                FONT_OUTPUT_PRECISION.OUT_DEFAULT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, ClearTypeNatural, 0, name);
        }

        _ = PInvoke.SelectObject(_measure, new HGDIOBJ(Font.Value));
        TEXTMETRICW metrics;
        _ = PInvoke.GetTextMetrics(_measure, &metrics);
        LineHeight = metrics.tmHeight;
        Pitch = (int)MathF.Round(size * scale * 1.5f);
        if (face is Interface or SemiBold)
        {
            // The browser rounds both parts by themselves.
            var (above, below) = (MathF.Round(size * scale * Ascent), MathF.Round(size * scale * Descent));
            _lower = (int)MathF.Round(above - metrics.tmAscent + ((metrics.tmHeight - above - below) / 2), MidpointRounding.ToPositiveInfinity);
        }
    }

    public HFONT Font { get; }

    public int LineHeight { get; }

    // From one line to the next, where there are several.
    public int Pitch { get; }

    public int Measure(string text)
    {
        SIZE size;
        fixed (char* start = text)
        {
            _ = PInvoke.GetTextExtentPoint32W(_measure, start, text.Length, &size);
        }

        return size.cx;
    }

    public int HeightOf(string text, int width) => Lines(text, width).Count() * Pitch;

    // One line in the middle of the height, shortened with an ellipsis.
    public void Draw(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT align) =>
        DrawAny(dc, text, bounds with { Y = bounds.Y + _lower }, color, align | DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_END_ELLIPSIS, TimesOf(color));

    // As many lines as it needs, from the top.
    public void DrawLines(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT align)
    {
        var line = bounds with { Height = Pitch };
        foreach (var part in Lines(text, bounds.Width).TakeWhile(_ => line.Y < bounds.Bottom))
        {
            Draw(dc, part, line, color, align);
            line.Y += Pitch;
        }
    }

    // Like an edit box of Windows does it, to stand in for one: also light text only once.
    public void DrawLikeEdit(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT align) =>
        DrawAny(dc, text, bounds, color, align | DRAW_TEXT_FORMAT.DT_WORDBREAK | DRAW_TEXT_FORMAT.DT_EDITCONTROL | DRAW_TEXT_FORMAT.DT_NOPREFIX, times: 1);

    // The letter after "&" is underlined when the menu is used by keyboard.
    public void DrawMenuText(HDC dc, string text, Rectangle bounds, uint color, bool showKeys) =>
        DrawAny(dc, text, bounds with { Y = bounds.Y + _lower }, color, DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | (showKeys ? 0 : DRAW_TEXT_FORMAT.DT_HIDEPREFIX), TimesOf(color));

    // A line of code from its left edge, cut off at the right. Several times faster than Draw.
    public void DrawCode(HDC dc, ReadOnlySpan<char> text, Rectangle bounds, uint color)
    {
        var letters = stackalloc char[MaxLetters];
        var count = 0;
        foreach (var letter in text)
        {
            if (count > MaxLetters - TabWidth)
            {
                break;
            }

            if (letter == '\t')
            {
                do
                {
                    letters[count++] = ' ';
                }
                while (count % TabWidth != 0);
            }
            else
            {
                letters[count++] = letter;
            }
        }

        var previous = Select(dc);
        Put(dc, new ReadOnlySpan<char>(letters, count), new Point(bounds.Left, bounds.Top + ((bounds.Height - LineHeight) / 2)), bounds, color);
        Unselect(dc, previous);
    }

    // For many pieces in this font, one after another. Returns the one that was there before.
    public HGDIOBJ Select(HDC dc) => Prepare(dc, 0);

    public static void Unselect(HDC dc, HGDIOBJ before) => PInvoke.SelectObject(dc, before);

    // Between the two. At is the top left corner.
    public static void Put(HDC dc, ReadOnlySpan<char> text, Point at, Rectangle clip, uint color)
    {
        _ = PInvoke.SetTextColor(dc, ColorRef(color));
        var box = new RECT(clip.Left, clip.Top, clip.Right, clip.Bottom);
        fixed (char* letters = text)
        {
            for (var i = 0; i < TimesOf(color); i++)
            {
                _ = PInvoke.ExtTextOut(dc, at.X, at.Y, ETO_OPTIONS.ETO_CLIPPED, &box, letters, (uint)text.Length, null);
            }
        }
    }

    // The browser makes light text heavier, GDI does not. Drawn twice, white text has as much ink as in Desktop Plus, within 2%.
    private static int TimesOf(uint color) => Math.Min((byte)color, Math.Min((byte)(color >> 8), (byte)(color >> 16))) >= LightText ? 2 : 1;

    public static COLORREF ColorRef(uint argb) => new(((argb & 0xFF) << 16) | (argb & 0xFF00) | ((argb >> 16) & 0xFF));

    public void Dispose()
    {
        _picture.Dispose();
        _ = PInvoke.DeleteObject(new HGDIOBJ(Font.Value));
    }

    // Broken at spaces, or anywhere in a word that is too long for a line.
    private IEnumerable<string> Lines(string text, int width)
    {
        foreach (var paragraph in text.Split('\n'))
        {
            var rest = paragraph.TrimEnd('\r');
            while (Fitting(rest, width) is var count && count < rest.Length)
            {
                var space = rest.LastIndexOf(' ', count);
                yield return rest[..(space > 0 ? space : Math.Max(1, count))];
                rest = space > 0 ? rest[(space + 1)..] : rest[Math.Max(1, count)..];
            }

            yield return rest;
        }
    }

    // How many letters.
    public int Fitting(string text, int width)
    {
        var count = 0;
        SIZE size;
        fixed (char* start = text)
        {
            _ = PInvoke.GetTextExtentExPoint(_measure, start, text.Length, width, &count, null, &size);
        }

        return text.Length == 0 ? 0 : count;
    }

    private void DrawAny(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT format, int times)
    {
        var previous = Prepare(dc, color);
        var box = new RECT(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        fixed (char* start = text)
        {
            for (var i = 0; i < times; i++)
            {
                _ = PInvoke.DrawText(dc, start, text.Length, &box, format);
            }
        }

        _ = PInvoke.SelectObject(dc, previous);
    }

    private HGDIOBJ Prepare(HDC dc, uint color)
    {
        _ = PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
        _ = PInvoke.SetTextColor(dc, ColorRef(color));
        return PInvoke.SelectObject(dc, new HGDIOBJ(Font.Value));
    }
}