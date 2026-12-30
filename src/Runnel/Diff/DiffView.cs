using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Diff;

// The changes of one file, old and new in one column. Sizes are for 96 dpi and scale with the window.
internal sealed class DiffView
{
    public const int RowHeight = 20;
    private const int NumberWidth = 50;
    private const int Padding = 10;
    private const int MarkWidth = 20;

    private FileDiff? _diff;

    public RowList Rows { get; } = new();

    // Null shows nothing.
    public FileDiff? Diff
    {
        get => _diff;
        set
        {
            _diff = value;
            Rows.Layout(value?.Lines.Count ?? 0, Rows.RowHeight, Rows.View);
        }
    }

    public void Draw(Canvas canvas, Rectangle area)
    {
        Rows.Layout(_diff?.Lines.Count ?? 0, canvas.Scaled(RowHeight), area.Height);
        if (_diff == null)
        {
            return;
        }

        if (_diff.Note != null)
        {
            canvas.Fonts.Text.Draw(canvas.Dc, _diff.Note, area, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
            return;
        }

        // The first row may be scrolled halfway out.
        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, area.Left, area.Top, area.Right, area.Bottom);
        var (first, last) = Rows.Visible;
        for (var row = first; row <= last; row++)
        {
            var bounds = new Rectangle(area.X, area.Y + Rows.Top(row), area.Width, Rows.RowHeight);
            DrawLine(canvas, _diff, _diff.Lines[row], bounds, area);
        }

        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        canvas.ScrollThumb(Rows, area);
    }

    private static void DrawLine(Canvas canvas, FileDiff diff, DiffLine line, Rectangle bounds, Rectangle area)
    {
        var palette = canvas.Palette;
        var (colors, mark) = line.Kind switch
        {
            DiffLineKind.Added => (palette.Added, "+"),
            DiffLineKind.Deleted => (palette.Deleted, "-"),
            DiffLineKind.Block => (palette.Block, string.Empty),
            DiffLineKind.Unchanged or DiffLineKind.Remark or _ => (new LineColors(palette.Background, palette.DiffGutter), string.Empty),
        };
        var number = canvas.Scaled(NumberWidth);
        var padding = canvas.Scaled(Padding);
        var gutter = bounds with { Width = 2 * number };
        // Straight into the frame: nothing was drawn there before, and this runs for every line of every scrolled frame.
        canvas.Frame.Fill(Rectangle.Intersect(gutter, area), colors.Gutter);
        canvas.Frame.Fill(Rectangle.Intersect(Rectangle.FromLTRB(gutter.Right, bounds.Top, bounds.Right, bounds.Bottom), area), colors.Background);
        DrawNumber(line.OldNumber, gutter.Left);
        DrawNumber(line.NewNumber, gutter.Left + number);

        var color = line.Kind is DiffLineKind.Block or DiffLineKind.Remark ? palette.BlockText : palette.Text;
        var text = Rectangle.FromLTRB(gutter.Right + padding, bounds.Top, bounds.Right, bounds.Bottom);
        canvas.Fonts.Code.DrawCode(canvas.Dc, mark, text, color);
        canvas.Fonts.Code.DrawCode(canvas.Dc, diff.TextOf(line), Rectangle.FromLTRB(text.Left + canvas.Scaled(MarkWidth), text.Top, text.Right, text.Bottom), color);

        void DrawNumber(int value, int left)
        {
            if (value > 0)
            {
                canvas.Fonts.Code.DrawNumber(canvas.Dc, value, new Rectangle(left, bounds.Top, number - (padding / 2), bounds.Height), palette.LineNumber);
            }
        }
    }
}