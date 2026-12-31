using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Worktrees;

internal sealed record WorktreeActions(Action<Worktree> Open, Action<string> New, Action<Worktree, Point> ShowMenu);

// The list below the button of the worktree. Left is where that begins, at 96 dpi like the sizes.
internal sealed class WorktreePopup : ListPopup
{
    private const int Width = 365;
    private const int Padding = 10;
    private const int FieldHeight = 25;
    private const int NewWidth = 114;
    private const int RowHeight = 30;

    private readonly PopupHost _host;
    private readonly IReadOnlyList<Worktree> _all;
    private readonly WorktreeActions _actions;
    private readonly string _current;
    private readonly int _left;
    private readonly RowList _list = new();
    private Rectangle _area;
    private int _index;

    public WorktreePopup(PopupHost host, IReadOnlyList<Worktree> all, string current, WorktreeActions actions, Func<int, bool> shortcut, int left) : base(host)
    {
        (_host, _all, _current, _actions, _left) = (host, all, current, actions, left);
        Edit = new InlineEdit(host.Window, "Filter", key => Key(key) || shortcut(key));
        Rows = Build(string.Empty);
        _index = Rows.ToList().FindIndex(r => r.Worktree?.IsAt(current) == true);
        Edit.Focus();
    }

    public override bool IsInToolbar => true;

    public override InlineEdit Edit { get; }

    // A heading when Worktree is null.
    public IReadOnlyList<(string Title, Worktree? Worktree)> Rows { get; private set; }

    public override void TextChanged()
    {
        ReturnToFilter();
        Rows = Build(Edit.Text);
        _index = Rows.ToList().FindIndex(r => r.Worktree != null);
        _list.ScrollTo(0);
        _host.Redraw();
    }

    public override void Draw(Canvas canvas, Rectangle window)
    {
        Begin(canvas);
        var (top, padding) = (Toolbar.Bottom(canvas), canvas.Scaled(Padding));
        var area = new Rectangle(Math.Max(0, Math.Min(canvas.Scaled(_left), window.Right - canvas.Scaled(Width))), top, canvas.Scaled(Width), window.Bottom - top);
        canvas.Dim(Rectangle.FromLTRB(0, top, window.Right, window.Bottom));
        _ = canvas.Area(Rectangle.FromLTRB(0, top, window.Right, window.Bottom), _host.Close);
        _ = canvas.Area(new HotArea(area));
        canvas.Fill(area, canvas.Palette.Background);
        var create = new Rectangle(area.Right - padding - canvas.Scaled(NewWidth), area.Top + padding, canvas.Scaled(NewWidth), canvas.Scaled(FieldHeight));
        AddStop(canvas, create, () => _actions.New(Edit.Text));
        canvas.Button(create, "New worktree", canvas.Palette.Secondary, () => _actions.New(Edit.Text), Icons.Plus, isIconFirst: true);
        var field = Rectangle.FromLTRB(area.Left + padding, create.Top, create.Left - padding, create.Bottom);
        canvas.Field(field, IsInFilter, isFilter: true);
        var glass = field with { Width = canvas.Scaled(25) };
        canvas.Icon(Icons.Glass, glass, canvas.Palette.SecondaryText);
        var clear = Rectangle.FromLTRB(field.Right - canvas.Scaled(22), field.Top, field.Right, field.Bottom);
        if (Edit.Text.Length > 0)
        {
            var isOver = canvas.Area(clear, Edit.Clear);
            canvas.Icon(Icons.Cross, clear, isOver ? canvas.Palette.Text : canvas.Palette.SecondaryText);
        }

        Edit.Place(Rectangle.FromLTRB(glass.Right, field.Top, clear.Left, field.Bottom), canvas.Fonts.Text);

        var rows = Rectangle.FromLTRB(area.Left, create.Bottom + padding, area.Right, area.Bottom);
        _area = rows;
        if (Rows.Count == 0)
        {
            canvas.Fonts.Text.Draw(canvas.Dc, "No worktrees found", rows with { Height = canvas.Scaled(2 * RowHeight) }, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_CENTER);
            return;
        }

        _list.Layout(Rows.Count, canvas.Scaled(RowHeight), rows.Height);
        canvas.Clip = rows;
        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, rows.Left, rows.Top, rows.Right, rows.Bottom);
        var (first, last) = _list.Visible;
        for (var i = first; i <= last; i++)
        {
            DrawRow(canvas, i, new Rectangle(rows.X, rows.Y + _list.Top(i), rows.Width, _list.RowHeight), rows);
        }

        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        canvas.Clip = null;
        canvas.ScrollBar(_list, rows, _host.Redraw);
    }

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Escape:
                _host.Close();
                return true;
            case var _ when StopKey(key):
                return true;
            case not (Keyboard.Home or Keyboard.End) when _list.Step(key, _index, Rows.Count, i => Rows[i].Worktree != null) is { } next:
                _index = next;
                _list.Reveal(next - 1);
                _list.Reveal(next);
                _host.Redraw();
                return true;
            case var _ when Keyboard.IsForMenu(key) && _index >= 0 && _list.PlaceOf(_index, _area) is { } at:
                _actions.ShowMenu(Rows[_index].Worktree!, at);
                return true;
            case Keyboard.Enter when _index >= 0:
                _actions.Open(Rows[_index].Worktree!);
                return true;
            case Keyboard.Enter:
                _actions.New(Edit.Text);
                return true;
            default:
                return false;
        }
    }

    public override RowList? Scrolled => _list;

    public override void Scroll(int pixels)
    {
        _list.ScrollTo(_list.Y + pixels);
        _host.Redraw();
    }

    protected override void Dispose(bool disposing)
    {
        Edit.Dispose();
        base.Dispose(disposing);
    }

    private List<(string Title, Worktree? Worktree)> Build(string filter)
    {
        var matching = NameFilter.Matching(_all, filter.Trim(), w => $"{w.Name} {w.Branch}");
        return [.. Group("Main worktree", isMain: true), .. Group("Linked worktrees", isMain: false)];

        IEnumerable<(string, Worktree?)> Group(string title, bool isMain)
        {
            var rows = matching.Where(w => w.IsMain == isMain).Select(w => (w.Name, (Worktree?)w)).ToList();
            return rows.Count == 0 ? [] : [(title, null), .. rows];
        }
    }

    private void DrawRow(Canvas canvas, int index, Rectangle row, Rectangle area)
    {
        var palette = canvas.Palette;
        if (Rows[index].Worktree is not { } worktree)
        {
            canvas.Fonts.Bold.Draw(canvas.Dc, Rows[index].Title, Rectangle.Inflate(row, -canvas.Scaled(Padding), 0), palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            return;
        }

        var seen = Rectangle.Intersect(row, area);
        var isOver = canvas.Row(seen, () =>
        {
            _index = index;
            _host.Redraw();
        }, () => _actions.Open(worktree), at => _actions.ShowMenu(worktree, at), $"{worktree.Path}\n{worktree.Branch ?? "Detached HEAD"}");
        if (index == _index || isOver)
        {
            canvas.Fill(seen, index == _index ? palette.Selected : palette.Hover);
        }

        var icon = new Rectangle(row.X + canvas.Scaled(Padding), row.Y, canvas.Scaled(Icons.Side), row.Height);
        var other = worktree.IsMissing ? Icons.Warning : Icons.Worktree;
        canvas.Icon(worktree.IsAt(_current) ? Icons.Tick : other, icon, worktree.IsAt(_current) || index == _index ? palette.Text : palette.SecondaryText);
        var where = worktree.IsMissing ? "(missing)" : worktree.Branch ?? worktree.Head?[..Math.Min(7, worktree.Head.Length)] ?? string.Empty;
        var right = row.Right - canvas.Scaled(Padding);
        var whereLeft = right - Math.Min(canvas.Fonts.Small.Measure(where) + 1, row.Width / 2);
        canvas.Fonts.Small.Draw(canvas.Dc, where, Rectangle.FromLTRB(whereLeft, row.Top, right, row.Bottom), index == _index ? palette.Text : palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        NameFilter.Draw(canvas, worktree.Name, Edit.Text, Rectangle.FromLTRB(icon.Right + canvas.Scaled(5), row.Top, whereLeft - canvas.Scaled(Padding), row.Bottom), worktree.IsMissing ? palette.SecondaryText : palette.Text);
    }
}