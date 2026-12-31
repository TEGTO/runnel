using Runnel.Diff;
using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Changes;

internal sealed record CommittedActions(DiffActions Diff, Action<ChangedFile, CommitChanges, bool> ReadDiff, Action<ChangedFile, Point> ShowMenu, Action Redraw)
{
    // In the editor.
    public Action<ChangedFile> Open { get; init; } = _ => { };

    // Of the list, at 96 dpi.
    public Func<int> Width { get; init; } = () => CommittedFiles.UsualWidth;

    public Action<int> Resize { get; init; } = _ => { };

    // Null when it isn't there any more.
    public Func<ChangedFile, Action?> Explore { get; init; } = _ => null;
}

// The files of a commit or a stash, with the changes of the selected one beside them. Sizes are for 96 dpi.
internal sealed class CommittedFiles(CommittedActions actions, string emptyText)
{
    public const int UsualWidth = 250;
    private const int LeastWidth = 100;
    private const int LeastDiff = 150;
    private const int RowHeight = 29;
    private const int HeaderHeight = 30;
    private const int Padding = 10;

    private readonly Clicks _clicks = new();
    private readonly Clicks _dividerClicks = new();
    private Rectangle _list;
    private bool _hasFocus;
    private int _index = -1;

    // Called when a file was clicked.
    public Action? Chosen { get; set; }

    public RowList Rows { get; } = new();

    public DiffView Diff { get; } = new(actions.Diff) { HasTicks = false };

    // Null while they are being read.
    public CommitChanges? Changes { get; private set; }

    public ChangedFile? Selected => Changes != null && _index >= 0 && _index < Changes.Files.Count ? Changes.Files[_index] : null;

    public Point? SelectedPlace => Rows.PlaceOf(_index, _list);

    public Rectangle DiffArea { get; private set; }

    // The same file stays selected, if it is among them.
    public void Show(CommitChanges? changes)
    {
        var path = Selected?.Path;
        Changes = changes;
        _index = changes == null ? -1 : Math.Max(0, changes.Files.ToList().FindIndex(f => f.Path == path));
        ReadDiff();
    }

    // Returns whether it was the one that is selected.
    public bool Show(DiffRead read)
    {
        if (read.File != Selected || read.To != Changes!.SidesOf(read.File).To)
        {
            return false;
        }

        Diff.Replace(read.Diff);
        return true;
    }

    // Returns whether the key moves anything.
    public bool Move(int key)
    {
        if (Rows.Step(key, _index, Changes?.Files.Count ?? 0) is not { } next)
        {
            return false;
        }

        _index = next;
        Rows.Reveal(_index);
        ReadDiff();
        return true;
    }

    // Null when it is outside.
    public RowList? ListAt(Point at)
    {
        if (_list.Contains(at))
        {
            return Rows;
        }

        return DiffArea.Contains(at) ? Diff.Rows : null;
    }

    public Rectangle ListArea => _list;

    public void Hide() => (_list, DiffArea) = (default, default);

    // For a frame in which nothing else has changed.
    public void DrawDiff(Canvas canvas, bool isScrolled) => Diff.Draw(canvas, DiffArea, isScrolled);

    public void DrawList(Canvas canvas)
    {
        canvas.Fill(_list, canvas.Palette.Background);
        DrawRows(canvas, Changes!.Files, _hasFocus);
    }

    // HasFocus is for the list.
    public void Draw(Canvas canvas, Rectangle area, bool hasFocus)
    {
        var (palette, line) = (canvas.Palette, canvas.Scaled(1));
        Hide();
        _hasFocus = hasFocus;
        if (Changes is { Files.Count: 0 })
        {
            canvas.Fonts.Text.Draw(canvas.Dc, emptyText, area, palette.SecondaryText, DRAW_TEXT_FORMAT.DT_CENTER);
            canvas.Fill(area with { Height = line }, palette.Line);
            return;
        }

        var width = Limited(actions.Width());
        canvas.Fill(area with { Height = line }, palette.Line);
        _list = Rectangle.FromLTRB(area.Left, area.Top + line, area.Left + canvas.Scaled(width) - line, area.Bottom);
        canvas.Fill(new Rectangle(_list.Right, _list.Y, line, _list.Height), palette.Line);
        if (Changes == null)
        {
            return;
        }

        var header = _list with { Height = canvas.Scaled(HeaderHeight) };
        canvas.Fill(header, palette.Header);
        canvas.Fill(new Rectangle(area.X, header.Bottom - line, area.Width, line), palette.Line);
        var count = Changes.Files.Count == 1 ? "1 changed file" : $"{Changes.Files.Count} changed files";
        canvas.Fonts.Text.Draw(canvas.Dc, count, Rectangle.Inflate(header, -canvas.Scaled(Padding), 0), palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        _list = Rectangle.FromLTRB(_list.Left, header.Bottom, _list.Right, area.Bottom);
        DrawRows(canvas, Changes.Files, hasFocus);
        if (Selected is { } file)
        {
            var fileHeader = Rectangle.FromLTRB(_list.Right + line, header.Top, area.Right, header.Bottom);
            ChangesView.DrawFileHeader(canvas, file, fileHeader, Diff);
            DiffArea = Rectangle.FromLTRB(fileHeader.Left, ChangesView.DrawNotices(canvas, fileHeader, Diff.Diff), area.Right, area.Bottom);
            Diff.Explore = actions.Explore(file);
            Diff.Draw(canvas, DiffArea);
            Diff.AddAreas(canvas, DiffArea);
        }

        _ = canvas.Area(new HotArea(new Rectangle(_list.Right - canvas.Scaled(3), area.Y, canvas.Scaled(6), area.Height), from =>
        {
            if (_dividerClicks.Add(from) == 2)
            {
                actions.Resize(UsualWidth);
                return null;
            }

            return to => actions.Resize(Limited(width + (int)canvas.Unscaled(to.X - from.X)));
        }, IsDivider: true));

        int Limited(int wanted) => Math.Clamp(wanted, LeastWidth, Math.Max(LeastWidth, (int)canvas.Unscaled(area.Width) - LeastDiff));
    }

    private void DrawRows(Canvas canvas, IReadOnlyList<ChangedFile> files, bool hasFocus)
    {
        var (palette, line) = (canvas.Palette, canvas.Scaled(1));
        Rows.Layout(files.Count, canvas.Scaled(RowHeight), _list.Height);
        var (first, last) = Rows.Visible;
        canvas.Clip = _list;
        for (var i = first; i <= last; i++)
        {
            var (index, file) = (i, files[i]);
            var row = RowOf(i);
            var seen = Rectangle.Intersect(row, _list);
            var isOver = canvas.Area(new HotArea(seen, at =>
            {
                Choose(index);
                if (_clicks.Add(at) == 2)
                {
                    actions.Open(file);
                }

                return null;
            }, at =>
            {
                Choose(index);
                actions.Redraw();
                actions.ShowMenu(file, at);
            }, Tip: file.Path.Replace('/', '\\')));
            var isLit = i == _index && hasFocus;
            if (i == _index || isOver)
            {
                var chosen = isLit ? Palette.Accent : palette.Selected;
                canvas.Frame.Fill(seen, i == _index && (isLit || !isOver) ? chosen : palette.Hover);
            }

            canvas.Frame.Fill(Rectangle.Intersect(new Rectangle(row.X, row.Bottom - line, row.Width, line), _list), palette.Line);
            var side = canvas.Scaled(Icons.Side);
            var (icon, color) = ChangesView.MarkOf(palette, file.Kind);
            canvas.Icon(icon, new Rectangle(row.Right - canvas.Scaled(Padding) - side, row.Y, side, row.Height), isLit ? Palette.White : color);
        }

        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, _list.Left, _list.Top, _list.Right, _list.Bottom);
        for (var i = first; i <= last; i++)
        {
            var row = RowOf(i);
            ChangesView.DrawPath(canvas, files[i], Rectangle.FromLTRB(row.Left + canvas.Scaled(Padding), row.Top, row.Right - canvas.Scaled((2 * Padding) + Icons.Side), row.Bottom), i == _index && hasFocus ? (Palette.White, Palette.White) : (palette.Text, palette.SecondaryText));
        }

        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        canvas.Clip = null;
        canvas.ScrollBar(Rows, _list, actions.Redraw);

        Rectangle RowOf(int row) => new(_list.X, _list.Y + Rows.Top(row), _list.Width, Rows.RowHeight);
    }

    private void Choose(int index)
    {
        Chosen?.Invoke();
        if (index != _index)
        {
            _index = index;
            ReadDiff();
        }
    }

    private void ReadDiff()
    {
        Diff.Read = null;
        if (Selected is { } file)
        {
            Diff.Wait();
            var changes = Changes!;
            Diff.Read = () => actions.ReadDiff(file, changes, Diff.IsForced);
            Diff.Read();
        }
        else
        {
            Diff.Replace(null);
            Diff.Rows.ScrollTo(0);
        }
    }
}