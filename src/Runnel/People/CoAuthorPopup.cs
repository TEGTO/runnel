using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.People;

// Who else has made the next commit: a filter with the authors of the history below it. Place is where the message is typed, which it covers. Sizes are for 96 dpi.
internal sealed class CoAuthorPopup : Popup
{
    private const int Width = 330;
    private const int MostHeight = 300;
    private const int Padding = 10;
    private const int FieldHeight = 25;
    private const int RowHeight = 30;

    private readonly PopupHost _host;
    private readonly Func<Rectangle> _place;
    private readonly Action<Person> _choose;
    private readonly RowList _list = new();
    private IReadOnlyList<Person> _people;
    private int _index;

    public CoAuthorPopup(PopupHost host, IReadOnlyList<Person> people, Func<Rectangle> place, Action<Person> choose)
    {
        (_host, _people, _place, _choose) = (host, people, place, choose);
        Edit = new InlineEdit(host.Window, "Name or email", Key);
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

    public override void Scroll(int rows)
    {
        _list.ScrollTo(_list.Y + (rows * _list.RowHeight));
        _host.Redraw();
    }

    public override void Draw(Canvas canvas, Rectangle window)
    {
        var (palette, place, padding) = (canvas.Palette, _place(), canvas.Scaled(Padding));
        var box = new Rectangle(place.X, place.Bottom - canvas.Scaled(MostHeight), Math.Max(place.Width, canvas.Scaled(Width)), canvas.Scaled(MostHeight));
        _ = canvas.Area(window, _host.Close);
        _ = canvas.Area(new HotArea(box));
        canvas.RoundBox(box, 6, palette.Background, palette.FieldBorder);
        var field = new Rectangle(box.X + padding, box.Y + padding, box.Width - (2 * padding), canvas.Scaled(FieldHeight));
        canvas.Field(field, hasFocus: true);
        _ = canvas.Area(field, Edit.Focus);
        Edit.Place(Rectangle.Inflate(field, -canvas.Scaled(5), 0), canvas.Fonts.Text);
        var line = canvas.Scaled(1);
        var rows = Rectangle.FromLTRB(box.Left + line, field.Bottom + padding, box.Right - line, box.Bottom - canvas.Scaled(6));
        if (Rows.Count == 0)
        {
            canvas.Fonts.Text.DrawLines(canvas.Dc, _people.Count == 0 && Edit.Text.Length == 0 ? "Nobody else was found in the history.\nType a name and an address:\nName <name@example.com>" : "Nobody found.\nAdd somebody new with name and address:\nName <name@example.com>", Rectangle.Inflate(rows, -padding, 0), palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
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
        canvas.Fonts.Small.Draw(canvas.Dc, person.Address, address, index == _index ? palette.Text : palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    // Somebody who isn't in the history can be typed as Git writes it.
    private void Filter()
    {
        var text = Edit.Text.Trim();
        var isNew = Person.Parse(text) is { } typed && typed.Address.Contains('@') && !_people.Any(p => string.Equals(p.Address, typed.Address, StringComparison.OrdinalIgnoreCase));
        Rows = isNew ? [Person.Parse(text)!] : [.. _people.Where(p => p.ToString().Contains(text, StringComparison.OrdinalIgnoreCase))];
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