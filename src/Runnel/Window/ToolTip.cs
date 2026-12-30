using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// More about what the mouse rests on.
internal sealed record ToolTip(string Text, Point At)
{
    private const int MaxWidth = 280;
    private const int BelowMouse = 20;

    // Returns where it is.
    public Rectangle Draw(Canvas canvas, Rectangle window)
    {
        var font = canvas.Fonts.Text;
        var (side, top) = (canvas.Scaled(10), canvas.Scaled(5));
        var width = Math.Min(canvas.Scaled(MaxWidth), Text.Split('\n').Max(font.Measure) + 1);
        var size = new Size(width + (2 * side), font.HeightOf(Text, width) + (2 * top));
        var y = At.Y + canvas.Scaled(BelowMouse);
        var box = new Rectangle(new Point(Math.Max(0, Math.Min(At.X, window.Right - size.Width - 1)), y + size.Height > window.Bottom ? At.Y - size.Height - top : y), size);
        canvas.RoundBox(box, 6, canvas.Palette.ToolTip, canvas.Palette.ToolTip);
        font.DrawLines(canvas.Dc, Text, Rectangle.Inflate(box, -side, -top), Palette.ToolTipText, DRAW_TEXT_FORMAT.DT_LEFT);
        return box;
    }
}