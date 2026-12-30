using Runnel.Native;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// A part of the frame that does something. Points are in the window. Press returns what follows the mouse until the button is released, if anything does.
internal sealed record HotArea(Rectangle Bounds, Func<Point, Action<Point>?>? Press = null, Action<Point>? Menu = null, bool IsDivider = false, string? Tip = null);

// What the parts of the window draw with. While drawing they also say what can be clicked; where areas overlap, the later one is on top.
internal sealed class Canvas(DibSurface frame, float dpiScale, Palette palette, Fonts fonts, Point? mouse = null)
{
    private const int ButtonRadius = 6;
    private const int TrackWidth = 10;
    private const int ThumbWidth = 4;
    private const int WideThumb = 8;
    private const int MinThumb = 24;

    private readonly List<HotArea> _areas = [];
    private readonly List<Action> _stops = [];

    public DibSurface Frame { get; } = frame;

    public HDC Dc => Frame.Dc;

    public Palette Palette { get; } = palette;

    public Fonts Fonts { get; } = fonts;

    public IReadOnlyList<HotArea> Areas => _areas;

    // What Tab goes through where there is neither a list nor a dialog, in this order.
    public IReadOnlyList<Action> Stops => _stops;

    // Which of the stops has the keyboard.
    public int FocusedStop { get; init; }

    // Icons outside of it are cut off, like the text in a clipped Dc.
    public Rectangle? Clip { get; set; }

    // Where the mouse is, or null when what is drawn now lies under something else.
    public Point? Mouse { get; set; } = mouse;

    public int Scaled(float size) => (int)MathF.Round(size * dpiScale);

    // Returns whether the mouse is over it.
    public bool Area(HotArea area)
    {
        _areas.Add(area);
        return Mouse is { } at && area.Bounds.Contains(at);
    }

    public bool Area(Rectangle bounds, Action click) => Area(new HotArea(bounds, _ =>
    {
        click();
        return null;
    }));

    public void Fill(Rectangle area, uint color)
    {
        Finish();
        Frame.Fill(area, color);
    }

    public void Icon(PointF[][] icon, Rectangle bounds, uint color, float side = Icons.Side)
    {
        Finish();
        var scale = side / Icons.Side * dpiScale;
        var (left, top) = (bounds.X + ((bounds.Width - (side * dpiScale)) / 2), bounds.Y + ((bounds.Height - (side * dpiScale)) / 2));
        foreach (var line in icon)
        {
            Strokes.Draw(Frame.Pixels(), Frame.Size.Width, Clip ?? new Rectangle(Point.Empty, Frame.Size), Array.ConvertAll(line, p => new PointF(left + (p.X * scale), top + (p.Y * scale))), Icons.LineWidth * dpiScale, color);
        }
    }

    // A border of one unit inside the bounds.
    public void RoundBox(Rectangle bounds, float radius, uint fill, uint border)
    {
        Finish();
        Shapes.RoundBox(Frame.Pixels(), Frame.Size, bounds, radius * dpiScale, MathF.Max(1, MathF.Floor(dpiScale)), fill, border);
    }

    // How a control shows that it has the keyboard.
    public void FocusRing(Rectangle control)
    {
        var around = Rectangle.Inflate(control, Scaled(2), Scaled(2));
        RoundBox(around, ButtonRadius + 2, Palette.Background, Palette.Accent);
        RoundBox(Rectangle.Inflate(around, -1, -1), ButtonRadius + 1, Palette.Background, Palette.Accent);
    }

    // Before the control itself is drawn.
    public void FocusStop(Rectangle control, Action press)
    {
        if (_stops.Count == FocusedStop)
        {
            FocusRing(control);
        }

        _stops.Add(press);
    }

    public void Link(Rectangle bounds, string text, Action click)
    {
        var isOver = Area(bounds, click);
        Fonts.Text.Draw(Dc, text, bounds, isOver ? Palette.AccentHover : Palette.Link, DRAW_TEXT_FORMAT.DT_LEFT);
        Fill(new Rectangle(bounds.X, bounds.Y + ((bounds.Height + Fonts.Text.LineHeight) / 2) - Scaled(2), bounds.Width, Scaled(1)), isOver ? Palette.AccentHover : Palette.Link);
    }

    public void Button(Rectangle bounds, string text, ButtonColors colors, Action click, PointF[][]? icon = null, bool isEnabled = true, bool isIconFirst = false)
    {
        var isOver = Area(bounds, click) && isEnabled;
        if (!isEnabled)
        {
            colors = new(Faded(colors.Background), 0, Faded(colors.Border), 0, Faded(colors.Text));
        }

        RoundBox(bounds, ButtonRadius, isOver ? colors.Hover : colors.Background, isOver ? colors.HoverBorder : colors.Border);
        var iconWidth = icon == null ? 0 : Scaled(Icons.Side + 3);
        var left = bounds.X + ((bounds.Width - Fonts.Text.Measure(text) - iconWidth) / 2);
        Fonts.Text.Draw(Dc, text, Rectangle.FromLTRB(Math.Max(bounds.X, isIconFirst ? left + iconWidth : left), bounds.Top, bounds.Right, bounds.Bottom), colors.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        if (icon != null)
        {
            var iconLeft = isIconFirst ? left : bounds.Right - left + bounds.X - iconWidth;
            Icon(icon, Rectangle.FromLTRB(iconLeft, bounds.Top, iconLeft + iconWidth, bounds.Bottom), colors.Text);
        }
    }

    private uint Faded(uint color) => Strokes.Mix(Palette.Background, color, 153);

    // Around the edit box of Windows, which has no border of its own.
    public void Field(Rectangle bounds, bool hasFocus)
    {
        if (hasFocus)
        {
            var ring = Strokes.Mix(Palette.Background, Palette.Accent, 64);
            RoundBox(Rectangle.Inflate(bounds, Scaled(1), Scaled(1)), ButtonRadius + 1, ring, ring);
        }

        RoundBox(bounds, ButtonRadius, Palette.Field, hasFocus ? Palette.Accent : Palette.FieldBorder);
    }

    // For what lies behind a dialog or an open list. Share is of black.
    public void Dim(Rectangle area, float? share = null)
    {
        Finish();
        Shapes.Dim(Frame.Pixels(), Frame.Size, area, share ?? Palette.Shade);
    }

    // Of a list: seen only while the mouse is over it.
    public void ScrollBar(RowList rows, Rectangle area, Action redraw)
    {
        if (rows.ScrollBar(Scaled(MinThumb)).Needed)
        {
            if (Mouse is { } at && area.Contains(at))
            {
                ScrollThumb(rows, area);
            }

            ScrollTrack(rows, area, redraw);
        }
    }

    // Only what is seen of it. For a frame that registers no areas.
    public void ScrollThumb(RowList rows, Rectangle area)
    {
        var bar = rows.ScrollBar(Scaled(MinThumb));
        if (bar.Needed)
        {
            var track = Track(area);
            var isOver = Mouse is { } at && track.Contains(at);
            var width = Scaled(isOver ? WideThumb : ThumbWidth);
            var color = isOver ? Palette.ThumbHover : Palette.Thumb;
            RoundBox(new Rectangle(track.X + ((track.Width - width) / 2), track.Y + bar.ThumbStart, width, bar.ThumbLength), isOver ? WideThumb / 2 : ThumbWidth / 2, color, color);
        }
    }

    // Asks for the thumb only when pressed, because the rows may have changed since.
    public void ScrollTrack(RowList rows, Rectangle area, Action redraw)
    {
        var track = Track(area);
        _ = Area(new HotArea(track, at =>
        {
            var now = rows.ScrollBar(Scaled(MinThumb));
            if (!now.Needed)
            {
                return null;
            }

            var y = at.Y - track.Y;
            // Beside the thumb it jumps there, with the thumb in the middle.
            var grip = y >= now.ThumbStart && y < now.ThumbStart + now.ThumbLength ? y - now.ThumbStart : now.ThumbLength / 2;
            Follow(at);
            return Follow;

            void Follow(Point to)
            {
                rows.ScrollTo(now.PositionFor(to.Y - track.Y - grip));
                redraw();
            }
        }));
    }

    private Rectangle Track(Rectangle area) => Rectangle.FromLTRB(area.Right - Scaled(TrackWidth), area.Top, area.Right, area.Bottom);
    // GDI collects its text and would otherwise put it over pixels that are written directly later.
    private static void Finish() => _ = PInvoke.GdiFlush();
}