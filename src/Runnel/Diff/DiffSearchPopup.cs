using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Diff;

// Looks for text in the diff below it. Sizes are for 96 dpi.
internal sealed class DiffSearchPopup : Popup
{
    private const int Width = 180;
    private const int Height = 25;
    private const int FromRight = 10;
    private const int CountWidth = 65;

    private readonly PopupHost _host;
    private readonly DiffView _diff;
    private readonly Func<Rectangle> _place;

    public DiffSearchPopup(PopupHost host, DiffView diff, Func<Rectangle> place)
    {
        (_host, _diff, _place) = (host, diff, place);
        Edit = new InlineEdit(host.Window, "Search…", Key);
        Edit.Focus();
    }

    public override InlineEdit Edit { get; }

    public override void TextChanged() => _diff.Find(Edit.Text);

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Escape:
                _host.Close();
                return true;
            case Keyboard.Enter:
                _diff.FindNext(isBack: Keyboard.IsDown(Keyboard.Shift));
                return true;
            default:
                return false;
        }
    }

    public override void Scroll(int rows)
    {
        _diff.Rows.ScrollTo(_diff.Rows.Y + (rows * _diff.Rows.RowHeight));
        _host.Redraw();
    }

    public override void Draw(Canvas canvas, Rectangle window)
    {
        var area = _place();
        var box = new Rectangle(area.Right - canvas.Scaled(FromRight + Width), area.Y, canvas.Scaled(Width), canvas.Scaled(Height));
        _ = canvas.Area(window, _host.Close);
        canvas.Field(box, hasFocus: true);
        _ = canvas.Area(box, Edit.Focus);
        var text = Rectangle.Inflate(box, -canvas.Scaled(6), 0);
        if (_diff.Found is { } found)
        {
            canvas.Fonts.Text.Draw(canvas.Dc, found, text, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_RIGHT);
            text.Width -= canvas.Scaled(CountWidth);
        }

        Edit.Place(text, canvas.Fonts.Text);
    }

    protected override void Dispose(bool disposing)
    {
        _diff.Find(string.Empty);
        Edit.Dispose();
        base.Dispose(disposing);
    }
}