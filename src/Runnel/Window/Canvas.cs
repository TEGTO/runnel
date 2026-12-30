using Runnel.Native;

namespace Runnel.Window;

// What the parts of the window draw with.
internal sealed class Canvas(DibSurface frame, float dpiScale, Palette palette, TextPainter text, TextPainter code)
{
    public DibSurface Frame { get; } = frame;

    public Palette Palette { get; } = palette;

    public TextPainter Text { get; } = text;

    public TextPainter Code { get; } = code;

    public int Scaled(float size) => (int)(size * dpiScale);
}