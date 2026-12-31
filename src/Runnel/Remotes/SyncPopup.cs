using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Remotes;

// Without an icon it is one that could be chosen instead of the current one.
internal sealed record SyncChoice(PointF[][]? Icon, string Title, string Text, Action Run)
{
    // What is lost by it.
    public string? Warning { get; init; }
}

// What a button with an arrow can do, below it. Sizes are for 96 dpi; the height of the place doesn't count.
internal sealed class SyncPopup(PopupHost host, IReadOnlyList<SyncChoice> choices, Func<Canvas, Rectangle> place, bool isOverToolbar, int chosen = -1) : Popup
{
    private const int Padding = 10;
    private const int TextLeft = 36;
    private const int SmallTextLeft = 30;
    private const int TitleHeight = 18;
    private const int Gap = 3;
    private const string WarningTitle = "Warning: ";

    // With the arrow keys or the mouse, whichever was used last.
    private int _selected = chosen;
    private Point? _lastMouse;

    public IReadOnlyList<SyncChoice> Choices => choices;

    public override bool IsInToolbar => isOverToolbar;

    public override void Draw(Canvas canvas, Rectangle window)
    {
        var top = Toolbar.Bottom(canvas);
        if (isOverToolbar)
        {
            canvas.Dim(Rectangle.FromLTRB(0, top, window.Right, window.Bottom));
        }

        _ = canvas.Area(isOverToolbar ? Rectangle.FromLTRB(0, top, window.Right, window.Bottom) : window, host.Close);
        var left = canvas.Scaled(isOverToolbar ? TextLeft : SmallTextLeft);
        var rows = Rows(canvas, left);
        var all = Rectangle.Union(rows[0], rows[^1]);
        if (!isOverToolbar)
        {
            canvas.Panel(Rectangle.Inflate(all, canvas.Scaled(1), canvas.Scaled(1)));
        }

        var hovered = Enumerable.Range(0, choices.Count).Where(i => canvas.Area(rows[i], () => Choose(choices[i]))).Cast<int?>().LastOrDefault();
        if (canvas.Mouse != _lastMouse)
        {
            _selected = hovered ?? (_lastMouse == null ? _selected : -1);
        }

        _lastMouse = canvas.Mouse;
        for (var i = 0; i < choices.Count; i++)
        {
            DrawChoice(canvas, choices[i], rows[i], left, i == _selected);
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

    private List<Rectangle> Rows(Canvas canvas, int left)
    {
        var row = place(canvas) with { Height = 0 };
        var rows = new List<Rectangle>();
        foreach (var choice in choices)
        {
            var width = row.Width - left - canvas.Scaled(Padding);
            var warning = choice.Warning == null ? 0 : canvas.Fonts.Text.HeightOf(WarningTitle + choice.Warning, width) + canvas.Scaled(Gap);
            row = row with { Y = row.Bottom, Height = canvas.Scaled((2 * Padding) + TitleHeight + Gap) + canvas.Fonts.Text.HeightOf(choice.Text, width) + warning };
            rows.Add(row);
        }

        return rows;
    }

    private void DrawChoice(Canvas canvas, SyncChoice choice, Rectangle row, int left, bool isSelected)
    {
        var palette = canvas.Palette;
        var isLit = isSelected && !isOverToolbar;
        var (color, quiet) = isLit ? (Palette.White, Palette.White) : (palette.Text, palette.SecondaryText);
        var rest = isSelected ? palette.Hover : palette.Background;
        canvas.Fill(row, isLit ? Palette.Accent : rest);
        if (choice.Icon != null)
        {
            canvas.Icon(choice.Icon, new Rectangle(row.X + canvas.Scaled(Padding), row.Y + canvas.Scaled(Padding), canvas.Scaled(Icons.Side), canvas.Scaled(Icons.Side)), color);
        }

        var text = new Rectangle(row.X + left, row.Y + canvas.Scaled(Padding), row.Width - left - canvas.Scaled(Padding), canvas.Scaled(TitleHeight));
        canvas.Fonts.Bold.Draw(canvas.Dc, choice.Title, text, color, DRAW_TEXT_FORMAT.DT_LEFT);
        text = Rectangle.FromLTRB(text.Left, text.Bottom + canvas.Scaled(Gap), text.Right, row.Bottom);
        canvas.Fonts.Text.DrawLines(canvas.Dc, choice.Text, text, quiet, DRAW_TEXT_FORMAT.DT_LEFT);
        if (choice.Warning is { } warning)
        {
            text.Y += canvas.Fonts.Text.HeightOf(choice.Text, text.Width) + canvas.Scaled(Gap);
            canvas.Fonts.Text.DrawLines(canvas.Dc, WarningTitle + warning, text, palette.Conflicted, DRAW_TEXT_FORMAT.DT_LEFT);
        }

        canvas.Fill(row with { Y = row.Bottom - canvas.Scaled(1), Height = canvas.Scaled(1) }, palette.Line);
    }

    private void Choose(SyncChoice choice)
    {
        host.Close();
        choice.Run();
        host.Redraw();
    }
}