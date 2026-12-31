using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Native;

// A 32bpp top-down DIB section selected into its own memory DC: GDI draws into it, code reads the pixels directly.
internal sealed unsafe class DibSurface : IDisposable
{
    private readonly HBITMAP _bitmap;
    private readonly HGDIOBJ _previous;
    private readonly void* _bits;
    private readonly int _pixelCount;
    private bool _disposed;

    public DibSurface(Size size)
    {
        Size = size;
        _pixelCount = size.Width * size.Height;
        var info = Describe(size);

        void* bits;
        _bitmap = PInvoke.CreateDIBSection(HDC.Null, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
        if (_bitmap.IsNull)
        {
            throw new InvalidOperationException($"CreateDIBSection failed for {size.Width}x{size.Height}.");
        }

        _bits = bits;
        Dc = PInvoke.CreateCompatibleDC(HDC.Null);
        _previous = PInvoke.SelectObject(Dc, new HGDIOBJ(_bitmap.Value));
    }

    public Size Size { get; }

    public HDC Dc { get; }

    // The span points into GDI memory the GC doesn't track: after Dispose it would be a use-after-free.
    public Span<uint> Pixels()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new(_bits, _pixelCount);
    }

    public void Fill(Rectangle area, uint color)
    {
        var pixels = Pixels();
        var box = Rectangle.Intersect(area, new Rectangle(Point.Empty, Size));
        for (var y = box.Top; y < box.Bottom; y++)
        {
            pixels.Slice((y * Size.Width) + box.Left, box.Width).Fill(color);
        }
    }

    // Up or down within the area. What they leave is as before.
    public void MoveRows(Rectangle area, int by)
    {
        var pixels = Pixels();
        for (var i = 0; i < area.Height - Math.Abs(by); i++)
        {
            var to = by > 0 ? area.Bottom - 1 - i : area.Top + i;
            pixels.Slice(((to - by) * Size.Width) + area.Left, area.Width).CopyTo(pixels[((to * Size.Width) + area.Left)..]);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = PInvoke.SelectObject(Dc, _previous);
        _ = PInvoke.DeleteDC(Dc);
        _ = PInvoke.DeleteObject(new HGDIOBJ(_bitmap.Value));
    }

    private static BITMAPINFO Describe(Size size) => new()
    {
        bmiHeader = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = size.Width,
            biHeight = -size.Height, // negative = top-down rows, so pixel index = y * width + x
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0, // BI_RGB
        },
    };
}