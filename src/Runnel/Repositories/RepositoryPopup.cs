using Runnel.Settings;
using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Repositories;

internal sealed record RepositoryActions(Action<Repository> Open, Action<Point> ShowAddMenu, Action<Repository, Point> ShowMenu)
{
    public Action<string, IReadOnlyList<Repository>, Point> ShowGroupMenu { get; init; } = (_, _, _) => { };

    // What the list shows.
    public AppSettings Settings { get; init; } = new();

    // Or stops it.
    public Action PullAll { get; init; } = () => { };

    // Titles. Changed here, and kept for the next time.
    public HashSet<string> Closed { get; init; } = [];

    // How far Pull all is, or null.
    public Func<(int Done, int All)?> Pulling { get; init; } = () => null;
}

// The list below the first button of the toolbar.
internal sealed class RepositoryPopup : ListPopup
{
    private const int RowHeight = 29;
    private const int Padding = 10;
    private const int FieldHeight = 25;
    private const int PillHeight = 13;
    private const int DotSide = 8;
    private const int DotWidth = 16;
    private const int ArrowIcon = 10;
    private const int BranchIcon = 12;
    private const int BranchHeight = 18;
    private const int PullWidth = 72;
    private const int StopWidth = 92;
    private const int AddWidth = 60;
    private const int MinFilter = 70;
    private const int IconLeft = 13;
    private const int TextLeft = 34;

    private readonly PopupHost _host;
    private readonly RepositoryBook _book;
    private readonly RepositoryActions _actions;
    private readonly string? _current;
    private readonly InlineEdit _filter;
    private readonly RowList _list = new();
    private IReadOnlySet<string> _missing = new HashSet<string>();
    private IReadOnlyDictionary<string, RepositoryState> _states = new Dictionary<string, RepositoryState>();
    private readonly CancellationTokenSource _closed = new();
    private Rectangle _area;

    public RepositoryPopup(PopupHost host, RepositoryBook book, string? current, RepositoryActions actions, Func<int, bool> shortcut) : base(host)
    {
        (_host, _book, _current, _actions) = (host, book, current, actions);
        _filter = new InlineEdit(host.Window, "Filter", key => Key(key) || shortcut(key));
        Rows = RepositoryRows.Build(book.All, string.Empty, current, actions.Closed, actions.Settings.RecentRepositories);
        Selected = Math.Max(IndexOf(current), FirstRepository);
        _filter.Focus();
    }

    public override bool IsInToolbar => true;

    public override InlineEdit Edit => _filter;

    public IReadOnlyList<RepositoryRow> Rows { get; private set; }

    // Once the list is.
    public CancellationToken Closed => _closed.Token;

    // Never a heading; -1 without repositories.
    public int Selected { get; private set; }

    // At 96 dpi. The sidebar's, unless that is very narrow.
    public required Func<int> Width { get; init; }

    // Drags its right edge.
    public required Func<Point, Action<Point>?> Resize { get; init; }

    public required Func<bool> IsResizing { get; init; }

    private int FirstRepository => Rows.ToList().FindIndex(r => r.Repository != null);

    // Those whose folder is gone; looked up in the background, because a drive may take long to answer.
    public void ShowMissing(IReadOnlySet<string> missing)
    {
        _missing = missing;
        _host.Redraw();
    }

    // For tests.
    public IReadOnlyDictionary<string, RepositoryState> States => _states;

    // The same ones each time, with what has been read since.
    public void ShowStates(IReadOnlyDictionary<string, RepositoryState> states)
    {
        _states = states;
        _host.Redraw();
    }

    // After the list itself was changed.
    public void Refresh()
    {
        Rows = RepositoryRows.Build(_book.All, _filter.Text, _current, _actions.Closed, _actions.Settings.RecentRepositories);
        Selected = Math.Clamp(Selected, -1, Rows.Count - 1);
        Selected = Selected >= 0 && Rows[Selected].Repository == null ? FirstRepository : Selected;
        _host.Redraw();
    }

    public override void TextChanged()
    {
        ReturnToFilter();
        Rows = RepositoryRows.Build(_book.All, _filter.Text, _current, _actions.Closed, _actions.Settings.RecentRepositories);
        Selected = _filter.Text.Length == 0 ? Math.Max(IndexOf(_current), FirstRepository) : FirstRepository;
        _list.ScrollTo(0);
        _host.Redraw();
    }

    public override void Draw(Canvas canvas, Rectangle window)
    {
        Begin(canvas);
        var top = Toolbar.Bottom(canvas);
        var area = new Rectangle(0, top, canvas.Scaled(Width()), window.Bottom - top);
        canvas.Dim(Rectangle.FromLTRB(area.Right, top, window.Right, window.Bottom));
        _ = canvas.Area(Rectangle.FromLTRB(0, top, window.Right, window.Bottom), _host.Close);
        _ = canvas.Area(new HotArea(area));
        canvas.Fill(area, canvas.Palette.Background);

        var padding = canvas.Scaled(Padding);
        var height = canvas.Scaled(FieldHeight);
        var pulling = _actions.Pulling();
        var add = new Rectangle(area.Right - padding - canvas.Scaled(AddWidth), area.Top + padding, canvas.Scaled(AddWidth), height);
        var pullWidth = canvas.Scaled(pulling == null ? PullWidth : StopWidth);
        var pull = add with { X = add.X - padding - pullWidth, Width = pullWidth };
        var field = Rectangle.FromLTRB(area.Left + padding, add.Top, pull.Left - padding, add.Bottom);
        if (field.Width < canvas.Scaled(MinFilter))
        {
            field = new Rectangle(area.Left + padding, add.Bottom + padding, area.Width - (2 * padding), height);
        }

        if (_book.All.Count > 0)
        {
            AddStop(canvas, pull, _actions.PullAll);
        }

        AddStop(canvas, add, ShowAddMenu);
        canvas.Button(pull, pulling is var (done, all) ? $"{done} of {all}" : "Pull all", canvas.Palette.Secondary, _actions.PullAll, pulling == null ? Icons.ArrowDown : Icons.Cross, _book.All.Count > 0, isIconFirst: true, tip: pulling == null ? "Fetch all repositories, and pull those without changes or commits of their own" : "Stop");
        canvas.Button(add, "Add", canvas.Palette.Secondary, ShowAddMenu, Icons.Down);
        canvas.Field(field, IsInFilter, isFilter: true);
        var glass = field with { Width = canvas.Scaled(25) };
        canvas.Icon(Icons.Glass, glass, canvas.Palette.SecondaryText);
        var clear = Rectangle.FromLTRB(field.Right - canvas.Scaled(22), field.Top, field.Right, field.Bottom);
        if (_filter.Text.Length > 0)
        {
            _ = canvas.Area(clear, () => _filter.Text = string.Empty);
            canvas.Icon(Icons.Cross, clear, canvas.Palette.Text);
        }

        _filter.Place(Rectangle.FromLTRB(glass.Right, field.Top, clear.Left, field.Bottom), canvas.Fonts.Text);
        _area = Rectangle.FromLTRB(area.Left, field.Bottom + padding, area.Right, area.Bottom);
        DrawRows(canvas, _area);
        _filter.Show(canvas, IsResizing());
        var edge = canvas.Scaled(3);
        _ = canvas.Area(new HotArea(new Rectangle(area.Right - edge, area.Top, 2 * edge, area.Height), Resize, IsDivider: true));

        void ShowAddMenu() => _actions.ShowAddMenu(new Point(add.Left, add.Bottom));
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
            case not (Keyboard.Home or Keyboard.End) when _list.Step(key, Selected, Rows.Count, i => Rows[i].Repository != null) is { } next:
                Selected = next;
                // With its heading, if that is just above.
                _list.Reveal(next > 0 && Rows[next - 1].Repository == null ? next - 1 : next);
                _list.Reveal(next);
                _host.Redraw();
                return true;
            case var _ when Keyboard.IsForMenu(key) && Selected >= 0 && _list.PlaceOf(Selected, _area) is { } at:
                _actions.ShowMenu(Rows[Selected].Repository!, at);
                return true;
            case Keyboard.Enter when Selected >= 0:
                _actions.Open(Rows[Selected].Repository!);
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
        _closed.Cancel();
        _closed.Dispose();
        _filter.Dispose();
        base.Dispose(disposing);
    }

    private void DrawRows(Canvas canvas, Rectangle area)
    {
        _list.Layout(Rows.Count, canvas.Scaled(RowHeight), area.Height);
        if (Rows.Count == 0)
        {
            var text = Rectangle.Inflate(area, -canvas.Scaled(2 * Padding), -canvas.Scaled(RowHeight));
            canvas.Fonts.Bold.DrawLines(canvas.Dc, _book.All.Count == 0 ? "No repositories yet" : "Sorry, I can't find that repository", text, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
            text.Y += canvas.Scaled(RowHeight);
            canvas.Fonts.Small.DrawLines(canvas.Dc, "ProTip! Press Ctrl+O to quickly add a local repository from anywhere within the app", text, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
            return;
        }

        var clip = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, area.Left, area.Top, area.Right, area.Bottom);
        var (first, last) = _list.Visible;
        for (var i = first; i <= last; i++)
        {
            DrawRow(canvas, i, new Rectangle(area.X, area.Y + _list.Top(i), area.Width, _list.RowHeight), area);
        }

        _ = PInvoke.RestoreDC(canvas.Dc, clip);
        canvas.ScrollBar(_list, area, _host.Redraw);
    }

    private void DrawRow(Canvas canvas, int index, Rectangle row, Rectangle area)
    {
        var palette = canvas.Palette;
        if (Rows[index].Repository is not { } repository)
        {
            var title = Rectangle.FromLTRB(row.Left + canvas.Scaled(15), row.Top + canvas.Scaled(Padding - 2), row.Right - canvas.Scaled(Padding), row.Bottom);
            var triangle = new Rectangle(row.X + canvas.Scaled(4), title.Y, canvas.Scaled(8), title.Height);
            canvas.Clip = area;
            var isOverGroup = canvas.Area(new HotArea(Rectangle.Intersect(row, area), _ =>
            {
                OpenOrClose(Rows[index].Title);
                return null;
            }, Menu: at => _actions.ShowGroupMenu(Rows[index].Title, [.. Rows.Skip(index + 1).TakeWhile(r => r.Repository != null).Select(r => r.Repository!)], at)));
            canvas.Icon(Rows[index].IsClosed ? Icons.ClosedGroup : Icons.OpenGroup, triangle, isOverGroup ? palette.Text : palette.QuietIcon, 8);
            canvas.Clip = null;
            canvas.Fonts.Bold.Draw(canvas.Dc, Rows[index].Title, title, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            return;
        }

        var seen = Rectangle.Intersect(row, area);
        var isOver = canvas.Row(seen, () =>
        {
            Selected = index;
            _host.Redraw();
        }, () => _actions.Open(repository), at => _actions.ShowMenu(repository, at), TipFor(repository));
        if (index == Selected || isOver)
        {
            canvas.Fill(seen, index == Selected ? palette.Selected : palette.Hover);
        }

        var isMissing = _missing.Contains(repository.Path);
        var icon = new Rectangle(row.X + canvas.Scaled(IconLeft), row.Y, canvas.Scaled(Icons.Side), row.Height);
        canvas.Clip = area;
        var kind = RepositoryRows.IsOnGitHub(repository) ? Icons.Repository : Icons.Computer;
        canvas.Icon(isMissing ? Icons.Warning : kind, icon, palette.Text);

        var text = Rectangle.FromLTRB(row.Left + canvas.Scaled(TextLeft), row.Top - canvas.Scaled(2), row.Right - canvas.Scaled(15), row.Bottom);
        var state = isMissing ? null : _states.GetValueOrDefault(repository.Path);
        text.Width -= state == null ? 0 : DrawState(canvas, state, text);
        var prefix = Rows[index].Prefix;
        canvas.Fonts.Text.Draw(canvas.Dc, prefix, text, palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        text.X += canvas.Fonts.Text.Measure(prefix);
        text.Width -= canvas.Fonts.Text.Measure(prefix);
        if (state?.Branch is { } branch && ShowsBranch(state))
        {
            text.Width -= DrawBranch(canvas, branch, text, canvas.Fonts.Text.Measure(repository.Name), index == Selected);
        }

        NameFilter.Draw(canvas, repository.Name, _filter.Text, text, isMissing ? palette.SecondaryText : palette.Text);
        canvas.Clip = null;
    }

    private void OpenOrClose(string title)
    {
        if (!_actions.Closed.Remove(title))
        {
            _ = _actions.Closed.Add(title);
        }

        // The selected one may be another row now, or none.
        var selected = Selected >= 0 ? Rows[Selected].Repository?.Path : null;
        Refresh();
        Selected = Math.Max(IndexOf(selected), FirstRepository);
    }

    private string TipFor(Repository repository)
    {
        List<string> lines = [$"Full name: {repository.Name}", $"Path: {repository.Path}"];
        if (_states.TryGetValue(repository.Path, out var state) && !_missing.Contains(repository.Path))
        {
            var (ahead, behind) = (state.Ahead == 0 ? null : $"{state.Ahead} ahead", state.Behind == 0 ? null : $"{state.Behind} behind");
            string?[] more =
            [
                state.Branch == null ? null : $"Branch: {state.Branch}",
                ahead == null && behind == null ? null : $"Commits: {string.Join(", ", new[] { ahead, behind }.OfType<string>())}",
                state.Changes == 0 ? null : $"Changed files: {state.Changes}",
            ];
            lines.AddRange(more.OfType<string>());
        }

        return string.Join('\n', lines);
    }

    private bool ShowsBranch(RepositoryState state) => _actions.Settings.BranchNames switch
    {
        BranchNames.Always => true,
        BranchNames.NotDefault => !state.IsOnDefault,
        _ => false,
    };

    // Right behind the name of the repository. Returns how much room that has to leave.
    private static int DrawBranch(Canvas canvas, string branch, Rectangle text, int name, bool isSelected)
    {
        var (palette, font, icon) = (canvas.Palette, canvas.Fonts.Small, canvas.Scaled(BranchIcon));
        var (side, before) = (canvas.Scaled(5), canvas.Scaled(10));
        var wanted = font.Measure(branch) + 1 + icon + canvas.Scaled(2) + (2 * side);
        var room = Math.Max(0, text.Width - before - side);
        // When there is not enough for both, each gives up as much in proportion.
        var width = name + wanted <= room ? wanted : (int)((long)room * wanted / (name + wanted));
        var end = Math.Min(text.X + name + before, text.Right - side - width);
        var pill = new Rectangle(end, text.Y + ((text.Height - canvas.Scaled(BranchHeight)) / 2), width, canvas.Scaled(BranchHeight));
        if (width < icon + (2 * side))
        {
            return 0;
        }

        var back = isSelected ? palette.SelectedBadge : palette.BranchPill;
        canvas.RoundBox(pill, 6, back, back);
        canvas.Icon(Icons.Branch, pill with { X = pill.X + side, Width = icon }, palette.Text, BranchIcon);
        font.Draw(canvas.Dc, branch, Rectangle.FromLTRB(pill.X + side + icon + canvas.Scaled(2), pill.Top, pill.Right - side, pill.Bottom), palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        return text.Right - pill.X + before;
    }

    // At the right end. Returns how much room it took.
    private int DrawState(Canvas canvas, RepositoryState state, Rectangle text)
    {
        var (palette, right) = (canvas.Palette, text.Right);
        if (state.Changes > 0 && _actions.Settings.CountsChanges)
        {
            var font = canvas.Fonts.Count;
            var width = font.Measure($"{state.Changes}") + canvas.Scaled(10);
            var badge = new Rectangle(right - width, text.Y + ((text.Height - canvas.Scaled(PillHeight)) / 2), width, canvas.Scaled(PillHeight));
            canvas.RoundBox(badge, PillHeight / 2f, Palette.Accent, Palette.Accent);
            font.Draw(canvas.Dc, $"{state.Changes}", badge, Palette.White, DRAW_TEXT_FORMAT.DT_CENTER);
            right -= width + canvas.Scaled(9);
        }
        else if (state.Changes > 0)
        {
            var side = canvas.Scaled(DotSide);
            var dot = new Rectangle(right - ((canvas.Scaled(DotWidth) + side) / 2), text.Y + ((text.Height - side) / 2), side, side);
            canvas.RoundBox(dot, DotSide / 2f, Palette.Accent, Palette.Accent);
            right -= canvas.Scaled(DotWidth + 5);
        }

        PointF[][][] arrows = [.. state.Ahead > 0 ? [Icons.ArrowUp] : Array.Empty<PointF[][]>(), .. state.Behind > 0 ? [Icons.ArrowDown] : Array.Empty<PointF[][]>()];
        if (arrows.Length > 0)
        {
            var side = canvas.Scaled(ArrowIcon);
            var width = (arrows.Length * side) + canvas.Scaled(14);
            var box = new Rectangle(right - width, text.Y + ((text.Height - canvas.Scaled(PillHeight)) / 2), width, canvas.Scaled(PillHeight));
            canvas.RoundBox(box, PillHeight / 2f, palette.CountBadge, palette.CountBadge);
            for (var i = 0; i < arrows.Length; i++)
            {
                canvas.Icon(arrows[i], new Rectangle(box.X + canvas.Scaled(7) + (i * side), box.Y, side, box.Height), palette.Text, ArrowIcon);
            }

            right = box.Left - canvas.Scaled(5);
        }

        return text.Right - right;
    }

    private int IndexOf(string? path) => Rows.ToList().FindIndex(r => r.Repository != null && string.Equals(r.Repository.Path, path, StringComparison.OrdinalIgnoreCase));
}