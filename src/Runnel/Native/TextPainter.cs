using System.Drawing;
using System.Globalization;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Native;

// One font. The size is that of Desktop Plus.
internal sealed unsafe class TextPainter(float scale, string face = TextPainter.Interface) : IDisposable
{
    public const string Interface = "Segoe UI";
    public const string Code = "Consolas";

    private const float Size96 = 12;
    private const int NormalWeight = 400;
    private const float LineHeight = 1.17f; // of Consolas, in font sizes
    private const int TabWidth = 4;
    // No window is wide enough for more, and minified files have lines of megabytes.
    private const int MaxLetters = 2048;

    private readonly HFONT _font = CreateFont(scale * Size96, face);

    public void Draw(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT align)
    {
        var previous = Prepare(dc, color);
        var box = new RECT(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        fixed (char* start = text)
        {
            _ = PInvoke.DrawText(dc, start, text.Length, &box,
                align | DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_END_ELLIPSIS);
        }

        _ = PInvoke.SelectObject(dc, previous);
    }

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

    public void Dispose() => PInvoke.DeleteObject(new HGDIOBJ(_font.Value));

    private void Output(HDC dc, ReadOnlySpan<char> text, int x, Rectangle bounds, uint color)
    {
        var previous = Prepare(dc, color);
        var box = new RECT(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        var top = bounds.Top + ((bounds.Height - (int)(scale * Size96 * LineHeight)) / 2);
        fixed (char* letters = text)
        {
            _ = PInvoke.ExtTextOut(dc, x, top, ETO_OPTIONS.ETO_CLIPPED, &box, letters, (uint)text.Length, null);
        }

        _ = PInvoke.SelectObject(dc, previous);
    }

    private HGDIOBJ Prepare(HDC dc, uint color)
    {
        _ = PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
        _ = PInvoke.SetTextColor(dc, new COLORREF(((color & 0xFF) << 16) | (color & 0xFF00) | ((color >> 16) & 0xFF)));
        return PInvoke.SelectObject(dc, new HGDIOBJ(_font.Value));
    }

    private static HFONT CreateFont(float height, string face)
    {
        fixed (char* name = face)
        {
            return PInvoke.CreateFont(-(int)MathF.Round(height), 0, 0, 0, NormalWeight, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET,
                FONT_OUTPUT_PRECISION.OUT_DEFAULT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.CLEARTYPE_QUALITY, 0, name);
        }
    }
}