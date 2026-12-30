using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Repositories;

internal sealed record RepositoryActions(Action<Repository> Open, Action<Point> ShowAddMenu, Action<Repository, Point> ShowMenu);

// The list below the first button of the toolbar.
internal sealed class RepositoryPopup : Popup
{
    private const int RowHeight = 29;
    private const int Padding = 10;
    private const int FieldHeight = 25;
    private const int AddWidth = 60;
    private const int IconLeft = 13;
    private const int TextLeft = 34;

    private readonly PopupHost _host;
    private readonly RepositoryBook _book;
    private readonly RepositoryActions _actions;
    private readonly string? _current;
    private readonly InlineEdit _filter;
    private readonly RowList _list = new();
    private IReadOnlySet<string> _missing = new HashSet<string>();
    private bool _isPlaced;

    public RepositoryPopup(PopupHost host, RepositoryBook book, string? current, RepositoryActions actions, Func<int, bool> shortcut)
    {
        (_host, _book, _current, _actions) = (host, book, current, actions);
        _filter = new InlineEdit(host.Window, "Filter", key => Key(key) || shortcut(key));
        Rows = RepositoryRows.Build(book.All, string.Empty, current);
        Selected = Math.Max(IndexOf(current), FirstRepository);
        _filter.Focus();
    }

    public override InlineEdit Edit => _filter;

    public IReadOnlyList<RepositoryRow> Rows { get; private set; }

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
        Rows = RepositoryRows.Build(_book.All, _filter.Text, _current);
        Selected = _filter.Text.Length == 0 ? Math.Max(IndexOf(_current), FirstRepository) : FirstRepository;
        _list.ScrollTo(0);
        // Into view again.
        _isPlaced = false;
        _host.Redraw();
    }

    public override void Draw(Canvas canvas, Rectangle window)
    {
        var top = Toolbar.Bottom(canvas);
        var area = new Rectangle(0, top, canvas.Scaled(Width), window.Bottom - top);
        canvas.Dim(Rectangle.FromLTRB(area.Right, top, window.Right, window.Bottom));
        _ = canvas.Area(window, _host.Close);
        _ = canvas.Area(new HotArea(area));
        canvas.Fill(area, canvas.Palette.Background);

        var padding = canvas.Scaled(Padding);
        var add = new Rectangle(area.Right - padding - canvas.Scaled(AddWidth), area.Top + padding, canvas.Scaled(AddWidth), canvas.Scaled(FieldHeight));
        canvas.Button(add, "Add", canvas.Palette.Secondary, () => _actions.ShowAddMenu(new Point(add.Left, add.Bottom)), Icons.Down);
        var field = Rectangle.FromLTRB(area.Left + padding, add.Top, add.Left - padding, add.Bottom);
        canvas.Field(field, hasFocus: true);
        var glass = field with { Width = canvas.Scaled(25) };
        canvas.Icon(Icons.Glass, glass, canvas.Palette.SecondaryText);
        var clear = Rectangle.FromLTRB(field.Right - canvas.Scaled(22), field.Top, field.Right, field.Bottom);
        if (_filter.Text.Length > 0)
        {
            var isOver = canvas.Area(clear, () => _filter.Text = string.Empty);
            canvas.Icon(Icons.Cross, clear, isOver ? canvas.Palette.Text : canvas.Palette.SecondaryText);
        }

        _filter.Place(Rectangle.FromLTRB(glass.Right, field.Top, clear.Left, field.Bottom), canvas.Fonts.Text);
        DrawRows(canvas, Rectangle.FromLTRB(area.Left, field.Bottom + padding, area.Right, area.Bottom));
    }

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Escape:
                _host.Close();
                return true;
            case Keyboard.Up or Keyboard.Down:
                Move(key == Keyboard.Down ? 1 : -1);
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
            canvas.Fonts.Bold.Draw(canvas.Dc, Rows[index].Title, title, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            return;
        }

        var seen = Rectangle.Intersect(row, area);
        var isOver = canvas.Area(new HotArea(seen, _ =>
        {
            _actions.Open(repository);
            return null;
        }, at => _actions.ShowMenu(repository, at), Tip: $"Full name: {repository.Name}\nPath: {repository.Path}"));
        if (index == Selected || isOver)
        {
            canvas.Fill(seen, index == Selected ? palette.Selected : palette.Hover);
        }

        var isMissing = _missing.Contains(repository.Path);
        var icon = new Rectangle(row.X + canvas.Scaled(IconLeft), row.Y, canvas.Scaled(Icons.Side), row.Height);
        canvas.Clip = area;
        canvas.Icon(isMissing ? Icons.Warning : Icons.Computer, icon, palette.Text);
        canvas.Clip = null;

        var text = Rectangle.FromLTRB(row.Left + canvas.Scaled(TextLeft), row.Top, row.Right - canvas.Scaled(15), row.Bottom);
        var prefix = Rows[index].Prefix;
        canvas.Fonts.Text.Draw(canvas.Dc, prefix, text, palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        text.X += canvas.Fonts.Text.Measure(prefix);
        text.Width = row.Right - canvas.Scaled(15) - text.X;
        canvas.Fonts.Text.Draw(canvas.Dc, repository.Name, text, isMissing ? palette.SecondaryText : palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    private void Move(int by)
    {
        for (var i = Selected + by; i >= 0 && i < Rows.Count; i += by)
        {
            if (Rows[i].Repository != null)
            {
                Selected = i;
                // With its heading, if that is just above.
                _list.Reveal(i > 0 && Rows[i - 1].Repository == null ? i - 1 : i);
                _list.Reveal(i);
                break;
            }
        }

        _host.Redraw();
    }

    private int IndexOf(string? path) => Rows.ToList().FindIndex(r => r.Repository != null && string.Equals(r.Repository.Path, path, StringComparison.OrdinalIgnoreCase));
}