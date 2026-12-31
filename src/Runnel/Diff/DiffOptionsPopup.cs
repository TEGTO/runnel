using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Diff;

// How changes are shown. Below the button, and what is chosen is used at once. Sizes are for 96 dpi.
internal sealed class DiffOptionsPopup(PopupHost host, Rectangle button, Func<DiffOptions> options, Action<DiffOptions> choose) : Popup
{
    private const int Width = 250;
    private const int Padding = 20;
    private const int LineHeight = 18;
    private const int Gap = 10;
    private const string Remark = "Interacting with individual lines or hunks will be disabled while hiding whitespace.";

    // In the order they stand there.
    private static readonly Func<DiffOptions, DiffOptions>[] Changes =
    [
        o => o with { HidesWhitespace = !o.HidesWhitespace },
        o => o with { IsSplit = false },
        o => o with { IsSplit = true },
        o => o with { WrapsLines = !o.WrapsLines },
    ];

    // Of the one with the keyboard. -1 until a key is used.
    private int _focused = -1;

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Escape:
                host.Close();
                return true;
            case Keyboard.Up or Keyboard.Down or Keyboard.Tab:
                var isBack = key == Keyboard.Up || (key == Keyboard.Tab && Keyboard.IsDown(Keyboard.Shift));
                _focused = isBack ? (Math.Max(_focused, 0) + Changes.Length - 1) % Changes.Length : (_focused + 1) % Changes.Length;
                host.Redraw();
                return true;
            case Keyboard.Space or Keyboard.Enter when _focused >= 0:
                choose(Changes[_focused](options()));
                return true;
            default:
                return false;
        }
    }

    public override void Draw(Canvas canvas, Rectangle window)
    {
        var (palette, now, padding, line, gap) = (canvas.Palette, options(), canvas.Scaled(Padding), canvas.Scaled(LineHeight), canvas.Scaled(Gap));
        var width = canvas.Scaled(Width);
        var remark = canvas.Fonts.Small.HeightOf(Remark, width - (2 * padding));
        var height = (2 * padding) + canvas.Scaled(24) + (7 * line) + remark + (6 * gap);
        var box = new Rectangle(Math.Max(0, button.Right - width), button.Bottom, width, height);
        _ = canvas.Area(window, host.Close);
        _ = canvas.Area(new HotArea(box));
        canvas.RoundBox(box, 6, palette.Background, palette.FieldBorder);
        var row = new Rectangle(box.X + padding, box.Y + padding, box.Width - (2 * padding), canvas.Scaled(24));
        canvas.Fonts.Heading.Draw(canvas.Dc, "Diff Options", row, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        row = row with { Y = row.Bottom + gap, Height = line };
        Heading("Whitespace");
        Tick(0, "Hide whitespace changes", now.HidesWhitespace);
        canvas.Fonts.Small.DrawLines(canvas.Dc, Remark, row with { Height = remark }, palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        row.Y += remark + gap;
        Heading("Diff display");
        Radio(1, "Unified", !now.IsSplit);
        Radio(2, "Split", now.IsSplit);
        row.Y += gap / 2;
        Heading("Line wrapping");
        Tick(3, "Wrap lines", now.WrapsLines);

        void Heading(string text)
        {
            canvas.Fonts.Bold.Draw(canvas.Dc, text, row, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            row.Y += line + (gap / 2);
        }

        void Tick(int index, string text, bool isOn)
        {
            _ = canvas.Area(row, () => choose(Changes[index](options())));
            canvas.Tick(row, text, isOn ? TickState.On : TickState.Off, _focused == index);
            row.Y += line + (gap / 2);
        }

        void Radio(int index, string text, bool isOn)
        {
            _ = canvas.Area(row, () => choose(Changes[index](options())));
            var dot = canvas.Radio(new Point(row.X, row.Y + ((row.Height - canvas.Scaled(Canvas.TickSide)) / 2)), isOn, _focused == index);
            canvas.Fonts.Text.Draw(canvas.Dc, text, row with { X = dot.Right + canvas.Scaled(5) }, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            row.Y += line + (gap / 2);
        }
    }
}