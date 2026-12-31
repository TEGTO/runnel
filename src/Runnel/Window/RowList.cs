using System.Drawing;

namespace Runnel.Window;

// A scrolled column of rows of the same height, in pixels.
internal sealed class RowList
{
    public int Count { get; private set; }

    public int RowHeight { get; private set; } = 1;

    public int View { get; private set; }

    public double Y { get; private set; }

    public (int First, int Last) Visible => ((int)Y / RowHeight, Math.Min(Count - 1, (int)(Y + View - 1) / RowHeight));

    public bool CanScroll => Content > View;

    private double Content => (double)Count * RowHeight;

    public void Layout(int count, int rowHeight, int view)
    {
        // Dividing and multiplying again would move it by a tiny bit.
        var y = rowHeight == RowHeight ? Y : Y / RowHeight * rowHeight;
        (Count, RowHeight, View) = (count, rowHeight, view);
        ScrollTo(y);
    }

    public void ScrollTo(double y) => Y = Math.Clamp(y, 0, Math.Max(0, Content - View));

    // While something is dragged near its top or bottom: the closer, the faster.
    public void ScrollNear(Rectangle area, int y, int reach)
    {
        var (above, below) = (y - area.Top, area.Bottom - y);
        if (above > 0 && above < reach)
        {
            ScrollTo(Y - ((double)reach * reach / (5 * above)));
        }
        else if (below > 0 && below < reach)
        {
            ScrollTo(Y + ((double)reach * reach / (5 * below)));
        }
    }

    // Where a key moves from a row, or null when it doesn't. Headings can't be chosen.
    public int? Step(int key, int from, int count, Func<int, bool>? canChoose = null)
    {
        var page = Math.Max(1, (View / RowHeight) - 1);
        int? to = key switch
        {
            Keyboard.Up => from - 1,
            Keyboard.Down => from + 1,
            Keyboard.PageUp => from - page,
            Keyboard.PageDown => from + page,
            Keyboard.Home => 0,
            Keyboard.End => count - 1,
            _ => null,
        };
        if (to is not { } wanted || count == 0)
        {
            return null;
        }

        var target = Math.Clamp(wanted, 0, count - 1);
        var rows = Enumerable.Range(0, count).Where(i => canChoose?.Invoke(i) != false);
        // Beyond a heading in the same direction, or back when there is nothing more.
        return target >= from
            ? rows.Cast<int?>().FirstOrDefault(i => i >= target) ?? rows.Cast<int?>().LastOrDefault()
            : rows.Cast<int?>().LastOrDefault(i => i <= target) ?? rows.Cast<int?>().FirstOrDefault();
    }

    public int Top(int row) => (int)(((double)row * RowHeight) - Y);

    public int? RowAt(int y) => y >= 0 && y < View && (int)(Y + y) / RowHeight is var row && row < Count ? row : null;

    // The middle of a row in the area of the list, or null when it is not on screen.
    public Point? PlaceOf(int row, Rectangle area) => new Point(area.X + (area.Width / 2), area.Y + Top(row) + (RowHeight / 2)) is var place && row >= 0 && area.Contains(place) ? place : null;

    // Scrolls no further than needed.
    public void Reveal(int row) => ScrollTo(Math.Clamp(Y, ((row + 1.0) * RowHeight) - View, Math.Max(((row + 1.0) * RowHeight) - View, (double)row * RowHeight)));

    public ScrollBar ScrollBar(int minThumb) => new(View, View, Content, Y, minThumb);
}