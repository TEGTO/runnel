using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Repositories;

internal sealed record RepositoryActions(Action<Repository> Open, Action<Point> ShowAddMenu, Action<Repository, Point> ShowMenu)
{
    public Action<string, IReadOnlyList<Repository>, Point> ShowGroupMenu { get; init; } = (_, _, _) => { };

    // Or stops it.
    public Action PullAll { get; init; } = () => { };

    // How far Pull all is, or null.
    public Func<(int Done, int All)?> Pulling { get; init; } = () => null;
}

// The list below the first button of the toolbar.
internal sealed class RepositoryPopup : ListPopup
{
    private const int RowHeight = 29;
    private const int Padding = 10;
    private const int FieldHeight = 25;
    private const int BadgeHeight = 13;
    private const int PillHeight = 17;
    private const int MinPill = 40;
    private const int SmallIcon = 11;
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
    private bool _isPlaced;

    public RepositoryPopup(PopupHost host, RepositoryBook book, string? current, RepositoryActions actions, Func<int, bool> shortcut) : base(host)
    {
        (_host, _book, _current, _actions) = (host, book, current, actions);
        _filter = new InlineEdit(host.Window, "Filter", key => Key(key) || shortcut(key));
        Rows = RepositoryRows.Build(book.All, string.Empty, current);
        Selected = Math.Max(IndexOf(current), FirstRepository);
        _filter.Focus();
    }

    public override InlineEdit Edit => _filter;

    public IReadOnlyList<RepositoryRow> Rows { get; private set; }

    // Once the list is.
    public CancellationToken Closed => _closed.Token;

    // Never a heading; -1 without repositories.
    public int Selected { get; private set; }

    // At 96 dpi. The sidebar's, unless that is very narrow.
    public int Width { get; init; }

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
        Rows = RepositoryRows.Build(_book.All, _filter.Text, _current);
        Selected = Math.Clamp(Selected, -1, Rows.Count - 1);
        Selected = Selected >= 0 && Rows[Selected].Repository == null ? FirstRepository : Selected;
        _host.Redraw();
    }

    public override void TextChanged()
    {
        ReturnToFilter();
        Rows = RepositoryRows.Build(_book.All, _filter.Text, _current);
        Selected = _filter.Text.Length == 0 ? Math.Max(IndexOf(_current), FirstRepository) : FirstRepository;
        _list.ScrollTo(0);
        // Into view again.
        _isPlaced = false;
        _host.Redraw();
    }

    public override void Draw(Canvas canvas, Rectangle window)
    {
        ClearStops();
        var top = Toolbar.Bottom(canvas);
        var area = new Rectangle(0, top, canvas.Scaled(Width), window.Bottom - top);
        canvas.Dim(Rectangle.FromLTRB(area.Right, top, window.Right, window.Bottom));
        _ = canvas.Area(window, _host.Close);
        _ = canvas.Area(new HotArea(area));
        canvas.Fill(area, canvas.Palette.Background);

        var padding = canvas.Scaled(Padding);
        var (gap, height) = (canvas.Scaled(5), canvas.Scaled(FieldHeight));
        var pull = new Rectangle(area.Left + padding, area.Top + padding, (area.Width - (2 * padding) - gap) / 2, height);
        var add = Rectangle.FromLTRB(pull.Right + gap, pull.Top, area.Right - padding, pull.Bottom);
        var pulling = _actions.Pulling();
        if (_book.All.Count > 0)
        {
            AddStop(canvas, pull, _actions.PullAll);
        }

        AddStop(canvas, add, ShowAddMenu);
        canvas.Button(pull, pulling is var (done, all) ? $"Stop ({done} of {all})" : "Pull all", canvas.Palette.Secondary, _actions.PullAll, pulling == null ? Icons.ArrowDown : Icons.Cross, _book.All.Count > 0, isIconFirst: true, tip: pulling == null ? "Fetch all repositories, and pull those without changes or commits of their own" : null);
        canvas.Button(add, "Add", canvas.Palette.Secondary, ShowAddMenu, Icons.Down);
        var field = new Rectangle(pull.Left, pull.Bottom + padding, area.Width - (2 * padding), height);
        canvas.Field(field, IsInFilter);
        var glass = field with { Width = canvas.Scaled(25) };
        canvas.Icon(Icons.Glass, glass, canvas.Palette.SecondaryText);
        var clear = Rectangle.FromLTRB(field.Right - canvas.Scaled(22), field.Top, field.Right, field.Bottom);
        if (_filter.Text.Length > 0)
        {
            var isOver = canvas.Area(clear, () => _filter.Text = string.Empty);
            canvas.Icon(Icons.Cross, clear, isOver ? canvas.Palette.Text : canvas.Palette.SecondaryText);
        }

        _filter.Place(Rectangle.FromLTRB(glass.Right, field.Top, clear.Left, field.Bottom), canvas.Fonts.Text);
        _area = Rectangle.FromLTRB(area.Left, field.Bottom + padding, area.Right, area.Bottom);
        DrawRows(canvas, _area);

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

    public override void Scroll(int rows)
    {
        _list.ScrollTo(_list.Y + (rows * _list.RowHeight));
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
        if (!_isPlaced && Selected >= 0)
        {
            _isPlaced = true;
            _list.Reveal(Selected);
        }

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
            var title = Rectangle.FromLTRB(row.Left + canvas.Scaled(15), row.Top + canvas.Scaled(Padding), row.Right - canvas.Scaled(Padding), row.Bottom);
            _ = canvas.Area(new HotArea(Rectangle.Intersect(row, area), Menu: at => _actions.ShowGroupMenu(Rows[index].Title, [.. Rows.Skip(index + 1).TakeWhile(r => r.Repository != null).Select(r => r.Repository!)], at)));
            canvas.Fonts.Bold.Draw(canvas.Dc, Rows[index].Title, title, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            return;
        }

        var seen = Rectangle.Intersect(row, area);
        var isOver = canvas.Area(new HotArea(seen, _ =>
        {
            _actions.Open(repository);
            return null;
        }, at => _actions.ShowMenu(repository, at), Tip: TipFor(repository)));
        if (index == Selected || isOver)
        {
            canvas.Fill(seen, index == Selected ? palette.Selected : palette.Hover);
        }

        var isMissing = _missing.Contains(repository.Path);
        var icon = new Rectangle(row.X + canvas.Scaled(IconLeft), row.Y, canvas.Scaled(Icons.Side), row.Height);
        canvas.Clip = area;
        canvas.Icon(isMissing ? Icons.Warning : Icons.Computer, icon, palette.Text);

        var text = Rectangle.FromLTRB(row.Left + canvas.Scaled(TextLeft), row.Top, row.Right - canvas.Scaled(15), row.Bottom);
        var state = isMissing ? null : _states.GetValueOrDefault(repository.Path);
        text.Width -= state == null ? 0 : DrawState(canvas, state, text);
        var prefix = Rows[index].Prefix;
        canvas.Fonts.Text.Draw(canvas.Dc, prefix, text, palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        text.X += canvas.Fonts.Text.Measure(prefix);
        text.Width -= canvas.Fonts.Text.Measure(prefix);
        canvas.Fonts.Text.Draw(canvas.Dc, repository.Name, text, isMissing ? palette.SecondaryText : palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        if (state?.Branch is { } branch)
        {
            // The name of the repository counts more.
            DrawBranch(canvas, branch, text with { X = text.X + canvas.Fonts.Text.Measure(repository.Name) + canvas.Scaled(Padding), Width = text.Width - canvas.Fonts.Text.Measure(repository.Name) - canvas.Scaled(Padding) });
        }

        canvas.Clip = null;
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

    // At the right end. Returns how much room it took.
    private static int DrawState(Canvas canvas, RepositoryState state, Rectangle text)
    {
        var (palette, right) = (canvas.Palette, text.Right);
        if (state.Changes > 0)
        {
            var number = state.Changes < 1000 ? $"{state.Changes}" : $"{state.Changes / 1000.0:0.#}k";
            var width = canvas.Fonts.Count.Measure(number) + canvas.Scaled(Padding);
            var badge = new Rectangle(right - width, text.Y + ((text.Height - canvas.Scaled(BadgeHeight)) / 2), width, canvas.Scaled(BadgeHeight));
            canvas.RoundBox(badge, BadgeHeight / 2f, Palette.Accent, Palette.Accent);
            canvas.Fonts.Count.Draw(canvas.Dc, number, badge, Palette.White, DRAW_TEXT_FORMAT.DT_CENTER);
            right = badge.Left - canvas.Scaled(5);
        }

        PointF[][][] arrows = [.. state.Ahead > 0 ? [Icons.ArrowUp] : Array.Empty<PointF[][]>(), .. state.Behind > 0 ? [Icons.ArrowDown] : Array.Empty<PointF[][]>()];
        if (arrows.Length > 0)
        {
            var side = canvas.Scaled(SmallIcon);
            var width = (arrows.Length * side) + canvas.Scaled(6);
            var box = new Rectangle(right - width, text.Y + ((text.Height - canvas.Scaled(PillHeight)) / 2), width, canvas.Scaled(PillHeight));
            canvas.RoundBox(box, 6, palette.CountBadge, palette.CountBadge);
            for (var i = 0; i < arrows.Length; i++)
            {
                canvas.Icon(arrows[i], new Rectangle(box.X + canvas.Scaled(3) + (i * side), box.Y, side, box.Height), palette.Text, SmallIcon);
            }

            right = box.Left - canvas.Scaled(5);
        }

        return text.Right - right;
    }

    private static void DrawBranch(Canvas canvas, string branch, Rectangle room)
    {
        var inner = canvas.Scaled(5);
        var icon = canvas.Scaled(SmallIcon + 2);
        var pill = new Rectangle(room.X, room.Y + ((room.Height - canvas.Scaled(PillHeight)) / 2), Math.Min(room.Width, canvas.Fonts.Small.Measure(branch) + icon + (2 * inner) + 1), canvas.Scaled(PillHeight));
        if (room.Width < canvas.Scaled(MinPill))
        {
            return;
        }

        canvas.RoundBox(pill, 6, canvas.Palette.Header, canvas.Palette.Header);
        canvas.Icon(Icons.Branch, pill with { X = pill.X + inner, Width = canvas.Scaled(SmallIcon) }, canvas.Palette.SecondaryText, SmallIcon);
        canvas.Fonts.Small.Draw(canvas.Dc, branch, Rectangle.FromLTRB(pill.Left + inner + icon, pill.Top, pill.Right - inner, pill.Bottom), canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    private int IndexOf(string? path) => Rows.ToList().FindIndex(r => r.Repository != null && string.Equals(r.Repository.Path, path, StringComparison.OrdinalIgnoreCase));
}