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

    private double Content => (double)Count * RowHeight;

    public void Layout(int count, int rowHeight, int view)
    {
        var y = Y / RowHeight * rowHeight;
        (Count, RowHeight, View) = (count, rowHeight, view);
        ScrollTo(y);
    }

    public void ScrollTo(double y) => Y = Math.Clamp(y, 0, Math.Max(0, Content - View));

    public int Top(int row) => (int)(((double)row * RowHeight) - Y);

    public int? RowAt(int y) => y >= 0 && y < View && (int)(Y + y) / RowHeight is var row && row < Count ? row : null;

    // The middle of a row in the area of the list, or null when it is not on screen.
    public Point? PlaceOf(int row, Rectangle area) => new Point(area.X + (area.Width / 2), area.Y + Top(row) + (RowHeight / 2)) is var place && row >= 0 && area.Contains(place) ? place : null;

    // Scrolls no further than needed.
    public void Reveal(int row) => ScrollTo(Math.Clamp(Y, ((row + 1.0) * RowHeight) - View, Math.Max(((row + 1.0) * RowHeight) - View, (double)row * RowHeight)));

    public ScrollBar ScrollBar(int minThumb) => new(View, View, Content, Y, minThumb);
}