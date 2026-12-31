using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Repositories;

// What Pull all has done, sorted by how it ended.
internal sealed class PullSummary(IReadOnlyList<PullResult> results) : DialogField
{
    private const int MaxRows = 14;
    private const int RowHeight = 22;
    private const int Indent = 12;

    private readonly RowList _rows = new();

    // A heading when Text is null.
    public IReadOnlyList<(string Title, string? Text)> Lines { get; } =
    [
        .. results.GroupBy(r => r.Outcome).OrderBy(g => g.Key).SelectMany(g => g.Select(r => (Path.GetFileName(r.Path), (string?)OneLine(r.Text))).Order().Prepend(($"{TitleOf(g.Key)} ({g.Count()})", null))),
    ];

    public override int Height(Canvas canvas, int width) => (Math.Min(MaxRows, Lines.Count) * canvas.Scaled(RowHeight)) + (2 * canvas.Scaled(6));

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        _ = canvas.Area(bounds, focus);
        canvas.RoundBox(bounds, 6, canvas.Palette.Field, hasFocus ? Palette.Accent : canvas.Palette.FieldBorder);
        var inner = Rectangle.Inflate(bounds, -canvas.Scaled(6), -canvas.Scaled(6));
        var height = canvas.Scaled(RowHeight);
        _rows.Layout(Lines.Count, height, inner.Height);
        var first = (int)Math.Ceiling(_rows.Y / height);
        for (var i = first; i < Math.Min(Lines.Count, first + (inner.Height / height)); i++)
        {
            var row = new Rectangle(inner.X, inner.Y + ((i - first) * height), inner.Width - canvas.Scaled(10), height);
            var (title, text) = Lines[i];
            if (text == null)
            {
                canvas.Fonts.Bold.Draw(canvas.Dc, title, row, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
                continue;
            }

            _ = canvas.Area(new HotArea(row, Tip: text.Length == 0 ? null : text));
            row = Rectangle.FromLTRB(row.Left + canvas.Scaled(Indent), row.Top, row.Right, row.Bottom);
            canvas.Fonts.Text.Draw(canvas.Dc, title, row, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            var left = Math.Min(row.Right, row.Left + canvas.Fonts.Text.Measure(title) + canvas.Scaled(Indent));
            canvas.Fonts.Text.Draw(canvas.Dc, text, Rectangle.FromLTRB(left, row.Top, row.Right, row.Bottom), canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        }

        canvas.ScrollBar(_rows, inner, focus);
    }

    public override bool Key(int key)
    {
        if (key is not (Keyboard.Up or Keyboard.Down))
        {
            return false;
        }

        Scroll(key == Keyboard.Down ? 1 : -1);
        return true;
    }

    public override void Scroll(int rows) => _rows.ScrollTo(_rows.Y + (rows * _rows.RowHeight));

    private static string OneLine(string text) => text.ReplaceLineEndings(" ");

    private static string TitleOf(PullOutcome outcome) => outcome switch
    {
        PullOutcome.Failed => "Failed",
        PullOutcome.Pulled => "Pulled",
        PullOutcome.Skipped => "Skipped",
        _ => "Up to date already",
    };
}