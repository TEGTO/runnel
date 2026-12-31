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

    // A blurred box as in a browser. Its middle is left out, because something always lies over it.
    public static void Shadow(Span<uint> pixels, Size size, Rectangle box, float blur, uint color, float share)
    {
        var reach = (int)MathF.Ceiling(blur);
        var seen = Rectangle.Intersect(Rectangle.Inflate(box, reach, reach), new Rectangle(Point.Empty, size));
        var middle = Rectangle.Inflate(box, -Math.Min(reach, box.Width / 2), -Math.Min(reach, box.Height / 2));
        var columns = new float[seen.Width];
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = Covered(box.Left, box.Right, seen.Left + i + 0.5f, blur) * share;
        }

        for (var y = seen.Top; y < seen.Bottom; y++)
        {
            var row = pixels.Slice(y * size.Width, size.Width);
            var covered = Covered(box.Top, box.Bottom, y + 0.5f, blur);
            if (y >= middle.Top && y < middle.Bottom)
            {
                Cover(row, seen.Left, Math.Min(middle.Left, seen.Right), covered);
                Cover(row, Math.Max(middle.Right, seen.Left), seen.Right, covered);
            }
            else
            {
                Cover(row, seen.Left, seen.Right, covered);
            }
        }

        void Cover(Span<uint> row, int from, int to, float covered)
        {
            for (var x = from; x < to; x++)
            {
                row[x] = Strokes.Mix(row[x], color, Alpha(covered * columns[x - seen.Left]));
            }
        }
    }

    // How much of a blurred line is seen at one point.
    private static float Covered(float from, float to, float at, float blur)
    {
        var width = blur / MathF.Sqrt(2);
        return (Erf((at - from) / width) - Erf((at - to) / width)) / 2;
    }

    // The error function, after Abramowitz and Stegun.
    private static float Erf(float x)
    {
        var a = MathF.Abs(x);
        var sum = 1 + (a * (0.278393f + (a * (0.230389f + (a * (0.000972f + (a * 0.078108f)))))));
        return MathF.CopySign(1 - (1 / (sum * sum * sum * sum)), x);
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