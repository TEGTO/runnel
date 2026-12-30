using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Remotes;

internal sealed record SyncChoice(PointF[][] Icon, string Title, string Text, Action Run);

// Behind the arrow of the last button in the toolbar. Sizes are for 96 dpi; Left is where the button begins.
internal sealed class SyncPopup(PopupHost host, IReadOnlyList<SyncChoice> choices, int left) : Popup
{
    private const int Padding = 10;
    private const int TextLeft = 36;
    private const int TitleHeight = 18;
    private const int Gap = 3;

    private int _selected = -1;

    public IReadOnlyList<SyncChoice> Choices => choices;

    public override void Draw(Canvas canvas, Rectangle window)
    {
        var palette = canvas.Palette;
        var top = Toolbar.Bottom(canvas);
        canvas.Dim(Rectangle.FromLTRB(0, top, window.Right, window.Bottom));
        _ = canvas.Area(window, host.Close);
        var row = new Rectangle(canvas.Scaled(left), top, canvas.Scaled(Toolbar.SyncWidth), 0);
        var textWidth = row.Width - canvas.Scaled(TextLeft + Padding);
        for (var i = 0; i < choices.Count; i++)
        {
            var choice = choices[i];
            var textHeight = canvas.Fonts.Text.HeightOf(choice.Text, textWidth);
            row.Height = canvas.Scaled((2 * Padding) + TitleHeight + Gap) + textHeight;
            var isOver = canvas.Area(row, () => Choose(choice));
            canvas.Fill(row, isOver || i == _selected ? palette.Selected : palette.Background);
            canvas.Icon(choice.Icon, new Rectangle(row.X + canvas.Scaled(Padding), row.Y + canvas.Scaled(Padding), canvas.Scaled(Icons.Side), canvas.Scaled(Icons.Side)), palette.Text);
            var text = new Rectangle(row.X + canvas.Scaled(TextLeft), row.Y + canvas.Scaled(Padding), textWidth, canvas.Scaled(TitleHeight));
            canvas.Fonts.Bold.Draw(canvas.Dc, choice.Title, text, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            canvas.Fonts.Text.DrawLines(canvas.Dc, choice.Text, new Rectangle(text.X, text.Bottom + canvas.Scaled(Gap), textWidth, textHeight), palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
            row.Y = row.Bottom;
            canvas.Fill(row with { Y = row.Y - canvas.Scaled(1), Height = canvas.Scaled(1) }, palette.Line);
        }
    }

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Escape:
                host.Close();
                return true;
            case Keyboard.Down or Keyboard.Tab:
                _selected = (_selected + 1) % choices.Count;
                break;
            case Keyboard.Up:
                _selected = (Math.Max(_selected, 0) + choices.Count - 1) % choices.Count;
                break;
            case Keyboard.Enter or Keyboard.Space when _selected >= 0:
                Choose(choices[_selected]);
                return true;
            default:
                return false;
        }

        host.Redraw();
        return true;
    }

    private void Choose(SyncChoice choice)
    {
        host.Close();
        choice.Run();
    }
}