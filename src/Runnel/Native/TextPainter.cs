using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Native;

// Text in the Windows interface font, in the size Desktop Plus uses.
internal sealed unsafe class TextPainter(float scale) : IDisposable
{
    private const float Size96 = 12;
    private const int NormalWeight = 400;

    private readonly HFONT _font = CreateFont(scale * Size96);

    public void Draw(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT align)
    {
        var previous = PInvoke.SelectObject(dc, new HGDIOBJ(_font.Value));
        _ = PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
        _ = PInvoke.SetTextColor(dc, ColorRef(color));
        var box = new RECT(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        fixed (char* start = text)
        {
            _ = PInvoke.DrawText(dc, start, text.Length, &box,
                align | DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_END_ELLIPSIS);
        }

        _ = PInvoke.SelectObject(dc, previous);
    }

    public void Dispose() => PInvoke.DeleteObject(new HGDIOBJ(_font.Value));

    private static COLORREF ColorRef(uint argb) => new(((argb & 0xFF) << 16) | (argb & 0xFF00) | ((argb >> 16) & 0xFF));

    private static HFONT CreateFont(float height)
    {
        fixed (char* name = "Segoe UI")
        {
            return PInvoke.CreateFont(-(int)MathF.Round(height), 0, 0, 0, NormalWeight, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET,
                FONT_OUTPUT_PRECISION.OUT_DEFAULT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.CLEARTYPE_QUALITY, 0, name);
        }
    }
}