using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.People;

// Who else has made the next commit: the authors of the history who match what is typed, and that itself as somebody new, above the field for that. Place is where that is in the panel. Sizes are for 96 dpi.
internal sealed class CoAuthorPopup : Popup
{
    private const int Width = 330;
    private const int MostHeight = 300;
    private const int Padding = 10;
    private const int Edge = 6;
    private const int HelpHeight = 56;
    private const int RowHeight = 30;
    public const string Hint = "Name or email";

    private readonly PopupHost _host;
    private readonly Func<Rectangle> _place;
    private readonly Action<Person> _choose;
    // The host of the repository.
    private readonly string? _server;
    private readonly RowList _list = new();
    private IReadOnlyList<Person> _people;
    private int _index;
    private bool _hasNew;

    public CoAuthorPopup(PopupHost host, IReadOnlyList<Person> people, Func<Rectangle> place, Action<Person> choose, string? server)
    {
        (_host, _people, _place, _choose, _server) = (host, people, place, choose, server);
        Edit = new InlineEdit(host.Window, Hint, Key);
        Rows = people;
        Edit.Focus();
    }

    public override InlineEdit Edit { get; }

    public IReadOnlyList<Person> Rows { get; private set; }

    // After they were read.
    public void Show(IReadOnlyList<Person> people)
    {
        _people = people;
        Filter();
        _host.Redraw();
    }

    public override void TextChanged()
    {
        _index = 0;
        _list.ScrollTo(0);
        Filter();
        _host.Redraw();
    }

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Escape:
                _host.Close();
                return true;
            case Keyboard.Up or Keyboard.Down:
                _index = Math.Clamp(_index + (key == Keyboard.Down ? 1 : -1), 0, Math.Max(0, Rows.Count - 1));
                _list.Reveal(_index);
                _host.Redraw();
                return true;
            case Keyboard.Enter:
                Choose(_index);
                return true;
            default:
                return false;
        }
    }

    public override void Scroll(int pixels)
    {
        _list.ScrollTo(_list.Y + pixels);
        _host.Redraw();
    }

    public override void Draw(Canvas canvas, Rectangle window)
    {
        var (palette, place, padding) = (canvas.Palette, _place(), canvas.Scaled(Padding));
        var height = canvas.Scaled(Rows.Count == 0 ? HelpHeight : Math.Min(MostHeight, (Rows.Count * RowHeight) + (2 * Edge)));
        var box = new Rectangle(place.X, place.Y - canvas.Scaled(Edge) - height, canvas.Scaled(Width), height);
        _ = canvas.Area(window, _host.Close);
        _ = canvas.Area(new HotArea(box));
        canvas.Panel(box);
        _ = canvas.Area(place, Edit.Return);
        Edit.Place(place, canvas.Fonts.Text);
        var line = canvas.Scaled(1);
        var rows = Rectangle.FromLTRB(box.Left + line, box.Top + canvas.Scaled(Edge), box.Right - line, box.Bottom - canvas.Scaled(Edge));
        if (Rows.Count == 0)
        {
            canvas.Fonts.Text.DrawLines(canvas.Dc, "Nobody else was found in the history.\nType a name, or Name <name@example.com>", Rectangle.Inflate(rows, -padding, 0), palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
            return;
        }

        _list.Layout(Rows.Count, canvas.Scaled(RowHeight), rows.Height);
        var clip = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, rows.Left, rows.Top, rows.Right, rows.Bottom);
        canvas.Clip = rows;
        var (first, last) = _list.Visible;
        for (var i = first; i <= last; i++)
        {
            DrawRow(canvas, i, rows with { Y = rows.Y + _list.Top(i), Height = _list.RowHeight }, rows);
        }

        canvas.Clip = null;
        _ = PInvoke.RestoreDC(canvas.Dc, clip);
        canvas.ScrollBar(_list, rows, _host.Redraw);
    }

    protected override void Dispose(bool disposing)
    {
        Edit.Dispose();
        base.Dispose(disposing);
    }

    private void DrawRow(Canvas canvas, int index, Rectangle row, Rectangle area)
    {
        var (palette, person) = (canvas.Palette, Rows[index]);
        var seen = Rectangle.Intersect(row, area);
        var isOver = canvas.Area(new HotArea(seen, _ =>
        {
            Choose(index);
            return null;
        }, Tip: person.ToString()));
        if (index == _index || isOver)
        {
            canvas.Fill(seen, index == _index ? palette.Selected : palette.Hover);
        }

        var side = canvas.Scaled(Avatars.Side);
        var circle = new Rectangle(row.X + canvas.Scaled(Padding), row.Y + ((row.Height - side) / 2), side, side);
        Avatars.Draw(canvas, person, circle);
        var name = Rectangle.FromLTRB(circle.Right + canvas.Scaled(5), row.Top, row.Right - canvas.Scaled(Padding), row.Bottom);
        canvas.Fonts.Text.Draw(canvas.Dc, person.Name, name, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var address = name with { X = name.X + canvas.Fonts.Text.Measure(person.Name) + canvas.Scaled(8) };
        address.Width = Math.Max(0, name.Right - address.X);
        canvas.Fonts.Small.Draw(canvas.Dc, IsNew(index) && person.Address.Length == 0 ? "Not in the history" : person.Address, address, index == _index ? palette.Text : palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    private bool IsNew(int index) => _hasNew && index == Rows.Count - 1;

    // What was typed comes last, so that Enter takes somebody known first.
    private void Filter()
    {
        var text = Edit.Text.Trim();
        var typed = Person.Typed(text, _server);
        Person[] found = [.. _people.Where(p => p.ToString().Contains(text, StringComparison.OrdinalIgnoreCase))];
        _hasNew = typed != null && !_people.Any(p => string.Equals(p.Name, typed.Name, StringComparison.OrdinalIgnoreCase) || (typed.Address.Length > 0 && string.Equals(p.Address, typed.Address, StringComparison.OrdinalIgnoreCase)));
        Rows = _hasNew ? [.. found, typed!] : found;
        _index = Math.Clamp(_index, 0, Math.Max(0, Rows.Count - 1));
    }

    private void Choose(int index)
    {
        if (index < Rows.Count)
        {
            var person = Rows[index];
            _host.Close();
            _choose(person);
        }
    }
}