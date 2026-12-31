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
}

// The stashes between the files and the commit message. The open one takes the place of the diff.
internal sealed partial class ChangesView
{
    private const int MaxStashRows = 6;
    private const int StashTitleHeight = 34;
    private const int StashMetaHeight = 22;

    private readonly RowList _stashRows = new();
    private readonly CommittedFiles _stashed = new(new CommittedActions(actions.ReadStashDiff, () => { }, actions.ShowStashFileMenu, actions.Redraw, actions.RedrawDiff), "No files in stash");
    private Stash? _stash;
    private Rectangle _stashArea;
    private bool _showsOthers;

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
        _showsOthers |= stash != null && !IsOwn(stash);
        _hasFocus = true;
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

    // Null is the row that shows and hides those of other branches.
    private List<Stash?> StashRows()
    {
        var all = actions.Stashes.All();
        var others = all.Where(s => !IsOwn(s)).ToList();
        return [.. all.Where(IsOwn), .. others.Count > 0 ? [null] : Array.Empty<Stash?>(), .. _showsOthers ? others : []];
    }

    private int HeightOfStashes(Canvas canvas) => _status == null ? 0 : Math.Min(StashRows().Count, MaxStashRows) * canvas.Scaled(RowHeight);

    private void DrawStashes(Canvas canvas, Rectangle area)
    {
        _stashArea = area;
        if (area.Height == 0)
        {
            return;
        }

        var (rows, palette, line) = (StashRows(), canvas.Palette, canvas.Scaled(1));
        _stashRows.Layout(rows.Count, canvas.Scaled(RowHeight), area.Height);
        canvas.Clip = area;
        canvas.Fill(area, palette.Header);
        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, area.Left, area.Top, area.Right, area.Bottom);
        var (first, last) = _stashRows.Visible;
        for (var i = first; i <= last; i++)
        {
            var row = new Rectangle(area.X, area.Y + _stashRows.Top(i), area.Width, _stashRows.RowHeight);
            if (rows[i] is { } stash)
            {
                DrawStashRow(canvas, stash, row);
            }
            else
            {
                DrawOthers(canvas, actions.Stashes.All().Count(s => !IsOwn(s)), row);
            }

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
        if (isOpen || isOver || isFocused)
        {
            canvas.Fill(Rectangle.Intersect(row, _stashArea), isOpen ? palette.Selected : palette.Hover);
        }

        DrawEdge(canvas, row, isFocused);
        var side = canvas.Scaled(Icons.Side);
        var icon = new Rectangle(row.X + canvas.Scaled(Padding), row.Y, side, row.Height);
        canvas.Icon(Icons.Stash, icon, palette.Text);
        var arrow = new Rectangle(row.Right - canvas.Scaled(Padding) - side, row.Y, side, row.Height);
        canvas.Icon(Icons.Closed, arrow, palette.SecondaryText, 14);
        var about = IsOwn(stash) ? Ago.Text(stash.At, DateTimeOffset.Now) : stash.Branch ?? "No branch";
        var width = Math.Min(canvas.Fonts.Small.Measure(about) + 1, row.Width / 2);
        var right = arrow.Left - canvas.Scaled(5);
        canvas.Fonts.Small.Draw(canvas.Dc, about, Rectangle.FromLTRB(right - width, row.Top, right, row.Bottom), palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        canvas.Fonts.Text.Draw(canvas.Dc, TitleOf(stash), Rectangle.FromLTRB(icon.Right + canvas.Scaled(5), row.Top, right - width - canvas.Scaled(5), row.Bottom), palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);

        void Toggle() => OpenStash(stash.Commit == OpenedStash?.Commit ? null : stash);
    }

    private void DrawOthers(Canvas canvas, int count, Rectangle row)
    {
        var palette = canvas.Palette;
        var isFocused = canvas.FocusStop(Toggle);
        var isOver = canvas.Area(Rectangle.Intersect(row, _stashArea), Toggle);
        if (isOver || isFocused)
        {
            canvas.Fill(Rectangle.Intersect(row, _stashArea), palette.Hover);
        }

        DrawEdge(canvas, row, isFocused);
        var icon = new Rectangle(row.X + canvas.Scaled(Padding), row.Y, canvas.Scaled(Icons.Side), row.Height);
        canvas.Icon(_showsOthers ? Icons.Open : Icons.Closed, icon, palette.SecondaryText, 14);
        canvas.Fonts.Text.Draw(canvas.Dc, count == 1 ? "1 stash on another branch" : $"{count} stashes on other branches", Rectangle.FromLTRB(icon.Right + canvas.Scaled(5), row.Top, row.Right - canvas.Scaled(Padding), row.Bottom), palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);

        void Toggle()
        {
            _showsOthers = !_showsOthers;
            actions.Redraw();
        }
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
        var (palette, padding) = (canvas.Palette, canvas.Scaled(Padding));
        var title = Rectangle.Inflate(area with { Height = canvas.Scaled(StashTitleHeight) }, -padding, 0);
        var right = Button("Close", canvas.Scaled(60), title.Right, palette.Secondary, () => OpenStash(null), null);
        right = Button("Discard", canvas.Scaled(70), right - (padding / 2), palette.Destructive, () => actions.Stashes.Drop(stash), "Delete the stash with its changes");
        right = Button("Apply", canvas.Scaled(60), right - (padding / 2), palette.Secondary, () => actions.Stashes.Restore(stash, true), "Copy the changes to the working directory, keeping the stash");
        right = Button("Restore", canvas.Scaled(70), right - (padding / 2), palette.Primary, () => actions.Stashes.Restore(stash, false), "Move the changes to the working directory and delete the stash");

        var side = canvas.Scaled(Icons.Side);
        var name = title with { Width = Math.Min(canvas.Fonts.Heading.Measure(TitleOf(stash)) + 1, right - title.X - side - (2 * padding)) };
        canvas.Fonts.Heading.Draw(canvas.Dc, TitleOf(stash), name, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var pencil = new Rectangle(name.Right + canvas.Scaled(5), title.Y, side, title.Height);
        canvas.Icon(Icons.Pencil, pencil, canvas.Area(new HotArea(pencil, _ =>
        {
            actions.Stashes.Rename(stash);
            return null;
        }, Tip: "Rename stash")) ? palette.Text : palette.SecondaryText, 14);

        var meta = title with { Y = title.Bottom, Height = canvas.Scaled(StashMetaHeight) };
        canvas.Fonts.Small.Draw(canvas.Dc, $"{(stash.Branch == null ? "On no branch" : $"On {stash.Branch}")} • {Ago.Text(stash.At, DateTimeOffset.Now)}", meta, palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        _stashed.Draw(canvas, Rectangle.FromLTRB(area.Left, meta.Bottom, area.Right, area.Bottom), _hasFocus);

        // Returns where it begins.
        int Button(string text, int width, int end, ButtonColors colors, Action click, string? tip)
        {
            var bounds = new Rectangle(end - width, title.Y + canvas.Scaled(7), width, canvas.Scaled(25));
            canvas.FocusStop(bounds, click);
            canvas.Button(bounds, text, colors, click, tip: tip);
            return bounds.Left;
        }
    }

    // While one is open. The files behind it must not be ticked or discarded unseen.
    private bool StashKey(int key)
    {
        switch (key)
        {
            case Keyboard.Up or Keyboard.Down:
                _hasFocus = true;
                _stashed.Move(key == Keyboard.Down ? 1 : -1);
                return true;
            case Keyboard.Escape:
                OpenStash(null);
                return true;
            default:
                return false;
        }
    }
}