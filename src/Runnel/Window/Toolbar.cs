using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// Path is that of the repository. Branch is null while it isn't known; IsDetached means that it is a commit.
internal sealed record ToolbarState(string? Path, string? Branch, bool IsDetached, bool IsMissing, bool IsListOpen);

// Below the title bar. Sizes are for 96 dpi.
internal static class Toolbar
{
    private const int Top = 28;
    private const int Height = 50;
    private const int BranchWidth = 230;
    private const int Padding = 10;
    private const int TextLeft = 36;

    public static int Bottom(Canvas canvas) => canvas.Scaled(Top + Height);

    public static Rectangle RepositoryButton(Canvas canvas, int sidebarWidth) => new(0, canvas.Scaled(Top), canvas.Scaled(sidebarWidth), canvas.Scaled(Height));

    public static void Draw(Canvas canvas, ToolbarState state, int sidebarWidth, Action openList, Action<Point> showMenu)
    {
        var palette = canvas.Palette;
        var line = canvas.Scaled(1);
        var bar = new Rectangle(0, canvas.Scaled(Top), canvas.Frame.Size.Width, canvas.Scaled(Height));
        canvas.Fill(bar, palette.Toolbar);
        var repository = RepositoryButton(canvas, sidebarWidth);
        var isOver = canvas.Area(new HotArea(repository, _ =>
        {
            openList();
            return null;
        }, state.Path == null ? null : showMenu, Tip: state.Path));
        if (state.IsListOpen || isOver)
        {
            canvas.Fill(repository, state.IsListOpen ? palette.Background : Palette.TitleBarHover);
        }

        var (text, secondary) = state.IsListOpen ? (palette.Text, palette.SecondaryText) : (palette.ToolbarText, palette.ToolbarSecondaryText);
        DrawButton(canvas, repository, state.IsMissing ? Icons.Warning : Icons.Computer, ("Current repository", Path.GetFileName(state.Path) ?? "Choose a repository"), (text, secondary));
        canvas.Icon(state.IsListOpen ? Icons.Up : Icons.Down, Rectangle.FromLTRB(repository.Right - canvas.Scaled(27), repository.Top, repository.Right - canvas.Scaled(11), repository.Bottom), text);
        canvas.Fill(new Rectangle(repository.Right - line, bar.Y, line, bar.Height), palette.ToolbarLine);
        if (state.Branch != null)
        {
            var branch = new Rectangle(repository.Right, bar.Y, canvas.Scaled(BranchWidth), bar.Height);
            _ = canvas.Area(new HotArea(branch, Tip: canvas.Fonts.Bold.Measure(state.Branch) > branch.Width - canvas.Scaled(2 * TextLeft) ? state.Branch : null));
            DrawButton(canvas, branch, state.IsDetached ? Icons.Commit : Icons.Branch, state.IsDetached ? ("Detached HEAD", $"On {state.Branch}") : ("Current branch", state.Branch), (palette.ToolbarText, palette.ToolbarSecondaryText));
            canvas.Fill(new Rectangle(branch.Right - line, bar.Y, line, bar.Height), palette.ToolbarLine);
        }

        canvas.Fill(bar with { Y = bar.Bottom - line, Height = line }, palette.IsDark ? palette.ToolbarLine : palette.Toolbar);
        if (state.IsListOpen)
        {
            canvas.Fill(repository with { Y = bar.Bottom - line, Height = line }, palette.Line);
        }
    }

    private static void DrawButton(Canvas canvas, Rectangle bounds, PointF[][] icon, (string Description, string Title) lines, (uint Text, uint Secondary) colors)
    {
        canvas.Icon(icon, new Rectangle(bounds.X + canvas.Scaled(Padding), bounds.Y, canvas.Scaled(Icons.Side), bounds.Height), colors.Text);
        var text = Rectangle.FromLTRB(bounds.X + canvas.Scaled(TextLeft), bounds.Y + canvas.Scaled(10), bounds.Right - canvas.Scaled(TextLeft), bounds.Y + canvas.Scaled(24));
        canvas.Fonts.Small.Draw(canvas.Dc, lines.Description, text, colors.Secondary, DRAW_TEXT_FORMAT.DT_LEFT);
        canvas.Fonts.Bold.Draw(canvas.Dc, lines.Title, text with { Y = text.Bottom, Height = canvas.Scaled(16) }, colors.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }
}