using Runnel.Native;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

internal enum CaptionButton
{
    Minimize,
    Maximize,
    Close,
}

// Sizes are for 96 dpi and scale with the window.
internal static class TitleBar
{
    private const int Height96 = 28;
    private const int ButtonWidth = 46;
    private const int Padding = 10;
    private const float GlyphReach = 4.5f;

    public static int Height(float dpiScale) => (int)(Height96 * dpiScale);

    public static Rectangle Bounds(CaptionButton button, int width, float dpiScale)
    {
        var side = (int)(ButtonWidth * dpiScale);
        return new Rectangle(width - ((3 - (int)button) * side), 0, side, Height(dpiScale));
    }

    public static CaptionButton? ButtonAt(Point at, int width, float dpiScale)
    {
        foreach (var button in Enum.GetValues<CaptionButton>())
        {
            if (Bounds(button, width, dpiScale).Contains(at))
            {
                return button;
            }
        }

        return null;
    }

    public static void Draw(DibSurface frame, float dpiScale, TextPainter text, string title, bool isMaximized, CaptionButton? hovered)
    {
        var bar = new Rectangle(0, 0, frame.Size.Width, Height(dpiScale));
        frame.Fill(bar, Palette.TitleBar);
        text.Draw(frame.Dc, title, Rectangle.Inflate(bar, -(int)(Padding * dpiScale), 0), Palette.TitleBarText, DRAW_TEXT_FORMAT.DT_LEFT);
        foreach (var button in Enum.GetValues<CaptionButton>())
        {
            var bounds = Bounds(button, bar.Width, dpiScale);
            if (button == hovered)
            {
                frame.Fill(bounds, button == CaptionButton.Close ? Palette.CloseHover : Palette.TitleBarHover);
            }

            DrawGlyph(frame, button, bounds, dpiScale, isMaximized, button == hovered ? Palette.White : Palette.TitleBarText);
        }

        var line = Math.Max(1, (int)dpiScale);
        frame.Fill(bar with { Y = bar.Bottom - line, Height = line }, Palette.TitleBarLine);
    }

    private static void DrawGlyph(DibSurface frame, CaptionButton button, Rectangle bounds, float dpiScale, bool isMaximized, uint color)
    {
        PointF[][] lines = button switch
        {
            CaptionButton.Minimize => [[new(-1, 0), new(1, 0)]],
            CaptionButton.Maximize when isMaximized => [[new(-1, -0.5f), new(0.5f, -0.5f), new(0.5f, 1), new(-1, 1), new(-1, -0.5f)], [new(-0.5f, -0.5f), new(-0.5f, -1), new(1, -1), new(1, 0.5f), new(0.5f, 0.5f)]],
            CaptionButton.Maximize => [[new(-1, -1), new(1, -1), new(1, 1), new(-1, 1), new(-1, -1)]],
            CaptionButton.Close or _ => [[new(-1, -1), new(1, 1)], [new(1, -1), new(-1, 1)]],
        };
        var center = new PointF(bounds.X + (bounds.Width / 2) + 0.5f, bounds.Y + (bounds.Height / 2) + 0.5f);
        var reach = GlyphReach * dpiScale;
        foreach (var line in lines)
        {
            Strokes.Draw(frame.Pixels(), frame.Size.Width, bounds, Array.ConvertAll(line, p => new PointF(center.X + (p.X * reach), center.Y + (p.Y * reach))), dpiScale, color);
        }
    }
}