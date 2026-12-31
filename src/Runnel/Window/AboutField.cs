using Runnel.Native;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// What Runnel is, all of it in the middle.
internal sealed class AboutField(string version, Action openNotes, IReadOnlyList<(string Text, Action Open)> links) : DialogField
{
    private const int LogoSide = 64;
    private const int LogoTop = 0;
    private const int TitleTop = 74;
    private const int VersionTop = 100;
    private const int LinksTop = 132;
    private const int LinkRow = 24;
    private const string Notes = "release notes";

    public override bool CanFocus => false;

    public override int Height(Canvas canvas, int width) => canvas.Scaled(LinksTop + (links.Count * LinkRow));

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        var (palette, text) = (canvas.Palette, canvas.Fonts.Text);
        var side = canvas.Scaled(LogoSide);
        var logo = new Rectangle(bounds.X + ((bounds.Width - side) / 2), bounds.Y + canvas.Scaled(LogoTop), side, side);
        NativeWindow.DrawApplicationIcon(canvas.Dc, logo);
        canvas.Fonts.Heading.Draw(canvas.Dc, "About Runnel", Row(TitleTop), palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
        var (before, row) = ($"Version {version} (x64) (", Row(VersionTop));
        var x = row.X + ((row.Width - text.Measure($"{before}{Notes})")) / 2);
        text.Draw(canvas.Dc, before, row with { X = x }, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        x += text.Measure(before);
        canvas.Link(row with { X = x, Width = text.Measure(Notes) + 1 }, Notes, openNotes);
        text.Draw(canvas.Dc, ")", row with { X = x + text.Measure(Notes) }, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        for (var i = 0; i < links.Count; i++)
        {
            var (name, open) = links[i];
            var width = text.Measure(name) + 1;
            canvas.Link(Row(LinksTop + (i * LinkRow)) with { X = bounds.X + ((bounds.Width - width) / 2), Width = width }, name, open);
        }

        Rectangle Row(int top) => new(bounds.X, bounds.Y + canvas.Scaled(top), bounds.Width, canvas.Scaled(LineHeight));
    }
}