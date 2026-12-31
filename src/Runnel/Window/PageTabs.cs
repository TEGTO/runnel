using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

internal sealed record Page(string Title, PointF[][] Icon, IReadOnlyList<DialogField> Fields);

// Makes a dialog of several pages, as its only field: the names of the pages stand at the left, the fields of one of them beside it.
internal sealed class PageTabs(IReadOnlyList<Page> pages, int chosen = 0) : DialogField
{
    // Of the column, and of what can be clicked in it.
    public const int Width = 190;
    public const int TabWidth = 150;
    private const int TabHeight = 36;
    private const int Gap = 7;

    private PopupHost? _host;

    public int Chosen { get; private set; } = chosen;

    public IReadOnlyList<Page> Pages => pages;

    public IReadOnlyList<DialogField> Fields => pages[Chosen].Fields;

    public override void Attach(PopupHost host, Func<int, bool> key) => _host = host;

    public override int Height(Canvas canvas, int width) => canvas.Scaled((pages.Count * (TabHeight + Gap)) - Gap);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        var palette = canvas.Palette;
        for (var i = 0; i < pages.Count; i++)
        {
            var page = i;
            var tab = new Rectangle(bounds.X, bounds.Y + (i * canvas.Scaled(TabHeight + Gap)), bounds.Width, canvas.Scaled(TabHeight));
            var isOver = canvas.Area(tab, () =>
            {
                Choose(page);
                focus();
            });
            if (i == Chosen && hasFocus)
            {
                canvas.FocusRing(tab);
            }

            if (i == Chosen || isOver)
            {
                var color = i == Chosen ? Palette.Accent : palette.Hover;
                canvas.RoundBox(tab, 6, color, color);
            }

            var icon = new Rectangle(tab.X + canvas.Scaled(10), tab.Y, canvas.Scaled(Icons.Side), tab.Height);
            canvas.Icon(pages[i].Icon, icon, i == Chosen ? Palette.White : palette.SecondaryText);
            canvas.Fonts.Text.Draw(canvas.Dc, pages[i].Title, Rectangle.FromLTRB(icon.Right + canvas.Scaled(10), tab.Top, tab.Right, tab.Bottom), i == Chosen ? Palette.White : palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        }
    }

    public override bool Key(int key)
    {
        if (key is Keyboard.Up or Keyboard.Down)
        {
            Choose(Math.Clamp(Chosen + (key == Keyboard.Down ? 1 : -1), 0, pages.Count - 1));
        }

        return key is Keyboard.Up or Keyboard.Down;
    }

    private void Choose(int page)
    {
        // Windows of their own, which would stay on top of the next page.
        foreach (var field in Fields)
        {
            field.Edit?.Hide();
        }

        Chosen = page;
        foreach (var field in Fields)
        {
            field.Edit?.ShowAgain();
        }

        _host!.Redraw();
    }
}