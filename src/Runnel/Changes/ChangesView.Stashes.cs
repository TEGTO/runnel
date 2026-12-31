using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Changes;

// What the window does with a stash.
internal sealed record StashActions
{
    public Func<IReadOnlyList<Stash>> All { get; init; } = () => [];

    public Action<Stash> Read { get; init; } = _ => { };

    // Brings the changes back, and keeps the stash or not.
    public Action<Stash, bool> Restore { get; init; } = (_, _) => { };

    public Action<Stash> Rename { get; init; } = _ => { };

    public Action<Stash> Drop { get; init; } = _ => { };

    public Action<Stash, Point> ShowMenu { get; init; } = (_, _) => { };

    // What the button does that brings the changes back, and the list to choose it from.
    public Func<bool> Keeps { get; init; } = () => false;

    public Action<Rectangle> ChooseKeeps { get; init; } = _ => { };
}

// The stashes between the files and the commit message. The open one takes the place of the diff.
internal sealed partial class ChangesView
{
    private const int MaxStashRows = 6;
    private const int StashHeaderHeight = 143;
    private const int StashSide = 20;
    private const int StashArrowWidth = 23;

    private readonly RowList _stashRows = new();
    private readonly CommittedFiles _stashed = new(new CommittedActions(actions.Diff, actions.ReadStashDiff, actions.ShowStashFileMenu, actions.Redraw) { Open = actions.Open, Explore = actions.Explore, Width = actions.FilesWidth, Resize = actions.ResizeFiles }, "No files in stash");
    private Stash? _stash;
    private Rectangle _stashArea;
    // The keyboard is in its files, not on its row.
    private bool _isInStash;

    // The open one, as long as it exists.
    public Stash? OpenedStash => _stash == null ? null : actions.Stashes.All().FirstOrDefault(s => s.Commit == _stash.Commit);

    public CommittedFiles Stashed => _stashed;

    // Where the last frame had their rows.
    public Rectangle StashArea => _stashArea;

    public IReadOnlyList<Stash> OwnStashes => [.. actions.Stashes.All().Where(IsOwn)];

    public void OpenStash(Stash? stash)
    {
        if (stash?.Commit != _stash?.Commit)
        {
            _stashed.Show(null as CommitChanges);
            if (stash != null)
            {
                actions.Stashes.Read(stash);
            }
        }

        _stash = stash;
        (_hasFocus, _isInStash) = (true, false);
        actions.Redraw();
    }

    public void Show(StashRead read)
    {
        if (read.Commit == _stash?.Commit)
        {
            _stashed.Show(read.Changes);
        }
    }

    public static string TitleOf(Stash stash) => stash.Name ?? "Stashed changes";

    private bool IsOwn(Stash stash) => stash.Branch == _status?.Branch;

    private int HeightOfStashes(Canvas canvas) => _status == null ? 0 : Math.Min(OwnStashes.Count, MaxStashRows) * canvas.Scaled(RowHeight);

    private void DrawStashes(Canvas canvas, Rectangle area)
    {
        _stashArea = area;
        if (area.Height == 0)
        {
            return;
        }

        var (rows, palette, line) = (OwnStashes, canvas.Palette, canvas.Scaled(1));
        _stashRows.Layout(rows.Count, canvas.Scaled(RowHeight), area.Height);
        canvas.Clip = area;
        canvas.Fill(area, palette.Header);
        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, area.Left, area.Top, area.Right, area.Bottom);
        var (first, last) = _stashRows.Visible;
        for (var i = first; i <= last; i++)
        {
            var row = new Rectangle(area.X, area.Y + _stashRows.Top(i), area.Width, _stashRows.RowHeight);
            DrawStashRow(canvas, rows[i], row);
            canvas.Fill(Rectangle.Intersect(row with { Height = line }, area), palette.Line);
        }

        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        canvas.Clip = null;
        canvas.ScrollBar(_stashRows, area, actions.Redraw);
    }

    private void DrawStashRow(Canvas canvas, Stash stash, Rectangle row)
    {
        var palette = canvas.Palette;
        var isOpen = stash.Commit == OpenedStash?.Commit;
        var isFocused = canvas.FocusStop(Toggle);
        var isOver = canvas.Area(new HotArea(Rectangle.Intersect(row, _stashArea), _ =>
        {
            Toggle();
            return null;
        }, at => actions.Stashes.ShowMenu(stash, at), Tip: $"{TitleOf(stash)}\nOn {stash.Branch ?? "no branch"}, {stash.At.LocalDateTime:yyyy-MM-dd HH:mm}"));
        var isLit = isOpen && _hasFocus && !_isInStash;
        if (isOpen || isOver || isFocused)
        {
            canvas.Fill(Rectangle.Intersect(row, _stashArea), RowColor(palette, isOpen, isLit));
        }

        DrawEdge(canvas, row, isFocused);
        var side = canvas.Scaled(Icons.Side);
        var icon = new Rectangle(row.X + canvas.Scaled(Padding), row.Y, side, row.Height);
        canvas.Icon(Icons.Stash, icon, isLit ? Palette.White : palette.Notice.Icon);
        var arrow = new Rectangle(row.Right - canvas.Scaled(Padding) - side, row.Y, side, row.Height);
        canvas.Icon(Icons.Next, arrow, isLit ? Palette.White : palette.Text);
        var text = Rectangle.FromLTRB(icon.Right + canvas.Scaled(6), row.Top, arrow.Left - canvas.Scaled(5), row.Bottom);
        if (OwnStashes.Count > 1)
        {
            // Those without a name could not be told apart.
            var time = Ago.Text(stash.At, DateTimeOffset.Now);
            var width = canvas.Fonts.Small.Measure(time) + 1;
            canvas.Fonts.Small.Draw(canvas.Dc, time, text with { X = text.Right - width, Width = width }, isLit ? Palette.White : palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
            text.Width -= width + canvas.Scaled(5);
        }

        canvas.Fonts.Text.Draw(canvas.Dc, TitleOf(stash), text, isLit ? Palette.White : palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);

        void Toggle() => OpenStash(stash.Commit == OpenedStash?.Commit ? null : stash);
    }

    // Shows which row has the keyboard.
    private void DrawEdge(Canvas canvas, Rectangle row, bool isFocused)
    {
        if (isFocused)
        {
            canvas.Fill(Rectangle.Intersect(row with { Width = canvas.Scaled(3) }, _stashArea), Palette.Accent);
        }
    }

    private void DrawStash(Canvas canvas, Stash stash, Rectangle area)
    {
        var (palette, side, gap) = (canvas.Palette, canvas.Scaled(StashSide), canvas.Scaled(Padding));
        var title = new Rectangle(area.X + side, area.Y + canvas.Scaled(30), area.Width - (2 * side), canvas.Scaled(38));
        var name = title with { Width = Math.Min(canvas.Fonts.Large.Measure(TitleOf(stash)) + 1, title.Width - canvas.Scaled(36)) };
        canvas.Fonts.Large.Draw(canvas.Dc, TitleOf(stash), name, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var pencil = new Rectangle(name.Right + gap, title.Y + canvas.Scaled(5), canvas.Scaled(26), canvas.Scaled(28));
        canvas.FocusStop(pencil, () => actions.Stashes.Rename(stash));
        canvas.Icon(Icons.Pencil, pencil, canvas.Area(new HotArea(pencil, _ =>
        {
            actions.Stashes.Rename(stash);
            return null;
        }, Tip: "Rename stash")) ? palette.Text : palette.SecondaryText);

        var row = title with { Y = title.Bottom + side, Height = canvas.Scaled(25) };
        var close = row with { Width = canvas.Scaled(69) };
        Button(close, "Close", palette.Secondary, () => OpenStash(null), Icons.Cross, null);
        var restore = row with { X = close.Right + gap, Width = canvas.Fonts.Text.Measure(actions.Stashes.Keeps() ? "Apply Changes" : "Restore Changes") + canvas.Scaled(Icons.Side + 18 + StashArrowWidth) };
        DrawRestore(canvas, stash, restore);
        Button(row with { X = restore.Right + gap, Width = canvas.Scaled(79) }, "Discard", palette.Destructive, () => actions.Stashes.Drop(stash), Icons.Trash, "Delete the stash with its changes");
        _stashed.Draw(canvas, Rectangle.FromLTRB(area.Left, area.Top + canvas.Scaled(StashHeaderHeight), area.Right, area.Bottom), _hasFocus && _isInStash);

        void Button(Rectangle bounds, string text, ButtonColors colors, Action click, PointF[][] icon, string? tip)
        {
            canvas.FocusStop(bounds, click);
            canvas.Button(bounds, text, colors, click, icon, isIconFirst: true, tip: tip);
        }
    }

    // One button of two parts: what it does, and an arrow to choose that.
    private void DrawRestore(Canvas canvas, Stash stash, Rectangle bounds)
    {
        var isKept = actions.Stashes.Keeps();
        var colors = canvas.Palette.Primary;
        var main = bounds with { Width = bounds.Width - canvas.Scaled(StashArrowWidth) };
        var arrow = Rectangle.FromLTRB(main.Right, bounds.Top, bounds.Right, bounds.Bottom);
        canvas.FocusStop(bounds, () => actions.Stashes.Restore(stash, isKept));
        var isOver = canvas.Area(main, () => actions.Stashes.Restore(stash, isKept));
        canvas.FocusStop(arrow, () => actions.Stashes.ChooseKeeps(bounds));
        var isOverArrow = canvas.Area(arrow, () => actions.Stashes.ChooseKeeps(bounds));
        canvas.RoundBox(bounds, 6, colors.Background, colors.Border);
        if (isOver || isOverArrow)
        {
            var (part, seam) = isOver ? (main, main.Right - canvas.Scaled(6)) : (arrow, arrow.X);
            canvas.RoundBox(part, 6, colors.Hover, colors.Hover);
            canvas.Fill(new Rectangle(seam, bounds.Y, canvas.Scaled(6), bounds.Height), colors.Hover);
        }

        var icon = main with { X = main.X + canvas.Scaled(7), Width = canvas.Scaled(Icons.Side) };
        canvas.Icon(Icons.Restore, icon, colors.Text);
        canvas.Icon(Icons.Down, arrow with { X = arrow.X - canvas.Scaled(1) }, colors.Text, 14);
        canvas.Fonts.Text.Draw(canvas.Dc, isKept ? "Apply Changes" : "Restore Changes", Rectangle.FromLTRB(icon.Right + canvas.Scaled(4), main.Top, main.Right, main.Bottom), colors.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    // While one is open. The files behind it must not be ticked or discarded unseen.
    private bool StashKey(int key)
    {
        switch (key)
        {
            case Keyboard.Escape:
                OpenStash(null);
                return true;
            case var _ when _stashed.Move(key):
                (_hasFocus, _isInStash) = (true, true);
                return true;
            default:
                return false;
        }
    }
}