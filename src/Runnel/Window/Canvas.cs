using Runnel.Diff;
using Runnel.Native;
using Runnel.People;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// A part of the frame that does something. Points are in the window. Press returns what follows the mouse until the button is released, if anything does.
// Part is for an area that shows by itself what is under the mouse: a number for each place that looks different.
internal sealed record HotArea(Rectangle Bounds, Func<Point, Action<Point>?>? Press = null, Action<Point>? Menu = null, bool IsDivider = false, string? Tip = null, Func<Point, int>? Part = null)
{
    // Where the button was released after Press has returned something.
    public Action<Point>? Drop { get; init; }

    // Where text can be selected.
    public Func<Point, bool>? IsText { get; init; }

    // Instead of one tip for all of it.
    public Func<Point, string?>? TipAt { get; init; }

    // Who made it and when, instead of a text.
    public Func<Point, MadeBy?>? MadeByAt { get; init; }

    // Where the mouse is a hand.
    public Func<Point, bool>? IsHand { get; init; }

    // Whose thumb is moved with it.
    public RowList? Scrolled { get; init; }

    // What that one is about, if it is only a part.
    public Func<Point, Rectangle>? TipFor { get; init; }
}

// What the parts of the window draw with. While drawing they also say what can be clicked; where areas overlap, the later one is on top.
internal sealed class Canvas(DibSurface frame, float dpiScale, Palette palette, Fonts fonts, Point? mouse = null)
{
    public const int TickSide = 13;
    private const int ButtonRadius = 6;
    private const int PanelRadius = 6;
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

    // Of the focused stop, if it has more to do than to be pressed.
    public Func<int, bool>? StopKeys { get; private set; }

    // Which of the stops has the keyboard.
    public int FocusedStop { get; init; }

    // Icons outside of it are cut off, like the text in a clipped Dc.
    public Rectangle? Clip { get; set; }

    // Where the mouse is, or null when what is drawn now lies under something else.
    public Point? Mouse { get; set; } = mouse;

    // The list that is being scrolled with its thumb.
    public RowList? Held { get; init; }

    // Of the people in what is drawn. Null for initials only.
    public Pictures? Pictures { get; init; }

    public int Scaled(float size) => (int)MathF.Round(size * dpiScale);

    public float Unscaled(int pixels) => pixels / dpiScale;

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

    // Only when the button is released there too, so that it can still be thought better of.
    public bool Released(Rectangle bounds, Action click, string? tip = null, bool isLink = false) => Area(new HotArea(bounds, _ => _ => { }, Tip: tip)
    {
        IsHand = _ => isLink,
        Drop = at =>
        {
            if (bounds.Contains(at))
            {
                click();
            }
        },
    });

    // Of a list: pressing only selects it, and it is chosen when the button is released there too.
    public bool Row(Rectangle bounds, Action select, Action choose, Action<Point>? menu = null, string? tip = null) => Area(new HotArea(bounds, _ =>
    {
        select();
        return _ => { };
    }, menu, Tip: tip)
    {
        Drop = at =>
        {
            if (bounds.Contains(at))
            {
                choose();
            }
        },
    });

    public void Fill(Rectangle area, uint color)
    {
        Finish();
        Frame.Fill(area, color);
    }

    public void Icon(PointF[][] icon, Rectangle bounds, uint color, float side = Icons.Side)
    {
        Finish();
        var whole = new Rectangle(Point.Empty, Frame.Size);
        var at = new PointF(bounds.X + ((bounds.Width - (side * dpiScale)) / 2), bounds.Y + ((bounds.Height - (side * dpiScale)) / 2));
        Fonts.DrawIcon(Frame, Rectangle.Intersect(Clip ?? whole, whole), icon, at, side, color);
    }

    // A border of one unit inside the bounds.
    public void RoundBox(Rectangle bounds, float radius, uint fill, uint border)
    {
        Finish();
        Shapes.RoundBox(Frame.Pixels(), Frame.Size, Clip ?? bounds, bounds, radius * dpiScale, MathF.Max(1, MathF.Floor(dpiScale)), fill, border);
    }

    // What lies over the window.
    public void Panel(Rectangle bounds)
    {
        if (IsDimmed)
        {
            // Its shadow and corners let through what lies behind, so drawing them again would make them darker.
            var (corner, line) = (Scaled(PanelRadius), Scaled(1));
            Fill(Rectangle.Inflate(bounds, -corner, -line), Palette.Background);
            Fill(Rectangle.Inflate(bounds, -line, -corner), Palette.Background);
            return;
        }

        Shadow(bounds, 2, 7, Palette.Shadow);
        RoundBox(bounds, PanelRadius, Palette.Background, Palette.Line);
    }

    public void Shadow(Rectangle bounds, float below, float blur, (uint Color, float Share) look)
    {
        Finish();
        bounds.Y += Scaled(below);
        Shapes.Shadow(Frame.Pixels(), Frame.Size, bounds, blur * dpiScale, look.Color, look.Share);
    }

    // In a circle that fills the bounds, which are as large as the picture.
    public void Picture(Rectangle bounds, uint[] picture)
    {
        Finish();
        Shapes.Picture(Frame.Pixels(), Frame.Size, Clip ?? bounds, bounds, picture);
    }

    // How a control shows that it has the keyboard.
    public void FocusRing(Rectangle control)
    {
        // Two pixels wide, and one apart from the control.
        var around = Rectangle.Inflate(control, Scaled(3), Scaled(3));
        RoundBox(around, ButtonRadius + 3, Palette.Background, Palette.Accent);
        RoundBox(Rectangle.Inflate(around, -1, -1), ButtonRadius + 2, Palette.Background, Palette.Accent);
    }

    // Before the control itself is drawn.
    public void FocusStop(Rectangle control, Action press)
    {
        if (FocusStop(press))
        {
            FocusRing(control);
        }
    }

    // Whether it has the keyboard, for a control that shows this in its own way.
    public bool FocusStop(Action press)
    {
        _stops.Add(press);
        return _stops.Count - 1 == FocusedStop;
    }

    public bool FocusStop(Func<int, bool> keys)
    {
        var hasFocus = FocusStop(() => { });
        StopKeys = hasFocus ? keys : StopKeys;
        return hasFocus;
    }

    public void Link(Rectangle bounds, string text, Action click)
    {
        var isOver = Released(bounds, click, isLink: true);
        Fonts.Text.Draw(Dc, text, bounds, Palette.Link, DRAW_TEXT_FORMAT.DT_LEFT);
        if (isOver)
        {
            Fill(new Rectangle(bounds.X, bounds.Y + ((bounds.Height + Fonts.Text.LineHeight) / 2) - Scaled(2), bounds.Width, Scaled(1)), Palette.Link);
        }
    }

    // The box at the left of the row, and the text behind it. The box alone is drawn when there is no text.
    public void Tick(Rectangle row, string text, TickState state, bool hasFocus = false, bool isEnabled = true)
    {
        var side = Scaled(TickSide);
        var box = new Rectangle(row.X, row.Y + ((row.Height - side) / 2), side, side);
        if (hasFocus)
        {
            RoundBox(Rectangle.Inflate(box, Scaled(2), Scaled(2)), 4, Palette.Background, Palette.Accent);
        }

        var (fill, border, mark) = isEnabled ? (Palette.Tick.Fill, Palette.Tick.Fill, Palette.Tick.Mark) : Palette.DisabledTick;
        var off = isEnabled ? Palette.FieldBorder : Faded(Palette.FieldBorder);
        RoundBox(box, 2, state == TickState.Off ? Palette.Tick.Empty : fill, state == TickState.Off ? off : border);
        if (state != TickState.Off)
        {
            Icon(state == TickState.On ? Icons.Tick : Icons.Dash, box, mark, TickSide - 2);
        }

        if (text.Length > 0)
        {
            Fonts.Text.Draw(Dc, text, Rectangle.FromLTRB(box.Right + Scaled(5), row.Top, row.Right, row.Bottom), isEnabled ? Palette.Text : Faded(Palette.Text), DRAW_TEXT_FORMAT.DT_PATH_ELLIPSIS);
        }
    }

    // Returns where it is.
    public Rectangle Radio(Point at, bool isOn, bool hasFocus)
    {
        var dot = new Rectangle(at, new Size(Scaled(TickSide), Scaled(TickSide)));
        if (hasFocus)
        {
            RoundBox(Rectangle.Inflate(dot, Scaled(2), Scaled(2)), (TickSide / 2f) + 2, Palette.Background, Palette.Accent);
        }

        RoundBox(dot, TickSide / 2f, Palette.Field, isOn ? Palette.Accent : Palette.FieldBorder);
        if (isOn)
        {
            RoundBox(Rectangle.Inflate(dot, -Scaled(3), -Scaled(3)), 3.5f, Palette.Accent, Palette.Accent);
        }

        return dot;
    }

    // BoldEnd follows the text and is what gets shortened.
    public void Button(Rectangle bounds, string text, ButtonColors colors, Action click, PointF[][]? icon = null, bool isEnabled = true, bool isIconFirst = false, string? boldEnd = null, string? tip = null)
    {
        var isOver = Released(bounds, click, tip) && isEnabled;
        if (!isEnabled)
        {
            colors = new(Faded(colors.Background), 0, Faded(colors.Border), 0, Faded(colors.Text));
        }

        RoundBox(bounds, ButtonRadius, isOver ? colors.Hover : colors.Background, isOver ? colors.HoverBorder : colors.Border);
        var gap = isIconFirst ? 5 : 3;
        var iconWidth = icon == null ? 0 : Scaled(Icons.Side + gap);
        var textWidth = Fonts.Text.Measure(text);
        var left = Math.Max(bounds.X + Scaled(ButtonRadius), bounds.X + ((bounds.Width - textWidth - (boldEnd == null ? 0 : Fonts.Strong.Measure(boldEnd)) - iconWidth) / 2));
        var textLeft = isIconFirst ? left + iconWidth : left;
        Fonts.Text.Draw(Dc, text, Rectangle.FromLTRB(textLeft, bounds.Top, bounds.Right, bounds.Bottom), colors.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        if (boldEnd != null)
        {
            Fonts.Strong.Draw(Dc, boldEnd, Rectangle.FromLTRB(textLeft + textWidth, bounds.Top, bounds.Right - Scaled(ButtonRadius), bounds.Bottom), colors.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        }

        if (icon != null)
        {
            var iconLeft = isIconFirst ? left : bounds.Right - left + bounds.X - iconWidth;
            Icon(icon, new Rectangle(iconLeft, bounds.Top, isIconFirst ? Scaled(Icons.Side) : iconWidth, bounds.Height), colors.Text);
        }
    }

    private uint Faded(uint color) => Strokes.Mix(Palette.Background, color, 153);

    // Around the edit box of Windows, which has no border of its own. That of a filter is hardly seen.
    public void Field(Rectangle bounds, bool hasFocus, bool isFilter = false)
    {
        if (hasFocus)
        {
            var ring = Strokes.Mix(Palette.Background, Palette.Accent, 64);
            RoundBox(Rectangle.Inflate(bounds, Scaled(1), Scaled(1)), ButtonRadius + 1, ring, ring);
        }

        var border = isFilter ? Palette.Line : Palette.FieldBorder;
        RoundBox(bounds, ButtonRadius, Palette.Field, hasFocus ? Palette.Accent : border);
    }

    // What lies behind is still there from the frame before.
    public bool IsDimmed { get; init; }

    // For what lies behind a dialog or an open list. Share is of black.
    public void Dim(Rectangle area, float? share = null)
    {
        if (IsDimmed)
        {
            return;
        }

        Finish();
        Shapes.Dim(Frame.Pixels(), Frame.Size, area, share ?? Palette.Shade);
    }

    // Of a list: seen only while the mouse is over it.
    public void ScrollBar(RowList rows, Rectangle area, Action redraw)
    {
        if (rows.ScrollBar(Scaled(MinThumb)).Needed)
        {
            if (Held == rows || (Mouse is { } at && area.Contains(at)))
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
            var isOver = Held == rows || (Mouse is { } at && track.Contains(at));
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
        })
        { Scrolled = rows });
    }

    private Rectangle Track(Rectangle area) => Rectangle.FromLTRB(area.Right - Scaled(TrackWidth), area.Top, area.Right, area.Bottom);

    // GDI collects its text and would otherwise put it over pixels that are written directly later.
    private static void Finish() => _ = PInvoke.GdiFlush();
}