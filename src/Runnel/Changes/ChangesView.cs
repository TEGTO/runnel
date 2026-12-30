using Runnel.Diff;
using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Changes;

// What was on screen, to show again at once when the repository is opened next time.
internal sealed record ChangesState(RepositoryStatus Status, ChangedFile? Selected, FileDiff? Diff);

// The changed files on the left and the changes of the selected one on the right. Sizes are for 96 dpi.
internal sealed class ChangesView(Action<ChangedFile, string?> readDiff, Action redraw, Action redrawDiff)
{
    public const int RowHeight = 29;
    private const int HeaderHeight = 30;
    private const int Padding = 10;

    private RepositoryStatus? _status;
    private Rectangle _list;
    private bool _hasFocus;

    // Where the last frame had the diff.
    public Rectangle DiffArea { get; private set; }

    public RowList Files { get; } = new();

    public DiffView Diff { get; } = new();

    public ChangedFile? Selected { get; private set; }

    public RepositoryStatus? Status
    {
        get => _status;
        set
        {
            _status = value;
            var files = value?.Files ?? [];
            Files.Layout(files.Count, Files.RowHeight, Files.View);
            // The same file as before, if it is still changed. Its diff stays on screen until the new one is there.
            Select(IndexOf(files, Selected?.Path) is >= 0 and var index ? index : 0);
        }
    }

    // Null when there is nothing to come back to.
    public ChangesState? State => _status == null ? null : new ChangesState(_status, Selected, Diff.Diff);

    // Of another repository. Asks for nothing: what is true now is being read already.
    public void Restore(ChangesState? state)
    {
        (_status, Selected, Diff.Diff, _hasFocus) = (state?.Status, state?.Selected, state?.Diff, false);
        DiffArea = default;
        Files.Layout(_status?.Files.Count ?? 0, Files.RowHeight, Files.View);
        Files.ScrollTo(0);
        Diff.Rows.ScrollTo(0);
        if (_status != null)
        {
            Files.Reveal(Math.Max(0, IndexOf(_status.Files, Selected?.Path)));
        }
    }

    public void Show(ChangedFile file, FileDiff diff)
    {
        if (file == Selected)
        {
            Diff.Diff = diff;
        }
    }

    public void Move(int by)
    {
        if (_status is { Files.Count: > 0 } status)
        {
            var row = Math.Clamp(IndexOf(status.Files, Selected?.Path) + by, 0, status.Files.Count - 1);
            _hasFocus = true;
            Select(row);
            Files.Reveal(row);
        }
    }

    // Whether only the diff moved.
    public bool Scroll(Point at, int rows)
    {
        var isDiff = !_list.Contains(at);
        var list = isDiff ? Diff.Rows : Files;
        list.ScrollTo(list.Y + (rows * list.RowHeight));
        return isDiff;
    }

    public void ScrollDiff(double y) => Diff.Rows.ScrollTo(y);

    // For a frame in which nothing else has changed.
    public void DrawDiff(Canvas canvas)
    {
        canvas.Frame.Fill(DiffArea, canvas.Palette.Background);
        Diff.Draw(canvas, DiffArea);
    }

    public void Draw(Canvas canvas, Rectangle area, int sidebarWidth)
    {
        var palette = canvas.Palette;
        var line = canvas.Scaled(1);
        var side = area with { Width = canvas.Scaled(sidebarWidth) - line };
        var tabs = side with { Height = canvas.Scaled(RowHeight) };
        var header = tabs with { Y = tabs.Bottom };
        _list = Rectangle.FromLTRB(side.Left, header.Bottom, side.Right, side.Bottom);
        DiffArea = Rectangle.FromLTRB(side.Right + line, area.Top + canvas.Scaled(HeaderHeight), area.Right, area.Bottom);
        DrawTabs(canvas, tabs);
        DrawHeader(canvas, header);
        canvas.Fill(new Rectangle(side.Right, area.Top, line, area.Height), palette.Line);
        if (_status == null)
        {
            DiffArea = default;
            return;
        }

        DrawFiles(canvas, _status.Files);
        if (Selected == null)
        {
            DrawNoChanges(canvas, Rectangle.FromLTRB(DiffArea.Left, area.Top, area.Right, area.Bottom));
            DiffArea = default;
            return;
        }

        DrawFileHeader(canvas, Selected, Rectangle.FromLTRB(DiffArea.Left, area.Top, area.Right, DiffArea.Top));
        Diff.Draw(canvas, DiffArea);
        // Also without a diff: it may arrive later, and then only the diff is drawn.
        canvas.ScrollTrack(Diff.Rows, DiffArea, redrawDiff);
    }

    private void DrawTabs(Canvas canvas, Rectangle tabs)
    {
        var palette = canvas.Palette;
        var text = canvas.Fonts.Text;
        var line = canvas.Scaled(1);
        var changes = tabs with { Width = tabs.Width / 2 };
        var history = Rectangle.FromLTRB(changes.Right, tabs.Top, tabs.Right, tabs.Bottom);
        const string Changes = "Changes";
        var count = _status is { Files.Count: > 0 } status ? $"{status.Files.Count}" : null;
        var countWidth = count == null ? 0 : canvas.Fonts.Count.Measure(count) + canvas.Scaled(Padding);
        var gap = count == null ? 0 : canvas.Scaled(5);
        var left = changes.X + ((changes.Width - text.Measure(Changes) - gap - countWidth) / 2);
        text.Draw(canvas.Dc, Changes, changes with { X = left }, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        if (count != null)
        {
            var badge = new Rectangle(left + text.Measure(Changes) + gap, changes.Y + ((changes.Height - canvas.Scaled(13)) / 2), countWidth, canvas.Scaled(13));
            canvas.RoundBox(badge, 6.5f, palette.CountBadge, palette.CountBadge);
            canvas.Fonts.Count.Draw(canvas.Dc, count, badge, palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
        }

        // Comes with M5.
        text.Draw(canvas.Dc, "History", history, palette.SecondaryText, DRAW_TEXT_FORMAT.DT_CENTER);
        canvas.Fill(new Rectangle(changes.Right - line, tabs.Y, line, tabs.Height), palette.Line);
        canvas.Fill(new Rectangle(tabs.X, tabs.Bottom - line, tabs.Width, line), palette.Line);
        canvas.Fill(Rectangle.FromLTRB(changes.Left, changes.Bottom - canvas.Scaled(3), changes.Right - line, changes.Bottom), Palette.Accent);
    }

    private void DrawHeader(Canvas canvas, Rectangle header)
    {
        var line = canvas.Scaled(1);
        canvas.Fill(header, canvas.Palette.Header);
        canvas.Fill(new Rectangle(header.X, header.Bottom - line, header.Width, line), canvas.Palette.Line);
        if (_status != null)
        {
            var count = _status.Files.Count;
            canvas.Fonts.Text.Draw(canvas.Dc, count == 1 ? "1 changed file" : $"{count} changed files", Rectangle.Inflate(header, -canvas.Scaled(Padding), 0), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        }
    }

    private void DrawFiles(Canvas canvas, IReadOnlyList<ChangedFile> files)
    {
        Files.Layout(files.Count, canvas.Scaled(RowHeight), _list.Height);
        // Before the first line of text, so the text isn't written out once per row.
        var (first, last) = Files.Visible;
        canvas.Clip = _list;
        var line = canvas.Scaled(1);
        for (var row = first; row <= last; row++)
        {
            var bounds = RowBounds(row);
            var index = row;
            var seen = Rectangle.Intersect(bounds, _list);
            var isOver = canvas.Area(new HotArea(seen, _ =>
            {
                Click(index);
                return null;
            }, Tip: TipFor(canvas, files[row], PathBounds(canvas, bounds).Width)));
            var isSelected = files[row] == Selected;
            if (isSelected || isOver)
            {
                canvas.Frame.Fill(seen, RowColor(canvas.Palette, isSelected));
            }

            canvas.Frame.Fill(Rectangle.Intersect(new Rectangle(bounds.X, bounds.Bottom - line, bounds.Width, line), _list), canvas.Palette.Line);
            var side = canvas.Scaled(Icons.Side);
            var mark = new Rectangle(bounds.Right - canvas.Scaled(Padding) - side, bounds.Y, side, bounds.Height);
            var (icon, color) = MarkOf(canvas.Palette, files[row].Kind);
            canvas.Icon(icon, mark, isSelected && _hasFocus ? Palette.White : color);
        }

        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, _list.Left, _list.Top, _list.Right, _list.Bottom);
        for (var row = first; row <= last; row++)
        {
            var isLit = files[row] == Selected && _hasFocus;
            var bounds = RowBounds(row);
            DrawPath(canvas, files[row], PathBounds(canvas, bounds),
                isLit ? (Palette.White, Palette.White) : (canvas.Palette.Text, canvas.Palette.SecondaryText));
        }

        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        canvas.Clip = null;
        canvas.ScrollBar(Files, _list, redraw);
    }

    private static Rectangle PathBounds(Canvas canvas, Rectangle row) =>
        Rectangle.FromLTRB(row.Left + canvas.Scaled(Padding), row.Top, row.Right - canvas.Scaled(Padding + Icons.Side + 5), row.Bottom);

    // Only for what is shortened.
    private static string? TipFor(Canvas canvas, ChangedFile file, int width)
    {
        var text = canvas.Fonts.Text;
        var needed = text.Measure(file.Path) + (file.OldPath == null ? 0 : text.Measure(file.OldPath) + canvas.Scaled(Icons.Side + Padding));
        var names = file.OldPath == null ? file.Path : $"{file.OldPath} →\n{file.Path}";
        return needed <= width ? null : names.Replace('/', '\\');
    }

    private uint RowColor(Palette palette, bool isSelected)
    {
        if (!isSelected)
        {
            return palette.Hover;
        }

        return _hasFocus ? Palette.Accent : palette.Selected;
    }

    private Rectangle RowBounds(int row) => new(_list.X, _list.Y + Files.Top(row), _list.Width, Files.RowHeight);

    private static void DrawFileHeader(Canvas canvas, ChangedFile file, Rectangle header)
    {
        var line = canvas.Scaled(1);
        var side = canvas.Scaled(Icons.Side);
        canvas.Fill(header, canvas.Palette.Header);
        canvas.Fill(new Rectangle(header.X, header.Bottom - line, header.Width, line), canvas.Palette.Line);
        var (icon, color) = MarkOf(canvas.Palette, file.Kind);
        canvas.Icon(icon, new Rectangle(header.Right - canvas.Scaled(Padding) - side, header.Y, side, header.Height), color);
        DrawPath(canvas, file, Rectangle.FromLTRB(header.Left + canvas.Scaled(Padding), header.Top, header.Right - canvas.Scaled(Padding + Icons.Side + Padding), header.Bottom), (canvas.Palette.Text, canvas.Palette.SecondaryText));
    }

    // The folder is shortened first, because the name says more.
    private static void DrawPath(Canvas canvas, ChangedFile file, Rectangle bounds, (uint Name, uint Folder) colors)
    {
        var text = canvas.Fonts.Text;
        if (file.OldPath != null)
        {
            var arrow = canvas.Scaled(Icons.Side + Padding);
            var width = Math.Min(text.Measure(file.OldPath), (bounds.Width - arrow) / 2);
            text.Draw(canvas.Dc, file.OldPath, bounds with { Width = width }, colors.Name, DRAW_TEXT_FORMAT.DT_PATH_ELLIPSIS);
            canvas.Icon(Icons.Arrow, new Rectangle(bounds.X + width, bounds.Y, arrow, bounds.Height), colors.Name, 14);
            text.Draw(canvas.Dc, file.Path, Rectangle.FromLTRB(bounds.X + width + arrow, bounds.Top, bounds.Right, bounds.Bottom), colors.Name, DRAW_TEXT_FORMAT.DT_PATH_ELLIPSIS);
            return;
        }

        var slash = file.Path.TrimEnd('/').LastIndexOf('/') + 1;
        var name = file.Path[slash..];
        if (slash > 0)
        {
            var folder = file.Path[..slash].Replace('/', '\\');
            var room = Math.Max(0, bounds.Width - text.Measure(name));
            if (text.Measure(folder) > room)
            {
                // Its last letters go, not the backslash.
                var end = folder.Length - 1;
                while (end > 0 && text.Measure($"{folder[..end]}…\\") > room)
                {
                    end--;
                }

                folder = end == 0 ? string.Empty : $"{folder[..end]}…\\";
            }

            var width = text.Measure(folder);
            text.Draw(canvas.Dc, folder, bounds with { Width = width + 1 }, colors.Folder, DRAW_TEXT_FORMAT.DT_LEFT);
            bounds = Rectangle.FromLTRB(bounds.X + width, bounds.Top, bounds.Right, bounds.Bottom);
        }

        text.Draw(canvas.Dc, name, bounds, colors.Name, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    private static void DrawNoChanges(Canvas canvas, Rectangle area)
    {
        var left = area.X + Math.Max(canvas.Scaled(Padding), (area.Width - canvas.Scaled(600)) / 2);
        var title = Rectangle.FromLTRB(left, area.Top + canvas.Scaled(41), area.Right, area.Top + canvas.Scaled(86));
        canvas.Fonts.Large.Draw(canvas.Dc, "No local changes", title, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        canvas.Fonts.Text.Draw(canvas.Dc, "There are no uncommitted changes in this repository.", title with { Y = title.Bottom, Height = canvas.Scaled(18) }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    private static (PointF[][] Icon, uint Color) MarkOf(Palette palette, ChangeKind kind) => kind switch
    {
        ChangeKind.New => (Icons.New, palette.New),
        ChangeKind.Deleted => (Icons.Deleted, palette.Removed),
        ChangeKind.Renamed => (Icons.Renamed, palette.Renamed),
        ChangeKind.Conflicted => (Icons.Warning, palette.Conflicted),
        ChangeKind.Modified or _ => (Icons.Modified, palette.Modified),
    };

    private void Click(int row)
    {
        _hasFocus = true;
        Select(row);
    }

    private void Select(int row)
    {
        var file = _status is { } status && row < status.Files.Count ? status.Files[row] : null;
        if (file?.Path != Selected?.Path)
        {
            Diff.Diff = null;
            Diff.Rows.ScrollTo(0);
        }

        Selected = file;
        if (file != null)
        {
            readDiff(file, _status!.Head);
        }
    }

    private static int IndexOf(IReadOnlyList<ChangedFile> files, string? path)
    {
        for (var i = 0; i < files.Count; i++)
        {
            if (files[i].Path == path)
            {
                return i;
            }
        }

        return -1;
    }
}