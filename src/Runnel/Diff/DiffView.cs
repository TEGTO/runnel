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
    private const int ThumbWidth = 6;
    private const int MinThumb = 24;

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
            canvas.Text.Draw(canvas.Frame.Dc, _diff.Note, area, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_CENTER);
            return;
        }

        // The first row may be scrolled halfway out.
        _ = PInvoke.SaveDC(canvas.Frame.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Frame.Dc, area.Left, area.Top, area.Right, area.Bottom);
        var (first, last) = Rows.Visible;
        for (var row = first; row <= last; row++)
        {
            var bounds = new Rectangle(area.X, area.Y + Rows.Top(row), area.Width, Rows.RowHeight);
            DrawLine(canvas, _diff, _diff.Lines[row], bounds, area);
        }

        _ = PInvoke.RestoreDC(canvas.Frame.Dc, -1);
        DrawScrollBar(canvas, Rows, area);
    }

    public static void DrawScrollBar(Canvas canvas, RowList rows, Rectangle area)
    {
        var bar = rows.ScrollBar(canvas.Scaled(MinThumb));
        if (bar.Needed)
        {
            var width = canvas.Scaled(ThumbWidth);
            _ = PInvoke.GdiFlush(); // or the text below lands on top of it
            canvas.Frame.Fill(new Rectangle(area.Right - width, area.Y + bar.ThumbStart, width, bar.ThumbLength), canvas.Palette.Thumb);
        }
    }

    private static void DrawLine(Canvas canvas, FileDiff diff, DiffLine line, Rectangle bounds, Rectangle area)
    {
        var palette = canvas.Palette;
        var colors = line.Kind switch
        {
            DiffLineKind.Added => palette.Added,
            DiffLineKind.Deleted => palette.Deleted,
            DiffLineKind.Block => palette.Block,
            DiffLineKind.Unchanged or DiffLineKind.Remark or _ => new LineColors(palette.Background, palette.DiffGutter),
        };
        var number = canvas.Scaled(NumberWidth);
        var padding = canvas.Scaled(Padding);
        var gutter = bounds with { Width = 2 * number };
        // The first and last row are only partly visible.
        canvas.Frame.Fill(Rectangle.Intersect(gutter, area), colors.Gutter);
        canvas.Frame.Fill(Rectangle.Intersect(Rectangle.FromLTRB(gutter.Right, bounds.Top, bounds.Right, bounds.Bottom), area), colors.Background);
        DrawNumber(line.OldNumber, gutter.Left);
        DrawNumber(line.NewNumber, gutter.Left + number);

        var isQuiet = line.Kind is DiffLineKind.Block or DiffLineKind.Remark;
        canvas.Code.DrawCode(canvas.Frame.Dc, diff.TextOf(line), Rectangle.FromLTRB(gutter.Right + padding, bounds.Top, bounds.Right, bounds.Bottom), isQuiet ? palette.SecondaryText : palette.Text);

        void DrawNumber(int value, int left)
        {
            if (value > 0)
            {
                canvas.Code.DrawNumber(canvas.Frame.Dc, value, new Rectangle(left, bounds.Top, number - (padding / 2), bounds.Height), palette.SecondaryText);
            }
        }
    }
}