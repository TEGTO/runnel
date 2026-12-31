using System.Drawing;

namespace Runnel.Window;

// The titles of the menus in the title bar.
internal static class MenuBar
{
    private const int Left = 36;
    private const int Padding = 10;
    private const int Height = 27;

    public static readonly IReadOnlyList<string> Titles = ["&File", "&Edit", "&View", "&Repository", "&Branch", "&Help"];

    public static IReadOnlyList<Rectangle> Bounds(Canvas canvas)
    {
        var bounds = new List<Rectangle>();
        var left = canvas.Scaled(Left);
        foreach (var title in Titles)
        {
            var width = canvas.Fonts.Text.Measure(title[1..]) + canvas.Scaled(2 * Padding);
            bounds.Add(new Rectangle(left, 0, width, canvas.Scaled(Height)));
            left += width;
        }

        return bounds;
    }

    public static void Draw(Canvas canvas, int? open, bool showKeys, Action<int>? click = null, int strength = 255)
    {
        var bounds = Bounds(canvas);
        for (var i = 0; i < bounds.Count; i++)
        {
            var index = i;
            var isOver = click != null && canvas.Area(bounds[i], () => click(index));
            var isOpen = i == open;
            if (isOpen || isOver)
            {
                canvas.Fill(bounds[i], isOpen ? canvas.Palette.Menu : Palette.TitleBarHover);
            }

            var usual = isOver ? Palette.White : canvas.Palette.ToolbarText;
            canvas.Fonts.Text.DrawMenuText(canvas.Dc, Titles[i], bounds[i] with { X = bounds[i].X + canvas.Scaled(Padding) }, isOpen ? canvas.Palette.Text : Strokes.Mix(Palette.TitleBar, usual, strength), showKeys);
        }
    }
}