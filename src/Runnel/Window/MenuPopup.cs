using Runnel.Native;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

internal sealed record Menu(string Title, IReadOnlyList<MenuItem?> Items);

// An open menu of the title bar.
internal sealed class MenuPopup(PopupHost host, IReadOnlyList<Menu> menus, int open, bool isByKeyboard) : Popup
{
    private const int RowHeight = 30;
    private const int DividerHeight = 13;
    private const int TextLeft = 20;
    private const int Padding = 10;
    private const int BottomPadding = 5;

    private bool _isByKeyboard = isByKeyboard;
    // The mouse chooses only when it moves: otherwise the arrow keys could not leave what is under it.
    private Point? _lastMouse;
    private Rectangle _pane;

    public int Open { get; private set; } = open;

    // Of the open menu.
    public int? Selected { get; private set; } = isByKeyboard ? 0 : null;

    public override void MouseStays(Point? at) => _lastMouse = at;

    public override bool IsAlone(Rectangle place) => _pane.Contains(place);

    public override void Draw(Canvas canvas, Rectangle window)
    {
        _ = canvas.Area(window, host.Close);
        var titles = MenuBar.Bounds(canvas);
        for (var i = 0; i < titles.Count; i++)
        {
            if (canvas.Area(titles[i], host.Close) && i != Open && canvas.Mouse != _lastMouse)
            {
                Show(i);
            }
        }

        canvas.Dim(Rectangle.FromLTRB(window.Left, titles[Open].Bottom, window.Right, window.Bottom));
        if (!canvas.IsDimmed)
        {
            MenuBar.Draw(canvas, Open, _isByKeyboard);
        }

        var items = menus[Open].Items;
        var text = canvas.Fonts.Text;
        var width = items.Max(i => i == null ? 0 : text.Measure(i.Text.Replace("&", string.Empty, StringComparison.Ordinal)) + text.Measure(i.Keys) + canvas.Scaled(TextLeft + (3 * Padding)));
        var height = items.Sum(i => canvas.Scaled(i == null ? DividerHeight : RowHeight));
        var pane = new Rectangle(titles[Open].Left, titles[Open].Bottom, width, height + canvas.Scaled(BottomPadding));
        _pane = pane;
        // A click beside the items keeps it open.
        _ = canvas.Area(new HotArea(pane));
        canvas.Fill(pane, canvas.Palette.Menu);
        var rows = new List<Rectangle>();
        int? hovered = null;
        foreach (var item in items)
        {
            var (row, index) = (new Rectangle(pane.X, rows.Count == 0 ? pane.Y : rows[^1].Bottom, pane.Width, canvas.Scaled(item == null ? DividerHeight : RowHeight)), rows.Count);
            rows.Add(row);
            if (item != null && canvas.Area(row, () => Run(index)))
            {
                hovered = index;
            }
        }

        // Before the first row is drawn, or the one that was selected would still look like it.
        if (canvas.Mouse != _lastMouse)
        {
            Selected = hovered;
        }

        for (var i = 0; i < items.Count; i++)
        {
            var row = rows[i];
            if (items[i] is { } item)
            {
                DrawItem(canvas, item, row, Selected == i && item.Run != null);
            }
            else
            {
                canvas.Fill(row with { Y = row.Y + (row.Height / 2), Height = canvas.Scaled(1) }, canvas.Palette.MenuLine);
            }
        }

        _lastMouse = canvas.Mouse;
    }

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Escape or Keyboard.Alt or Keyboard.F10:
                host.Close();
                break;
            case Keyboard.Left or Keyboard.Right:
                Show((Open + (key == Keyboard.Left ? menus.Count - 1 : 1)) % menus.Count);
                Selected = 0;
                break;
            case Keyboard.Down or Keyboard.Up:
                Move(key == Keyboard.Down ? 1 : -1);
                break;
            case Keyboard.Enter or Keyboard.Space:
                Run(Selected);
                break;
            // One of the shortcuts, which are written beside the items.
            case var _ when Keyboard.IsDown(Keyboard.Control):
                return false;
            default:
                Run(IndexOfLetter(menus[Open].Items.Select(i => i?.Run == null ? null : i.Text), key));
                break;
        }

        host.Redraw();
        return true;
    }

    // Of the text whose letter after "&" belongs to the key.
    public static int? IndexOfLetter(IEnumerable<string?> texts, int key)
    {
        var found = texts.Select((text, i) => (Text: text, Index: i)).FirstOrDefault(t => t.Text?.IndexOf('&', StringComparison.Ordinal) is >= 0 and var at && char.ToUpperInvariant(t.Text[at + 1]) == key);
        return found.Text == null ? null : found.Index;
    }

    private void DrawItem(Canvas canvas, MenuItem item, Rectangle row, bool isSelected)
    {
        if (isSelected)
        {
            canvas.Fill(row, Palette.Accent);
        }

        var palette = canvas.Palette;
        var color = isSelected ? Palette.White : palette.Text;
        var keys = isSelected ? Palette.White : palette.SecondaryText;
        if (item.Run == null)
        {
            (color, keys) = (Strokes.Mix(palette.Menu, color, 77), Strokes.Mix(palette.Menu, keys, 77));
        }

        var inner = Rectangle.FromLTRB(row.Left + canvas.Scaled(TextLeft), row.Top, row.Right - canvas.Scaled(Padding), row.Bottom);
        canvas.Fonts.Text.DrawMenuText(canvas.Dc, item.Text, inner, color, _isByKeyboard);
        canvas.Fonts.Text.Draw(canvas.Dc, item.Keys, inner, keys, DRAW_TEXT_FORMAT.DT_RIGHT);
    }

    private void Show(int menu)
    {
        (Open, Selected) = (menu, null);
        host.Redraw();
    }

    private void Move(int by)
    {
        _isByKeyboard = true;
        var items = menus[Open].Items;
        var start = Selected ?? (by > 0 ? -1 : items.Count);
        var next = Enumerable.Range(1, items.Count).Select(i => (start + (i * by) + (2 * items.Count)) % items.Count).FirstOrDefault(i => items[i]?.Run != null, -1);
        Selected = next < 0 ? null : next;
    }

    private void Run(int? index)
    {
        if (index is { } chosen && menus[Open].Items[chosen]?.Run is { } run)
        {
            host.Close();
            run();
        }
    }
}