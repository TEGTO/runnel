using System.Drawing;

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
    private const int ButtonWidth = 45;
    private const int IconLeft = 10;
    private const float GlyphReach = 4.5f;

    public static int Height(float dpiScale) => (int)MathF.Round(Height96 * dpiScale);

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

    public static void Draw(Canvas canvas, float dpiScale, bool isMaximized, CaptionButton? hovered, CaptionButton? pressed, Action<int> openMenu, bool isActive = true)
    {
        // Fainter while another window has the keyboard.
        var faint = isActive ? 255 : 153;
        var bar = new Rectangle(0, 0, canvas.Frame.Size.Width, Height(dpiScale));
        canvas.Fill(bar, Palette.TitleBar);
        canvas.Icon(Icons.Drop, new Rectangle(canvas.Scaled(IconLeft), 0, canvas.Scaled(Icons.Side), bar.Height), Strokes.Mix(Palette.TitleBar, canvas.Palette.ToolbarSecondaryText, faint));
        MenuBar.Draw(canvas, open: null, showKeys: false, openMenu, faint);
        foreach (var button in Enum.GetValues<CaptionButton>())
        {
            var bounds = Bounds(button, bar.Width, dpiScale);
            if (button == hovered)
            {
                var (rest, down) = button == CaptionButton.Close ? (Palette.CloseHover, Palette.CloseDown) : (Palette.CaptionHover, Palette.CaptionDown);
                canvas.Fill(bounds, button == pressed ? down : rest);
            }

            DrawGlyph(canvas, button, bounds, dpiScale, isMaximized, button == hovered ? Palette.White : Strokes.Mix(Palette.TitleBar, Palette.TitleBarText, faint));
        }

        var line = Math.Max(1, (int)dpiScale);
        canvas.Fill(bar with { Y = bar.Bottom - line, Height = line }, Palette.TitleBarLine);
    }

    private static void DrawGlyph(Canvas canvas, CaptionButton button, Rectangle bounds, float dpiScale, bool isMaximized, uint color)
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
            Strokes.Draw(canvas.Frame.Pixels(), canvas.Frame.Size.Width, bounds, Array.ConvertAll(line, p => new PointF(center.X + (p.X * reach), center.Y + (p.Y * reach))), dpiScale, color);
        }
    }
}