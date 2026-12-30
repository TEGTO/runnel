using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// Changes and History above the left side. Sizes are for 96 dpi.
internal static class ViewTabs
{
    public const int Height = 29;
    private const int Padding = 10;
    private const int BadgeHeight = 13;

    public static void Draw(Canvas canvas, Rectangle tabs, int changes, bool isHistory, Action<bool> choose)
    {
        var palette = canvas.Palette;
        var line = canvas.Scaled(1);
        var left = tabs with { Width = tabs.Width / 2 };
        var right = Rectangle.FromLTRB(left.Right, tabs.Top, tabs.Right, tabs.Bottom);
        DrawTab(left, "Changes", changes, isChosen: !isHistory, () => choose(false));
        DrawTab(right, "History", 0, isHistory, () => choose(true));
        canvas.Fill(new Rectangle(left.Right - line, tabs.Y, line, tabs.Height), palette.Line);
        canvas.Fill(new Rectangle(tabs.X, tabs.Bottom - line, tabs.Width, line), palette.Line);
        var chosen = isHistory ? right : Rectangle.FromLTRB(left.Left, left.Top, left.Right - line, left.Bottom);
        canvas.Fill(Rectangle.FromLTRB(chosen.Left, chosen.Bottom - canvas.Scaled(3), chosen.Right, chosen.Bottom), Palette.Accent);

        void DrawTab(Rectangle tab, string title, int count, bool isChosen, Action click)
        {
            var isOver = canvas.Area(tab, click);
            var number = count == 0 ? null : $"{count}";
            var numberWidth = number == null ? 0 : canvas.Fonts.Count.Measure(number) + canvas.Scaled(Padding);
            var gap = number == null ? 0 : canvas.Scaled(5);
            var width = canvas.Fonts.Text.Measure(title);
            var x = tab.X + ((tab.Width - width - gap - numberWidth) / 2);
            canvas.Fonts.Text.Draw(canvas.Dc, title, tab with { X = x }, isChosen || isOver ? palette.Text : palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
            if (number != null)
            {
                var badge = new Rectangle(x + width + gap, tab.Y + ((tab.Height - canvas.Scaled(BadgeHeight)) / 2), numberWidth, canvas.Scaled(BadgeHeight));
                canvas.RoundBox(badge, BadgeHeight / 2f, palette.CountBadge, palette.CountBadge);
                canvas.Fonts.Count.Draw(canvas.Dc, number, badge, palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
            }
        }
    }
}