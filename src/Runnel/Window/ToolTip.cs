using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// More about what the mouse rests on. Sizes are for 96 dpi.
internal sealed record ToolTip(string Text, Rectangle Target)
{
    private const int MaxWidth = 280;
    private const int ArrowHeight = 6;

    // Returns where it is.
    public Rectangle Draw(Canvas canvas, Rectangle window)
    {
        var (font, color) = (canvas.Fonts.Small, canvas.Palette.ToolTip);
        var (side, top, arrow) = (canvas.Scaled(10), canvas.Scaled(5), canvas.Scaled(ArrowHeight));
        var width = Math.Min(canvas.Scaled(MaxWidth), Text.Split('\n').Max(font.Measure) + 1);
        var size = new Size(width + (2 * side), font.HeightOf(Text, width) + (2 * top));
        var middle = Target.X + (Target.Width / 2);
        var isAbove = Target.Bottom + arrow + size.Height > window.Bottom;
        var box = new Rectangle(new Point(Math.Max(0, Math.Min(middle - (size.Width / 2), window.Right - size.Width)), isAbove ? Target.Top - arrow - size.Height : Target.Bottom + arrow), size);
        canvas.Shadow(box, 8, 24, canvas.Palette.ToolTipShadow);
        canvas.RoundBox(box, 6, color, color);
        for (var i = 0; i < arrow; i++)
        {
            canvas.Fill(new Rectangle(middle - i, isAbove ? Target.Top - 1 - i : Target.Bottom + i, 2 * i, 1), color);
        }

        font.DrawLines(canvas.Dc, Text, Rectangle.Inflate(box, -side, -top), Palette.ToolTipText, DRAW_TEXT_FORMAT.DT_LEFT);
        return isAbove ? box with { Height = box.Height + arrow } : Rectangle.FromLTRB(box.Left, Target.Bottom, box.Right, box.Bottom);
    }
}