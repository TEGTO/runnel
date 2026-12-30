using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Diff;

// The changes of one file, old and new in one column. Sizes are for 96 dpi and scale with the window.
internal sealed class DiffView
{
    public const int RowHeight = 20;
    private const int HandleWidth = 16;
    private const int DigitWidth = 10;
    private const int MinDigits = 3;
    private const int TickWidth = 18;
    private const int TickIcon = 12;
    private const int Padding = 10;
    private const int NumberPadding = 5;
    private const int MarkWidth = 20;

    private FileDiff? _diff;
    // Of the longest line number.
    private int _digits;
    // Where the last frame had it: everything, the bar beside the blocks and the line numbers.
    private Rectangle _area;
    private int _handle;
    private int _gutter;

    public RowList Rows { get; } = new();

    // Null shows nothing.
    public FileDiff? Diff
    {
        get => _diff;
        set
        {
            _diff = value;
            _digits = Math.Max(MinDigits, $"{value?.Lines.TakeLast(3).Max(l => (int?)Math.Max(l.OldNumber, l.NewNumber)) ?? 0}".Length);
            Rows.Layout(value?.Lines.Count ?? 0, Rows.RowHeight, Rows.View);
        }
    }

    // Room for ticks beside the numbers, also while there are none.
    public bool HasTicks { get; init; } = true;

    // What will be committed. Null when the lines can't be chosen.
    public LineChoice? Choice { get; set; }

    // Asks for the lines only when pressed, because they may have changed since.
    public HotArea Area(Rectangle area, Action<LineChoice> choose, Action<Point, LineChoice> showMenu)
    {
        return new HotArea(area, Press, Menu, Part: Part);

        // Even for the numbers, odd for the bar.
        int Part(Point at) => PlaceAt(at) is var (line, isHandle) ? (line * 2) + Convert.ToInt32(isHandle) : -1;

        Action<Point>? Press(Point at)
        {
            if (Choice is not { } before || PlaceAt(at) is not var (line, isHandle))
            {
                return null;
            }

            if (isHandle)
            {
                var (first, last) = before.BlockAt(line);
                choose(before.With(first, last, before.StateOf(first, last) != TickState.On));
                return null;
            }

            var isChosen = !before.Has(line);
            Follow(at);
            return Follow;

            void Follow(Point to)
            {
                if (before.Diff == _diff)
                {
                    choose(before.With(line, Math.Clamp((int)(Rows.Y + to.Y - _area.Y) / Rows.RowHeight, 0, Rows.Count - 1), isChosen));
                }
            }
        }

        void Menu(Point at)
        {
            if (Choice is { } choice && PlaceAt(at) is var (line, isHandle))
            {
                var (first, last) = isHandle ? choice.BlockAt(line) : (line, line);
                showMenu(at, LineChoice.Only(choice.Diff, Enumerable.Range(first, last - first + 1)));
            }
        }
    }

    public void Draw(Canvas canvas, Rectangle area)
    {
        Rows.Layout(_diff?.Lines.Count ?? 0, canvas.Scaled(RowHeight), area.Height);
        _area = area;
        if (_diff == null)
        {
            return;
        }

        if (_diff.Note != null)
        {
            canvas.Fonts.Text.Draw(canvas.Dc, _diff.Note, area, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
            return;
        }

        var number = canvas.Scaled((_digits * DigitWidth) + NumberPadding);
        _handle = Choice == null ? 0 : canvas.Scaled(HandleWidth);
        _gutter = (2 * number) + (HasTicks ? canvas.Scaled(TickWidth) : 0);
        var (first, last) = Rows.Visible;
        // Before the first line of text, so the text isn't written out once per row.
        var hovered = canvas.Mouse is { } mouse ? PlaceAt(mouse) : null;
        var hoveredBlock = hovered is { IsHandle: true } place ? Choice!.BlockAt(place.Line) : (hovered?.Line ?? -1, hovered?.Line ?? -1);
        canvas.Clip = area;
        var block = (First: -1, Last: -1, State: TickState.Off);
        for (var row = first; row <= last; row++)
        {
            if (Choice != null && _diff.Lines[row].IsChange && row > block.Last)
            {
                var (start, end) = Choice.BlockAt(row);
                block = (start, end, Choice.StateOf(start, end));
            }

            DrawBack(canvas, row, BoundsOf(row), number, block, row >= hoveredBlock.Item1 && row <= hoveredBlock.Item2);
        }

        canvas.Clip = null;
        // The first row may be scrolled halfway out.
        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, area.Left, area.Top, area.Right, area.Bottom);
        for (var row = first; row <= last; row++)
        {
            DrawText(canvas, _diff.Lines[row], BoundsOf(row), number, Choice?.Has(row) == true);
        }

        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        canvas.ScrollThumb(Rows, area);
    }

    private Rectangle BoundsOf(int row) => new(_area.X, _area.Y + Rows.Top(row), _area.Width, Rows.RowHeight);

    // Null where there is no changed line, and right of the numbers.
    private (int Line, bool IsHandle)? PlaceAt(Point at) =>
        Choice != null && _area.Contains(at) && at.X < _area.X + _handle + _gutter && Rows.RowAt(at.Y - _area.Y) is { } row && _diff!.Lines[row].IsChange ? (row, at.X < _area.X + _handle) : null;

    private static LineColors ColorsOf(Palette palette, DiffLineKind kind) => kind switch
    {
        DiffLineKind.Added => palette.Added,
        DiffLineKind.Deleted => palette.Deleted,
        DiffLineKind.Block => palette.Block,
        DiffLineKind.Unchanged or DiffLineKind.Remark or _ => palette.Unchanged,
    };

    private void DrawBack(Canvas canvas, int row, Rectangle bounds, int number, (int First, int Last, TickState State) block, bool isHovered)
    {
        var palette = canvas.Palette;
        var line = _diff!.Lines[row];
        var colors = ColorsOf(palette, line.Kind);
        var isChosen = Choice?.Has(row) == true;
        var (gutter, edge) = (isChosen, isHovered) switch
        {
            (true, true) => (palette.Chosen.Hover, palette.Chosen.Edge),
            (true, false) => (palette.Chosen.Gutter, palette.Chosen.Edge),
            (false, true) => (colors.Hover, colors.Edge),
            _ => (colors.Gutter, colors.Edge),
        };
        // Straight into the frame: nothing was drawn there before, and this runs for every line of every scrolled frame.
        var numbers = new Rectangle(bounds.X + _handle, bounds.Y, _gutter, bounds.Height);
        var one = canvas.Scaled(1);
        Fill(numbers, gutter);
        Fill(new Rectangle(numbers.Right - number - one, bounds.Y, one, bounds.Height), edge);
        Fill(new Rectangle(numbers.Right - one, bounds.Y, one, bounds.Height), edge);
        Fill(Rectangle.FromLTRB(numbers.Right, bounds.Top, bounds.Right, bounds.Bottom), colors.Background);
        if (_handle > 0)
        {
            var handle = bounds with { Width = _handle };
            var isPart = row >= block.First && row <= block.Last;
            Fill(handle, HandleColor(isPart));
            if (row == block.First && block.State != TickState.Off)
            {
                canvas.Icon(block.State == TickState.On ? Icons.Tick : Icons.Dash, handle, Palette.White, TickIcon);
            }
        }

        if (isChosen)
        {
            canvas.Icon(Icons.Tick, numbers with { Width = canvas.Scaled(MarkWidth) }, palette.Chosen.Text, TickIcon);
        }

        void Fill(Rectangle part, uint color) => canvas.Frame.Fill(Rectangle.Intersect(part, _area), color);

        uint HandleColor(bool isPart)
        {
            if (isPart)
            {
                return block.State == TickState.Off ? palette.EmptyHandle : palette.Chosen.Edge;
            }

            return line.Kind == DiffLineKind.Block ? colors.Gutter : palette.Unchanged.Edge;
        }
    }

    private void DrawText(Canvas canvas, DiffLine line, Rectangle bounds, int number, bool isChosen)
    {
        var palette = canvas.Palette;
        var mark = line.Kind switch
        {
            DiffLineKind.Added => "+",
            DiffLineKind.Deleted => "-",
            _ => string.Empty,
        };
        var right = bounds.X + _handle + _gutter;
        DrawNumber(line.OldNumber, right - number);
        DrawNumber(line.NewNumber, right);
        var color = line.Kind is DiffLineKind.Block or DiffLineKind.Remark ? palette.BlockText : palette.Text;
        var text = Rectangle.FromLTRB(right + canvas.Scaled(Padding), bounds.Top, bounds.Right, bounds.Bottom);
        canvas.Fonts.Code.DrawCode(canvas.Dc, mark, text, color);
        canvas.Fonts.Code.DrawCode(canvas.Dc, _diff!.TextOf(line), Rectangle.FromLTRB(text.Left + canvas.Scaled(MarkWidth), text.Top, text.Right, text.Bottom), color);

        void DrawNumber(int value, int end)
        {
            if (value > 0)
            {
                canvas.Fonts.Code.DrawNumber(canvas.Dc, value, new Rectangle(end - number, bounds.Top, number - canvas.Scaled(NumberPadding), bounds.Height), isChosen ? palette.Chosen.Text : palette.LineNumber);
            }
        }
    }
}