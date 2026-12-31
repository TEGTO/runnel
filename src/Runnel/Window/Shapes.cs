using System.Drawing;

namespace Runnel.Window;

internal static class Shapes
{
    // Only inside of the clip, which may be larger than the picture.
    public static void RoundBox(Span<uint> pixels, Size size, Rectangle clip, Rectangle bounds, float radius, float line, uint fill, uint border)
    {
        var seen = Rectangle.Intersect(Rectangle.Intersect(bounds, clip), new Rectangle(Point.Empty, size));
        var corner = (int)MathF.Ceiling(radius);
        var edge = (int)line;
        for (var y = seen.Top; y < seen.Bottom; y++)
        {
            var row = pixels.Slice(y * size.Width, size.Width);
            if (y < bounds.Top + corner || y >= bounds.Bottom - corner)
            {
                for (var x = seen.Left; x < seen.Right; x++)
                {
                    // How far inside of the outline the middle of the pixel is.
                    var inside = Inside(bounds, radius, x + 0.5f, y + 0.5f);
                    var outer = Alpha(inside + 0.5f);
                    row[x] = Strokes.Mix(row[x], Strokes.Mix(border, fill, Alpha(inside - line + 0.5f)), outer);
                }
            }
            else
            {
                row[seen.Left..seen.Right].Fill(border);
                var (left, right) = (Math.Max(seen.Left, bounds.Left + edge), Math.Min(seen.Right, bounds.Right - edge));
                row[left..Math.Max(left, right)].Fill(fill);
            }
        }
    }

    // Cut to a circle. The colours of the picture are multiplied by how solid they are already.
    public static void Picture(Span<uint> pixels, Size size, Rectangle clip, Rectangle bounds, ReadOnlySpan<uint> picture)
    {
        var seen = Rectangle.Intersect(Rectangle.Intersect(bounds, clip), new Rectangle(Point.Empty, size));
        for (var y = seen.Top; y < seen.Bottom; y++)
        {
            var row = pixels.Slice(y * size.Width, size.Width);
            for (var x = seen.Left; x < seen.Right; x++)
            {
                var pixel = picture[((y - bounds.Top) * bounds.Width) + x - bounds.Left];
                var behind = 255 - (pixel >> 24);
                var (red, green, blue) = (Channel(pixel, row[x], 16), Channel(pixel, row[x], 8), Channel(pixel, row[x], 0));
                row[x] = Strokes.Mix(row[x], 0xFF000000 | red | green | blue, Alpha(Inside(bounds, bounds.Width / 2f, x + 0.5f, y + 0.5f) + 0.5f));

                uint Channel(uint front, uint back, int shift) => Math.Min(255, ((front >> shift) & 0xFF) + (((back >> shift) & 0xFF) * behind / 255)) << shift;
            }
        }
    }

    // Towards black.
    public static void Dim(Span<uint> pixels, Size size, Rectangle area, float share)
    {
        var keep = (uint)((1 - share) * 256);
        var seen = Rectangle.Intersect(area, new Rectangle(Point.Empty, size));
        for (var y = seen.Top; y < seen.Bottom; y++)
        {
            var start = y * size.Width;
            for (var i = start + seen.Left; i < start + seen.Right; i++)
            {
                var pixel = pixels[i];
                // Red and blue in one multiplication.
                pixels[i] = 0xFF000000 | ((((pixel & 0xFF00FF) * keep) >> 8) & 0xFF00FF) | ((((pixel & 0xFF00) * keep) >> 8) & 0xFF00);
            }
        }
    }

    private static int Alpha(float share) => (int)(Math.Clamp(share, 0, 1) * 255);

    private static float Inside(Rectangle bounds, float radius, float x, float y)
    {
        var dx = MathF.Max(bounds.Left + radius - x, x - (bounds.Right - radius));
        var dy = MathF.Max(bounds.Top + radius - y, y - (bounds.Bottom - radius));
        var outside = MathF.Sqrt((MathF.Max(dx, 0) * MathF.Max(dx, 0)) + (MathF.Max(dy, 0) * MathF.Max(dy, 0)));
        return radius - outside - MathF.Min(MathF.Max(dx, dy), 0);
    }
}