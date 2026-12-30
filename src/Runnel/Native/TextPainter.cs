using System.Drawing;
using System.Globalization;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Native;

// One font. The size is for 96 dpi.
internal sealed unsafe class TextPainter : IDisposable
{
    public const string Interface = "Segoe UI";
    // A font of its own. Asked for a heavier "Segoe UI", GDI only thickens the normal one, which makes it wider.
    public const string SemiBold = "Segoe UI Semibold";
    public const string Code = "Consolas";
    private const int Normal = 400;

    private const int TabWidth = 4;
    // No window is wide enough for more, and minified files have lines of megabytes.
    private const int MaxLetters = 2048;

    // Has nothing but the font in it, to measure with.
    private readonly HDC _measure = PInvoke.CreateCompatibleDC(HDC.Null);

    public TextPainter(float scale, string face, float size, bool isItalic = false)
    {
        fixed (char* name = face)
        {
            // Halves are rounded down: up, the headings are wider than those of Desktop Plus at 125%.
            Font = PInvoke.CreateFont(-(int)MathF.Ceiling((scale * size) - 0.5f), 0, 0, 0, Normal, isItalic ? 1u : 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET,
                FONT_OUTPUT_PRECISION.OUT_DEFAULT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.CLEARTYPE_QUALITY, 0, name);
        }

        _ = PInvoke.SelectObject(_measure, new HGDIOBJ(Font.Value));
        TEXTMETRICW metrics;
        _ = PInvoke.GetTextMetrics(_measure, &metrics);
        LineHeight = metrics.tmHeight;
    }

    public HFONT Font { get; }

    public int LineHeight { get; }

    public int Measure(string text)
    {
        SIZE size;
        fixed (char* start = text)
        {
            _ = PInvoke.GetTextExtentPoint32W(_measure, start, text.Length, &size);
        }

        return size.cx;
    }

    public int HeightOf(string text, int width)
    {
        var box = new RECT(0, 0, width, 0);
        fixed (char* start = text)
        {
            return PInvoke.DrawText(_measure, start, text.Length, &box, DRAW_TEXT_FORMAT.DT_CALCRECT | DRAW_TEXT_FORMAT.DT_WORDBREAK | DRAW_TEXT_FORMAT.DT_EDITCONTROL | DRAW_TEXT_FORMAT.DT_NOPREFIX);
        }
    }

    // One line in the middle of the height, shortened with an ellipsis.
    public void Draw(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT align) =>
        DrawAny(dc, text, bounds, color, align | DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_END_ELLIPSIS);

    // As many lines as it needs, from the top.
    public void DrawLines(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT align) =>
        DrawAny(dc, text, bounds, color, align | DRAW_TEXT_FORMAT.DT_WORDBREAK | DRAW_TEXT_FORMAT.DT_EDITCONTROL | DRAW_TEXT_FORMAT.DT_NOPREFIX);

    // The letter after "&" is underlined when the menu is used by keyboard.
    public void DrawMenuText(HDC dc, string text, Rectangle bounds, uint color, bool showKeys) =>
        DrawAny(dc, text, bounds, color, DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | (showKeys ? 0 : DRAW_TEXT_FORMAT.DT_HIDEPREFIX));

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

        Output(dc, new ReadOnlySpan<char>(letters, count), bounds.Left, bounds, color);
    }

    // At the right edge, as fast as DrawCode.
    public void DrawNumber(HDC dc, int number, Rectangle bounds, uint color)
    {
        Span<char> digits = stackalloc char[11];
        _ = number.TryFormat(digits, out var count, provider: CultureInfo.InvariantCulture);
        var previous = PInvoke.SetTextAlign(dc, TEXT_ALIGN_OPTIONS.TA_RIGHT);
        Output(dc, digits[..count], bounds.Right, bounds, color);
        _ = PInvoke.SetTextAlign(dc, (TEXT_ALIGN_OPTIONS)previous);
    }

    public static COLORREF ColorRef(uint argb) => new(((argb & 0xFF) << 16) | (argb & 0xFF00) | ((argb >> 16) & 0xFF));

    public void Dispose()
    {
        _ = PInvoke.DeleteDC(_measure);
        _ = PInvoke.DeleteObject(new HGDIOBJ(Font.Value));
    }

    private void DrawAny(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT format)
    {
        var previous = Prepare(dc, color);
        var box = new RECT(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        fixed (char* start = text)
        {
            _ = PInvoke.DrawText(dc, start, text.Length, &box, format);
        }

        _ = PInvoke.SelectObject(dc, previous);
    }

    private void Output(HDC dc, ReadOnlySpan<char> text, int x, Rectangle bounds, uint color)
    {
        var previous = Prepare(dc, color);
        var box = new RECT(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        fixed (char* letters = text)
        {
            _ = PInvoke.ExtTextOut(dc, x, bounds.Top + ((bounds.Height - LineHeight) / 2), ETO_OPTIONS.ETO_CLIPPED, &box, letters, (uint)text.Length, null);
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