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

    public override bool IsPart => true;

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

    public override void Draw(Canvas canvas, Rectangle window)
    {
        var area = _place();
        var (side, below) = (canvas.Scaled(10), canvas.Scaled(5));
        var panel = new Rectangle(area.Right - canvas.Scaled(FromRight + Width) - (2 * side), area.Y, canvas.Scaled(Width) + (2 * side), canvas.Scaled(Height) + (2 * below));
        // It hangs from the header, so its upper corners aren't seen.
        canvas.Clip = Rectangle.FromLTRB(area.Left, area.Top, area.Right, area.Bottom);
        canvas.RoundBox(Rectangle.FromLTRB(panel.Left, panel.Top - side, panel.Right, panel.Bottom), 6, canvas.Palette.Background, canvas.Palette.Line);
        canvas.Clip = null;
        _ = canvas.Area(panel, Edit.Focus);
        var text = Rectangle.Inflate(panel, -side, -below);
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