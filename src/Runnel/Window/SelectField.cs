using Runnel.Native;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// One of several, of which only the chosen one is shown. Other is a last entry that asks for something that isn't in the list; null from it changes nothing.
internal sealed class SelectField(string label, IReadOnlyList<string> choices, int chosen, Action<Point, IReadOnlyList<MenuItem?>> open, (string Text, Func<string?> Ask)? other = null, bool isHeading = false) : DialogField
{
    private const int TextLeft = 6;
    private const int ArrowWidth = 22;

    private readonly List<string> _choices = [.. choices];
    private PopupHost? _host;
    private Point _below;

    public int Chosen { get; private set; } = chosen;

    public string Value => _choices[Chosen];

    public override void Attach(PopupHost host, Func<int, bool> key) => _host = host;

    public override int Height(Canvas canvas, int width) => canvas.Scaled((isHeading ? HeadingHeight : LineHeight + 3) + BoxHeight);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        if (isHeading)
        {
            DrawHeading(canvas, label, bounds);
        }
        else
        {
            canvas.Fonts.Text.Draw(canvas.Dc, label, bounds with { Height = canvas.Scaled(LineHeight) }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        }

        var box = Rectangle.FromLTRB(bounds.Left, bounds.Bottom - canvas.Scaled(BoxHeight), bounds.Right, bounds.Bottom);
        _below = new Point(box.Left, box.Bottom);
        _ = canvas.Area(box, () =>
        {
            focus();
            Open();
        });
        canvas.Field(box, hasFocus);
        var arrow = box with { X = box.Right - canvas.Scaled(ArrowWidth), Width = canvas.Scaled(ArrowWidth) };
        canvas.Icon(Icons.Open, arrow, canvas.Palette.Text, 14);
        canvas.Fonts.Text.Draw(canvas.Dc, Value, Rectangle.FromLTRB(box.Left + canvas.Scaled(TextLeft), box.Top, arrow.Left, box.Bottom), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Up or Keyboard.Down:
                Chosen = Math.Clamp(Chosen + (key == Keyboard.Down ? 1 : -1), 0, _choices.Count - 1);
                return true;
            case Keyboard.Space:
                Open();
                return true;
            default:
                return false;
        }
    }

    private void Open() => open(_below,
    [
        .. _choices.Select((c, i) => new MenuItem(c.Replace("&", "&&", StringComparison.Ordinal), string.Empty, () => Choose(i), IsChecked: i == Chosen)),
        .. other is var (text, ask) ? [null, new(text, string.Empty, () => Add(ask()))] : Array.Empty<MenuItem?>(),
    ]);

    private void Add(string? answer)
    {
        if (answer != null)
        {
            if (!_choices.Contains(answer))
            {
                _choices.Add(answer);
            }

            Choose(_choices.IndexOf(answer));
        }
    }

    private void Choose(int index)
    {
        Chosen = index;
        _host!.Redraw();
    }
}