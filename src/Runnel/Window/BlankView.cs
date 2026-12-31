using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// Why a repository can't be shown. Code is a path or what Git said.
internal sealed record Problem(string Title, string Text, string? Code, IReadOnlyList<(string Text, Action Click)> Buttons, (string Text, Action Click)? Link = null);

// Shown instead of a repository. Sizes are for 96 dpi.
internal static class BlankView
{
    private const int CardWidth = 256;
    private const int CardHeight = 56;
    private const int Gap = 10;
    private const int ButtonWidth = 120;
    private const int ButtonHeight = 25;
    private const int MaxWidth = 600;
    private const int LineHeight = 18;

    public static void DrawStart(Canvas canvas, Rectangle area, IReadOnlyList<(PointF[][] Icon, string Text, Action Click)> cards)
    {
        var fonts = canvas.Fonts;
        var left = area.X + ((area.Width - canvas.Scaled(512)) / 2);
        var top = area.Y + canvas.Scaled(68);
        fonts.Huge.Draw(canvas.Dc, "Let's get started!", Rectangle.FromLTRB(left, top - canvas.Scaled(4), area.Right, top + canvas.Scaled(52)), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        fonts.Text.Draw(canvas.Dc, "Add a repository to Runnel, or drop its folder here", Rectangle.FromLTRB(left, top + canvas.Scaled(56), area.Right, top + canvas.Scaled(74)), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        top += canvas.Scaled(113);
        foreach (var (icon, text, click) in cards)
        {
            var card = new Rectangle(left, top, canvas.Scaled(CardWidth), canvas.Scaled(CardHeight));
            canvas.FocusStop(card, click);
            var colors = canvas.Palette.Secondary;
            var isOver = canvas.Area(card, click);
            canvas.RoundBox(card, 6, isOver ? colors.Hover : colors.Background, isOver ? colors.HoverBorder : colors.Border);
            canvas.Icon(icon, card with { Width = canvas.Scaled(CardHeight) }, canvas.Palette.Text, 24);
            var inner = Rectangle.FromLTRB(card.X + canvas.Scaled(50), card.Y, card.Right - canvas.Scaled(Gap), card.Bottom);
            var height = fonts.Text.HeightOf(text, inner.Width);
            fonts.Text.DrawLines(canvas.Dc, text, inner with { Y = card.Y + ((card.Height - height) / 2), Height = height }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            top += card.Height + canvas.Scaled(Gap);
        }
    }

    public static void DrawProblem(Canvas canvas, Rectangle area, Problem problem)
    {
        var fonts = canvas.Fonts;
        var width = canvas.Scaled(MaxWidth);
        var line = canvas.Scaled(LineHeight);
        var center = area.X + (area.Width / 2);
        var codeHeight = problem.Code == null ? 0 : fonts.Path.HeightOf(problem.Code, width - canvas.Scaled(Gap)) + canvas.Scaled(8);
        var linkHeight = problem.Link == null ? 0 : line + canvas.Scaled(5);
        // A little above the middle.
        var top = area.Y + ((area.Height - canvas.Scaled(170) - codeHeight - linkHeight) / 2);
        fonts.Large.Draw(canvas.Dc, problem.Title, Centered(top, width, canvas.Scaled(42)), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
        top += canvas.Scaled(54);
        fonts.Text.Draw(canvas.Dc, problem.Text, Centered(top, width, line), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
        top += line + canvas.Scaled(2);
        if (problem.Code != null)
        {
            // Several lines are as wide as they can be.
            var isShort = !problem.Code.Contains('\n', StringComparison.Ordinal);
            var code = Centered(top, isShort ? Math.Min(width, fonts.Path.Measure(problem.Code) + canvas.Scaled(Gap)) : width, codeHeight);
            canvas.RoundBox(code, 6, canvas.Palette.PathBackground, canvas.Palette.PathBackground);
            fonts.Path.DrawLines(canvas.Dc, problem.Code, Rectangle.Inflate(code, -canvas.Scaled(5), -canvas.Scaled(4)), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
            top += codeHeight;
        }

        if (problem.Link is { } link)
        {
            var bounds = Centered(top + canvas.Scaled(5), fonts.Text.Measure(link.Text) + 1, line);
            canvas.FocusStop(bounds, link.Click);
            canvas.Link(bounds, link.Text, link.Click);
            top += linkHeight;
        }

        var step = canvas.Scaled(ButtonWidth + Gap);
        var left = center - (((step * problem.Buttons.Count) - canvas.Scaled(Gap)) / 2);
        for (var i = 0; i < problem.Buttons.Count; i++)
        {
            var button = new Rectangle(left + (i * step), top + canvas.Scaled(26), canvas.Scaled(ButtonWidth), canvas.Scaled(ButtonHeight));
            canvas.FocusStop(button, problem.Buttons[i].Click);
            canvas.Button(button, problem.Buttons[i].Text, i == 0 ? canvas.Palette.Primary : canvas.Palette.Secondary, problem.Buttons[i].Click);
        }

        Rectangle Centered(int y, int boxWidth, int height) => new(center - (boxWidth / 2), y, boxWidth, height);
    }
}