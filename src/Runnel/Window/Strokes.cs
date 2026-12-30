using System.Buffers;
using System.Drawing;

namespace Runnel.Window;

// Anti-aliased polylines without GDI+ or Direct2D: each pixel blends once, by its distance to the nearest segment.
internal static class Strokes
{
    public static void Draw(Span<uint> pixels, int stride, Rectangle clip, ReadOnlySpan<PointF> points, float width, uint color)
    {
        var box = Around(points, width, clip);
        if (box.Width <= 0 || box.Height <= 0)
        {
            return;
        }

        // Gathered first: neighbouring segments overlap, and blending their soft edges one after another would make them hard.
        var rented = ArrayPool<byte>.Shared.Rent(box.Width * box.Height);
        var covered = rented.AsSpan(0, box.Width * box.Height);
        covered.Clear();
        for (var i = 1; i < points.Length; i++)
        {
            Cover(covered, box, points.Slice(i - 1, 2), width);
        }

        Blend(pixels, stride, box, covered, box, color);
        ArrayPool<byte>.Shared.Return(rented);
    }

    // How much of each pixel of a square the lines cover, to draw them many times.
    public static byte[] Mask(PointF[][] lines, float width, int side)
    {
        var covered = new byte[side * side];
        foreach (var line in lines)
        {
            for (var i = 1; i < line.Length; i++)
            {
                Cover(covered, new Rectangle(0, 0, side, side), line.AsSpan(i - 1, 2), width);
            }
        }

        return covered;
    }

    // Box is where the covered pixels belong. The clip must lie inside of the picture.
    public static void Blend(Span<uint> pixels, int stride, Rectangle clip, ReadOnlySpan<byte> covered, Rectangle box, uint color)
    {
        var seen = Rectangle.Intersect(box, clip);
        for (var y = seen.Top; y < seen.Bottom; y++)
        {
            var row = pixels.Slice((y * stride) + seen.Left, seen.Width);
            var alphas = covered.Slice(((y - box.Top) * box.Width) + seen.Left - box.Left, seen.Width);
            for (var x = 0; x < row.Length; x++)
            {
                if (alphas[x] is > 0 and var alpha)
                {
                    row[x] = Mix(row[x], color, alpha);
                }
            }
        }
    }

    // Only looks at the pixels near the segment, however long the whole line is.
    private static void Cover(Span<byte> covered, Rectangle box, ReadOnlySpan<PointF> segment, float width)
    {
        var near = Around(segment, width, box);
        for (var y = near.Top; y < near.Bottom; y++)
        {
            for (var x = near.Left; x < near.Right; x++)
            {
                var alpha = (byte)(Math.Clamp((width / 2) + 0.5f - Distance(segment[0], segment[1], x + 0.5f, y + 0.5f), 0, 1) * 255);
                ref var pixel = ref covered[((y - box.Top) * box.Width) + x - box.Left];
                pixel = Math.Max(pixel, alpha);
            }
        }
    }

    private static Rectangle Around(ReadOnlySpan<PointF> points, float width, Rectangle clip)
    {
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        foreach (var p in points)
        {
            (left, top) = (MathF.Min(left, p.X), MathF.Min(top, p.Y));
            (right, bottom) = (MathF.Max(right, p.X), MathF.Max(bottom, p.Y));
        }

        var reach = (width / 2) + 1;
        return Rectangle.Intersect(clip, Rectangle.FromLTRB(
            (int)MathF.Floor(left - reach), (int)MathF.Floor(top - reach), (int)MathF.Ceiling(right + reach), (int)MathF.Ceiling(bottom + reach)));
    }

    public static uint Mix(uint under, uint over, int alpha) => 0xFF000000
        | (Channel(under, over, alpha, 16) << 16)
        | (Channel(under, over, alpha, 8) << 8)
        | Channel(under, over, alpha, 0);

    private static uint Channel(uint under, uint over, int alpha, int shift) =>
        (uint)((((int)(under >> shift) & 0xFF) * (255 - alpha)) + (((int)(over >> shift) & 0xFF) * alpha) + 127) / 255;

    private static float Distance(PointF a, PointF b, float x, float y)
    {
        float vx = b.X - a.X, vy = b.Y - a.Y;
        var lengthSquared = (vx * vx) + (vy * vy);
        var t = lengthSquared < 1e-6f ? 0 : Math.Clamp((((x - a.X) * vx) + ((y - a.Y) * vy)) / lengthSquared, 0, 1);
        float ex = x - a.X - (t * vx), ey = y - a.Y - (t * vy);
        return MathF.Sqrt((ex * ex) + (ey * ey));
    }
}