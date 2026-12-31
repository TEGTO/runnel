using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

internal enum ToolbarList
{
    None,
    Repositories,
    Worktrees,
    Branches,
    Sync,
}

// The last button. Run is null when nothing can be done. While something is under way, Share is how much of it is done.
internal sealed record SyncButton(PointF[][] Icon, string Title, string Text, int Ahead, int Behind, Action? Run, bool HasMore, double? Share = null);

// Path is that of the repository. Branch is null while it isn't known; IsDetached means that it is a commit.
internal sealed record ToolbarState(string? Path, string? Branch, bool IsDetached, bool IsMissing, ToolbarList Open, SyncButton? Sync)
{
    // Null when there is only one.
    public string? Worktree { get; init; }

    // The branch whose commits are made anew. Null when none is.
    public string? Rebased { get; init; }
}

internal sealed record ToolbarActions(Action OpenRepositories, Action<Point> ShowMenu, Action OpenBranches, Action<Point> ShowBranchMenu, Action OpenSync, Action OpenWorktrees);

// Below the title bar. Sizes are for 96 dpi.
internal static class Toolbar
{
    private const int Top = 28;
    private const int Height = 50;
    // Of all but the first one, when there is enough room.
    public const int ButtonWidth = 230;
    private const int ArrowWidth = 39;
    private const int BadgeHeight = 14;
    private const int Padding = 10;
    private const int TextLeft = 36;
    public const int Bottom96 = Top + Height;

    public static int Bottom(Canvas canvas) => canvas.Scaled(Bottom96);

    public static Rectangle RepositoryButton(Canvas canvas, int sidebarWidth) => new(0, canvas.Scaled(Top), canvas.Scaled(sidebarWidth), canvas.Scaled(Height));

    // Width is that of the buttons after the first one. Returns the button of the branch.
    public static Rectangle Draw(Canvas canvas, ToolbarState state, int sidebarWidth, int width, ToolbarActions actions)
    {
        var palette = canvas.Palette;
        var line = canvas.Scaled(1);
        var bar = new Rectangle(0, canvas.Scaled(Top), canvas.Frame.Size.Width, canvas.Scaled(Height));
        canvas.Fill(bar, palette.Toolbar);
        var repository = RepositoryButton(canvas, sidebarWidth);
        DrawList(canvas, repository, state.IsMissing ? Icons.Warning : Icons.Computer, ("Current repository", Path.GetFileName(state.Path) ?? "Choose a repository"), state.Open == ToolbarList.Repositories,
            new HotArea(repository, Pressing(actions.OpenRepositories), state.Path == null ? null : actions.ShowMenu, Tip: state.Open == ToolbarList.Repositories ? null : state.Path));
        var opened = state.Open == ToolbarList.Repositories ? repository : Rectangle.Empty;
        var branch = repository with { X = repository.Right, Width = canvas.Scaled(width) };
        if (state.Worktree != null)
        {
            DrawList(canvas, branch, Icons.Worktree, ("Current worktree", state.Worktree), state.Open == ToolbarList.Worktrees, new HotArea(branch, Pressing(actions.OpenWorktrees), Tip: state.Open == ToolbarList.Worktrees ? null : state.Worktree));
            opened = state.Open == ToolbarList.Worktrees ? branch : opened;
            branch.X = branch.Right;
        }

        if (state.Branch != null)
        {
            var isCut = canvas.Fonts.Bold.Measure(state.Branch) > branch.Width - canvas.Scaled(2 * TextLeft);
            var lines = state.IsDetached ? ("Detached HEAD", $"On {state.Branch}") : ("Current branch", state.Branch);
            var tip = isCut && state.Open != ToolbarList.Branches ? state.Branch : null;
            // Others can't be chosen before it has ended.
            var area = state.Rebased == null ? new HotArea(branch, Pressing(actions.OpenBranches), actions.ShowBranchMenu, Tip: tip) : new HotArea(Rectangle.Empty);
            DrawList(canvas, branch, state.IsDetached && state.Rebased == null ? Icons.Commit : Icons.Branch, state.Rebased == null ? lines : ("Rebasing branch", state.Rebased), state.Open == ToolbarList.Branches, area);
            opened = state.Open == ToolbarList.Branches ? branch : opened;
            if (state.Sync != null)
            {
                opened = DrawSync(canvas, branch with { X = branch.Right }, state.Sync, state.Open == ToolbarList.Sync, actions.OpenSync) ?? opened;
            }
        }

        canvas.Fill(bar with { Y = bar.Bottom - line, Height = line }, palette.IsDark ? palette.ToolbarLine : palette.Toolbar);
        if (!opened.IsEmpty)
        {
            canvas.Fill(opened with { Y = bar.Bottom - line, Height = line }, state.Open == ToolbarList.Repositories ? palette.Line : palette.Background);
        }

        return state.Branch == null ? Rectangle.Empty : branch;
    }

    private static Func<Point, Action<Point>?> Pressing(Action press) => _ =>
    {
        press();
        return null;
    };

    // The buttons fill the bar, so the ring is inside.
    private static void AddStop(Canvas canvas, Rectangle button, Func<Point, Action<Point>?>? press)
    {
        if (press != null && canvas.FocusStop(() => press(default)))
        {
            canvas.RoundBox(Rectangle.Inflate(button, -canvas.Scaled(2), -canvas.Scaled(2)), 4, Palette.TitleBarHover, Palette.White);
        }
    }

    // A button that opens a list below it.
    private static void DrawList(Canvas canvas, Rectangle bounds, PointF[][] icon, (string Description, string Title) lines, bool isOpen, HotArea area)
    {
        var palette = canvas.Palette;
        var isOver = canvas.Area(area);
        if (isOpen || isOver)
        {
            canvas.Fill(bounds, isOpen ? palette.Background : Palette.TitleBarHover);
        }

        AddStop(canvas, bounds, area.Press);
        var usual = isOver ? Palette.White : palette.ToolbarText;
        var (text, secondary) = isOpen ? (palette.Text, palette.SecondaryText) : (usual, palette.ToolbarSecondaryText);
        DrawButton(canvas, bounds, icon, lines, (text, secondary));
        canvas.Icon(isOpen ? Icons.Up : Icons.Down, Rectangle.FromLTRB(bounds.Right - canvas.Scaled(27), bounds.Top, bounds.Right - canvas.Scaled(11), bounds.Bottom), text);
        canvas.Fill(new Rectangle(bounds.Right - canvas.Scaled(1), bounds.Y, canvas.Scaled(1), bounds.Height), palette.ToolbarLine);
    }

    // Returns the arrow when its list is open.
    private static Rectangle? DrawSync(Canvas canvas, Rectangle bounds, SyncButton sync, bool isOpen, Action openList)
    {
        var palette = canvas.Palette;
        var line = canvas.Scaled(1);
        var hasArrow = sync.HasMore;
        var main = hasArrow ? bounds with { Width = bounds.Width - canvas.Scaled(ArrowWidth) } : bounds;
        var room = main.Width - canvas.Scaled(TextLeft + 11);
        var isCut = canvas.Fonts.Bold.Measure(sync.Title) > room || canvas.Fonts.Small.Measure(sync.Text) > room;
        var isOverMain = canvas.Area(new HotArea(main, sync.Run == null ? null : Pressing(sync.Run), Tip: isCut ? $"{sync.Title}\n{sync.Text}" : null));
        if (isOverMain)
        {
            canvas.Fill(main, Faded(Palette.TitleBarHover));
        }

        AddStop(canvas, main, sync.Run == null ? null : Pressing(sync.Run));
        if (sync.Share is { } share)
        {
            canvas.Fill(main with { Width = (int)(main.Width * share) }, Faded(isOverMain ? Palette.Dark.Selected : Palette.TitleBarHover));
        }

        // What can't be pressed is seen through.
        var (color, quiet) = (Faded(isOverMain ? Palette.White : palette.ToolbarText), Faded(palette.ToolbarSecondaryText));
        var icon = sync.Share == null ? sync.Icon : Icons.Turning;
        canvas.Icon(icon, new Rectangle(main.X + canvas.Scaled(Padding), main.Y, canvas.Scaled(Icons.Side), main.Height), color);
        var right = main.Right - canvas.Scaled(11);
        right -= DrawBadge(canvas, right, bounds, sync.Ahead, sync.Behind);
        // The other way round than in the buttons beside it.
        var text = Rectangle.FromLTRB(main.X + canvas.Scaled(TextLeft), main.Y + canvas.Scaled(10), right, main.Y + canvas.Scaled(26));
        canvas.Fonts.Bold.Draw(canvas.Dc, sync.Title, text, color, DRAW_TEXT_FORMAT.DT_LEFT);
        canvas.Fonts.Small.Draw(canvas.Dc, sync.Text, text with { Y = text.Bottom - canvas.Scaled(1), Width = right - text.X }, quiet, DRAW_TEXT_FORMAT.DT_LEFT);
        canvas.Fill(new Rectangle(main.Right - line, bounds.Y, line, bounds.Height), palette.ToolbarLine);
        if (!hasArrow)
        {
            return null;
        }

        var arrow = Rectangle.FromLTRB(main.Right, bounds.Top, bounds.Right, bounds.Bottom);
        var isOver = canvas.Area(new HotArea(arrow, Pressing(openList)));
        if (isOpen || isOver)
        {
            canvas.Fill(arrow, isOpen ? palette.Background : Palette.TitleBarHover);
        }

        AddStop(canvas, arrow, Pressing(openList));
        canvas.Icon(isOpen ? Icons.Up : Icons.Down, arrow, isOpen ? palette.Text : palette.ToolbarText);
        canvas.Fill(new Rectangle(arrow.Right - line, bounds.Y, line, bounds.Height), palette.ToolbarLine);
        return isOpen ? arrow : null;

        uint Faded(uint front) => sync.Run != null ? front : Strokes.Mix(palette.Toolbar, front, 153);
    }

    // Returns how much room it took.
    private static int DrawBadge(Canvas canvas, int right, Rectangle bar, int ahead, int behind)
    {
        var parts = new[] { (Count: ahead, Icon: Icons.ArrowUp), (Count: behind, Icon: Icons.ArrowDown) }.Where(p => p.Count > 0).ToList();
        if (parts.Count == 0)
        {
            return 0;
        }

        var font = canvas.Fonts.Count;
        var icon = canvas.Scaled(10);
        var width = parts.Sum(p => font.Measure($"{p.Count}") + canvas.Scaled(3) + icon) + ((parts.Count - 1) * canvas.Scaled(5)) + canvas.Scaled(12);
        var badge = new Rectangle(right - width, bar.Y + ((bar.Height - canvas.Scaled(BadgeHeight)) / 2), width, canvas.Scaled(BadgeHeight));
        canvas.RoundBox(badge, BadgeHeight / 2f, canvas.Palette.ToolbarBadge, canvas.Palette.ToolbarBadge);
        var x = badge.X + canvas.Scaled(6);
        foreach (var (count, arrow) in parts)
        {
            var number = badge with { X = x, Width = font.Measure($"{count}") + 1 };
            font.Draw(canvas.Dc, $"{count}", number, canvas.Palette.ToolbarText, DRAW_TEXT_FORMAT.DT_LEFT);
            canvas.Icon(arrow, badge with { X = number.Right - 1 + canvas.Scaled(3), Width = icon }, canvas.Palette.ToolbarText, 10);
            x = number.Right - 1 + canvas.Scaled(3 + 5) + icon;
        }

        return width + canvas.Scaled(5);
    }

    private static void DrawButton(Canvas canvas, Rectangle bounds, PointF[][] icon, (string Description, string Title) lines, (uint Text, uint Secondary) colors)
    {
        canvas.Icon(icon, new Rectangle(bounds.X + canvas.Scaled(Padding), bounds.Y, canvas.Scaled(Icons.Side), bounds.Height), colors.Text);
        var text = Rectangle.FromLTRB(bounds.X + canvas.Scaled(TextLeft), bounds.Y + canvas.Scaled(10), bounds.Right - canvas.Scaled(TextLeft), bounds.Y + canvas.Scaled(24));
        canvas.Fonts.Small.Draw(canvas.Dc, lines.Description, text, colors.Secondary, DRAW_TEXT_FORMAT.DT_LEFT);
        canvas.Fonts.Bold.Draw(canvas.Dc, lines.Title, text with { Y = text.Bottom, Height = canvas.Scaled(16) }, colors.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }
}