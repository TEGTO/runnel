using System.Drawing;

namespace Runnel.Native;

// Size is that of the file; there are fewer pixels when it is a large one. Colours are multiplied by how solid they are.
internal sealed record Picture(Size Size, Size Stored, uint[] Pixels)
{
    // Every new pixel is the average of those it stands for.
    public uint[] Scaled(Size size)
    {
        if (size == Stored)
        {
            return Pixels;
        }

        var scaled = new uint[size.Width * size.Height];
        for (var y = 0; y < size.Height; y++)
        {
            var (top, bottom) = Range(y, size.Height, Stored.Height);
            for (var x = 0; x < size.Width; x++)
            {
                var (left, right) = Range(x, size.Width, Stored.Width);
                scaled[(y * size.Width) + x] = Average(left, top, right, bottom);
            }
        }

        return scaled;
    }

    private static (int From, int To) Range(int at, int count, int all) => ((int)((long)at * all / count), Math.Max((int)((long)at * all / count) + 1, (int)((at + 1L) * all / count)));

    private uint Average(int left, int top, int right, int bottom)
    {
        ulong alpha = 0, red = 0, green = 0, blue = 0;
        for (var y = top; y < bottom; y++)
        {
            foreach (var pixel in Pixels.AsSpan((y * Stored.Width) + left, right - left))
            {
                alpha += pixel >> 24;
                red += (pixel >> 16) & 0xFF;
                green += (pixel >> 8) & 0xFF;
                blue += pixel & 0xFF;
            }
        }

        var count = (ulong)((right - left) * (bottom - top));
        return (uint)(((alpha / count) << 24) | ((red / count) << 16) | ((green / count) << 8) | (blue / count));
    }
}