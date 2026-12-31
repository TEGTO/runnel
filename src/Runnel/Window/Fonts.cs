using Runnel.Native;
using System.Drawing;

namespace Runnel.Window;

// The fonts of Desktop Plus, for one scale.
internal sealed class Fonts(float scale) : IDisposable
{
    private const string Light = "Segoe UI Light";
    // Room for the soft edge around an icon.
    private const int IconMargin = 2;

    // By icon, size and where between two pixels it starts. Several dozen are in every frame, and working out their edges each time took a third of it.
    private readonly Dictionary<(PointF[][], float, float, float), (byte[] Covered, int Side)> _icons = [];

    private readonly Dictionary<int, TextPainter> _initials = [];

    public TextPainter Text { get; } = new(scale, TextPainter.Interface, 12);

    public TextPainter Bold { get; } = new(scale, TextPainter.SemiBold, 12);

    // What stands out within other text: heavier than headings, as in a browser.
    public TextPainter Strong { get; } = new(scale, TextPainter.Interface, 12, weight: TextPainter.Heavy);

    public TextPainter Italic { get; } = new(scale, TextPainter.Interface, 12, isItalic: true);

    public TextPainter Small { get; } = new(scale, TextPainter.Interface, 11);

    public TextPainter SmallBold { get; } = new(scale, TextPainter.SemiBold, 11);

    public TextPainter Count { get; } = new(scale, TextPainter.SemiBold, 9);

    public TextPainter Heading { get; } = new(scale, TextPainter.SemiBold, 14);

    public TextPainter Large { get; } = new(scale, Light, 32);

    public TextPainter Huge { get; } = new(scale, Light, 42);

    public TextPainter Code { get; } = new(scale, TextPainter.Code, 11);

    // Of names and places within other text.
    public TextPainter Path { get; } = new(scale, TextPainter.Code, 12);

    // For a circle that is so many pixels wide.
    public TextPainter Initials(int width)
    {
        if (!_initials.TryGetValue(width, out var font))
        {
            _initials[width] = font = new TextPainter(1, TextPainter.SemiBold, width * 0.45f);
        }

        return font;
    }

    // The top left corner may lie between two pixels.
    public void DrawIcon(DibSurface frame, Rectangle clip, PointF[][] icon, PointF at, float side, uint color)
    {
        var (x, y) = ((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y));
        var key = (icon, side, at.X - x, at.Y - y);
        if (!_icons.TryGetValue(key, out var mask))
        {
            var size = side / Icons.Side * scale;
            var pixels = (int)MathF.Ceiling(side * scale) + 1 + (2 * IconMargin);
            var lines = Array.ConvertAll(icon, line => Array.ConvertAll(line, p => new PointF(IconMargin + key.Item3 + (p.X * size), IconMargin + key.Item4 + (p.Y * size))));
            _icons[key] = mask = (Strokes.Mask(lines, Icons.LineWidth * scale, pixels), pixels);
        }

        Strokes.Blend(frame.Pixels(), frame.Size.Width, clip, mask.Covered, new Rectangle(x - IconMargin, y - IconMargin, mask.Side, mask.Side), color);
    }

    public void Dispose()
    {
        foreach (var font in new[] { Text, Bold, Strong, Italic, Small, SmallBold, Count, Heading, Large, Huge, Code, Path }.Concat(_initials.Values))
        {
            font.Dispose();
        }
    }
}