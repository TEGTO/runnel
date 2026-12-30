using Runnel.Diff;
using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Changes;

// The changed files on the left and the changes of the selected one on the right.
internal sealed class ChangesView(Action<ChangedFile, string?> readDiff)
{
    public const int ListWidth = 250;
    public const int RowHeight = 29;
    private const int Padding = 10;
    private const int MarkWidth = 24;

    private RepositoryStatus? _status;
    private Rectangle _list;

    // Where the last frame had the diff.
    public Rectangle DiffArea { get; private set; }

    public RowList Files { get; } = new();

    public DiffView Diff { get; } = new();

    public ChangedFile? Selected { get; private set; }

    // Said instead of the files while there are none to show.
    public string? Message { get; set; }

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
            Select(row);
            Files.Reveal(row);
        }
    }

    public void Click(Point at)
    {
        if (_list.Contains(at) && Files.RowAt(at.Y - _list.Y) is { } row)
        {
            Select(row);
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

    public void Draw(Canvas canvas, Rectangle area)
    {
        if (_status == null)
        {
            canvas.Text.Draw(canvas.Frame.Dc, Message ?? string.Empty, area, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_CENTER);
            return;
        }

        var header = canvas.Scaled(RowHeight);
        var line = canvas.Scaled(1);
        var left = area with { Width = canvas.Scaled(ListWidth) };
        _list = Rectangle.FromLTRB(left.Left, left.Top + header, left.Right, left.Bottom);
        DiffArea = Rectangle.FromLTRB(left.Right + line, left.Top + header, area.Right, area.Bottom);
        DrawFiles(canvas, _status.Files);
        Diff.Draw(canvas, DiffArea);

        // Over the first rows, which may be scrolled halfway out of their list.
        _ = Windows.Win32.PInvoke.GdiFlush();
        var top = area with { Height = header };
        canvas.Frame.Fill(top, canvas.Palette.Background);
        canvas.Frame.Fill(new Rectangle(area.Left, top.Bottom - line, area.Width, line), canvas.Palette.Line);
        canvas.Frame.Fill(new Rectangle(left.Right, area.Top, line, area.Height), canvas.Palette.Line);
        var count = _status.Files.Count;
        DrawTitle(canvas, count == 1 ? "1 changed file" : $"{count} changed files", left with { Height = header });
        DrawTitle(canvas, Selected?.Path ?? Message ?? "No local changes", Rectangle.FromLTRB(DiffArea.Left, area.Top, area.Right, top.Bottom));
    }

    private void DrawFiles(Canvas canvas, IReadOnlyList<ChangedFile> files)
    {
        Files.Layout(files.Count, canvas.Scaled(RowHeight), _list.Height);
        var (first, last) = Files.Visible;
        var padding = canvas.Scaled(Padding);
        for (var row = first; row <= last; row++)
        {
            var file = files[row];
            var bounds = new Rectangle(_list.X, _list.Y + Files.Top(row), _list.Width, Files.RowHeight);
            var isSelected = file == Selected;
            if (isSelected)
            {
                canvas.Frame.Fill(Rectangle.Intersect(bounds, _list), Palette.Accent);
            }

            var mark = Rectangle.FromLTRB(bounds.Right - canvas.Scaled(MarkWidth), bounds.Top, bounds.Right, bounds.Bottom);
            canvas.Text.Draw(canvas.Frame.Dc, file.Path, Rectangle.FromLTRB(bounds.Left + padding, bounds.Top, mark.Left, bounds.Bottom), isSelected ? Palette.White : canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_PATH_ELLIPSIS);
            var (letter, color) = MarkOf(file.Kind);
            canvas.Text.Draw(canvas.Frame.Dc, letter, mark, isSelected ? Palette.White : color, DRAW_TEXT_FORMAT.DT_LEFT);
        }

        DiffView.DrawScrollBar(canvas, Files, _list);
    }

    private static void DrawTitle(Canvas canvas, string title, Rectangle bounds) =>
        canvas.Text.Draw(canvas.Frame.Dc, title, Rectangle.Inflate(bounds, -canvas.Scaled(Padding), 0), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_PATH_ELLIPSIS);

    private static (string Letter, uint Color) MarkOf(ChangeKind kind) => kind switch
    {
        ChangeKind.New => ("+", Palette.New),
        ChangeKind.Deleted => ("−", Palette.Removed),
        ChangeKind.Renamed => ("→", Palette.Renamed),
        ChangeKind.Conflicted => ("!", Palette.Conflicted),
        ChangeKind.Modified or _ => ("•", Palette.Modified),
    };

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