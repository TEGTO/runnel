using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using System.Globalization;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Branches;

// What a list of branches is made for. Choose is for a click or Enter, Selected for every move.
internal sealed record PickerActions(Action<Branch> Choose, Action Selected, Action<Branch, Point>? ShowMenu = null);

// The filter and the list of branches below it, for the popup and for dialogs. Sizes are for 96 dpi.
internal sealed class BranchPicker : IDisposable
{
    private const int RowHeight = 30;
    private const int Gap = 5;
    private const int Padding = 10;

    private readonly PopupHost _host;
    private readonly PickerActions _actions;
    private readonly bool _isByName;
    private readonly string? _current;
    private readonly RowList _list = new();
    private BranchList _branches;
    private bool _isPlaced;

    public BranchPicker(PopupHost host, BranchList branches, string? current, bool isByName, PickerActions actions, Func<int, bool> key)
    {
        (_host, _branches, _current, _isByName, _actions) = (host, branches, current, isByName, actions);
        Filter = new InlineEdit(host.Window, "Filter", key);
        Rows = BranchRows.Build(branches, string.Empty, isByName);
        Index = IndexOf(current);
    }

    public InlineEdit Filter { get; }

    public IReadOnlyList<BranchRow> Rows { get; private set; }

    // -1 for none, never a heading.
    public int Index { get; private set; }

    public Branch? Selected => Index >= 0 ? Rows[Index].Branch : null;

    // After they were read again.
    public void Refresh(BranchList branches)
    {
        var selected = Selected?.Name;
        _branches = branches;
        Rows = BranchRows.Build(_branches, Filter.Text, _isByName);
        Index = IndexOf(selected);
    }

    public void Select(string? name)
    {
        Index = IndexOf(name);
        _isPlaced = false;
        _actions.Selected();
    }

    public void TextChanged()
    {
        Rows = BranchRows.Build(_branches, Filter.Text, _isByName);
        Index = Filter.Text.Length == 0 ? IndexOf(_current) : IndexFrom(0, 1);
        _list.ScrollTo(0);
        _isPlaced = false;
        _actions.Selected();
    }

    public bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Up or Keyboard.Down:
                var by = key == Keyboard.Down ? 1 : -1;
                if (IndexFrom(Index + by, by) is >= 0 and var next)
                {
                    Index = next;
                    // With its heading, if that is just above.
                    _list.Reveal(next > 0 && Rows[next - 1].Branch == null ? next - 1 : next);
                    _list.Reveal(next);
                    _actions.Selected();
                }

                return true;
            case Keyboard.Enter when Selected is { } branch:
                _actions.Choose(branch);
                return true;
            default:
                return false;
        }
    }

    public void Scroll(int rows) => _list.ScrollTo(_list.Y + (rows * _list.RowHeight));

    public void DrawFilter(Canvas canvas, Rectangle field, bool hasFocus)
    {
        canvas.Field(field, hasFocus);
        _ = canvas.Area(field, Filter.Focus);
        var glass = field with { Width = canvas.Scaled(25) };
        canvas.Icon(Icons.Glass, glass, canvas.Palette.SecondaryText);
        var clear = Rectangle.FromLTRB(field.Right - canvas.Scaled(22), field.Top, field.Right, field.Bottom);
        if (Filter.Text.Length > 0)
        {
            var isOver = canvas.Area(clear, Filter.Clear);
            canvas.Icon(Icons.Cross, clear, isOver ? canvas.Palette.Text : canvas.Palette.SecondaryText);
        }

        Filter.Place(Rectangle.FromLTRB(glass.Right, field.Top, clear.Left, field.Bottom), canvas.Fonts.Text);
    }

    // Side is what stays free to the left and right of the texts.
    public void DrawRows(Canvas canvas, Rectangle area, int side)
    {
        _list.Layout(Rows.Count, canvas.Scaled(RowHeight), area.Height);
        if (!_isPlaced && Index >= 0)
        {
            _isPlaced = true;
            _list.Reveal(Index);
        }

        var clip = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, area.Left, area.Top, area.Right, area.Bottom);
        var (first, last) = _list.Visible;
        for (var i = first; i <= last; i++)
        {
            var row = new Rectangle(area.X, area.Y + _list.Top(i), area.Width, _list.RowHeight);
            if (Rows[i].Branch is { } branch)
            {
                DrawBranch(canvas, i, branch, row, area, side);
            }
            else
            {
                canvas.Fonts.Bold.Draw(canvas.Dc, Rows[i].Title, Rectangle.Inflate(row, -canvas.Scaled(side), 0), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            }
        }

        _ = PInvoke.RestoreDC(canvas.Dc, clip);
        canvas.ScrollBar(_list, area, _host.Redraw);
    }

    public void Dispose() => Filter.Dispose();

    private void DrawBranch(Canvas canvas, int index, Branch branch, Rectangle row, Rectangle area, int side)
    {
        var palette = canvas.Palette;
        var seen = Rectangle.Intersect(row, area);
        var isOver = canvas.Area(new HotArea(seen, _ =>
        {
            Index = index;
            _actions.Selected();
            _actions.Choose(branch);
            return null;
        }, at => _actions.ShowMenu?.Invoke(branch, at), Tip: $"Full name: {branch.Name}\nLast modified: {branch.At.LocalDateTime.ToString("MMM d, yyyy HH:mm", CultureInfo.InvariantCulture)}{(_branches.WorktreeOf(branch) is { } user ? $"\nChecked out in: {user.Path}" : string.Empty)}"));
        if (index == Index || isOver)
        {
            canvas.Fill(seen, index == Index ? palette.Selected : palette.Hover);
        }

        // Only here, so a push would be the first time that anybody else sees it.
        var isOnlyHere = !branch.IsRemote && _branches.Remote != null && _branches.UpstreamOf(branch) == null;
        var elsewhere = _branches.WorktreeOf(branch);
        var isCurrent = !branch.IsRemote && branch.Name == _current;
        var color = isOnlyHere ? palette.OnlyHere : palette.Text;
        var icon = new Rectangle(row.X + canvas.Scaled(side), row.Y, canvas.Scaled(Icons.Side), row.Height);
        canvas.Clip = area;
        canvas.Icon((isCurrent, isOnlyHere) switch
        {
            (true, _) => Icons.Tick,
            _ when elsewhere != null => Icons.Worktree,
            (_, true) => Icons.Publish,
            _ => Icons.Branch,
        }, icon, color);
        canvas.Clip = null;

        var time = elsewhere == null ? Ago.Text(branch.At, DateTimeOffset.Now) : $"in {elsewhere.Name}";
        var right = row.Right - canvas.Scaled(side + Gap);
        var timeLeft = right - Math.Min(canvas.Fonts.Small.Measure(time) + 1, row.Width / 2);
        canvas.Fonts.Small.Draw(canvas.Dc, time, Rectangle.FromLTRB(timeLeft, row.Top, right, row.Bottom), index == Index ? palette.Text : palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        (isOnlyHere ? canvas.Fonts.Bold : canvas.Fonts.Text).Draw(canvas.Dc, branch.Name, Rectangle.FromLTRB(icon.Right + canvas.Scaled(Gap), row.Top, timeLeft - canvas.Scaled(Padding), row.Bottom), color, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    // The next one that is not a heading, or -1.
    private int IndexFrom(int start, int by)
    {
        for (var i = start; i >= 0 && i < Rows.Count; i += by)
        {
            if (Rows[i].Branch != null)
            {
                return i;
            }
        }

        return -1;
    }

    private int IndexOf(string? name) => name == null ? -1 : Rows.ToList().FindIndex(r => r.Branch?.Name == name);
}