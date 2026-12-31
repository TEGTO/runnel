using System.Drawing;

namespace Runnel.Window;

// One line below the toolbar. Close is null for one that stays until its reason is gone.
internal sealed record Notice(string Text, bool IsWarning = false, (string Text, Action Click)? Link = null, Action? Close = null);

// Sizes are for 96 dpi.
internal static class NoticeBar
{
    public const int Height = 30;
    private const int Padding = 10;

    public static void Draw(Canvas canvas, Notice notice, Rectangle bounds)
    {
        var palette = canvas.Palette;
        var line = canvas.Scaled(1);
        var side = canvas.Scaled(Icons.Side);
        canvas.Fill(bounds, palette.Background);
        canvas.Fill(new Rectangle(bounds.X, bounds.Bottom - line, bounds.Width, line), palette.Line);
        var icon = new Rectangle(bounds.X + canvas.Scaled(Padding), bounds.Y, side, bounds.Height);
        if (notice.IsWarning)
        {
            canvas.Icon(Icons.Warning, icon, palette.Conflicted);
        }
        else
        {
            var circle = new Rectangle(icon.X, icon.Y + ((icon.Height - side) / 2), side, side);
            canvas.RoundBox(circle, Icons.Side / 2f, palette.New, palette.New);
            canvas.Icon(Icons.Tick, circle, palette.Background, 10);
        }

        var cross = new Rectangle(bounds.Right - canvas.Scaled(Padding) - side, bounds.Y, side, bounds.Height);
        if (notice.Close is { } close)
        {
            canvas.Icon(Icons.Cross, cross, canvas.Area(cross, close) ? palette.Text : palette.SecondaryText);
        }

        var right = cross.Left - canvas.Scaled(Padding);
        var text = new Rectangle(icon.Right + canvas.Scaled(Padding), bounds.Y + ((bounds.Height - canvas.Scaled(18)) / 2), 0, canvas.Scaled(18));
        var linkWidth = notice.Link is { } link ? canvas.Fonts.Text.Measure(link.Text) + 1 : 0;
        text.Width = Math.Min(RichText.WidthOf(canvas, notice.Text), right - text.X - linkWidth - canvas.Scaled(Padding));
        RichText.Draw(canvas, notice.Text, text, new RichStyle(palette.Text, palette.Text, IsOneLine: true));
        if (notice.Link is var (linkText, click))
        {
            var at = new Rectangle(text.Right + canvas.Scaled(Padding / 2f), text.Y, linkWidth, text.Height);
            canvas.FocusStop(at, click);
            canvas.Link(at, linkText, click);
        }
    }
}