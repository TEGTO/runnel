using Runnel.Native;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// How far a dialog is: its size as a share of the real one, how much of it can be seen, and how much of the shade behind it.
internal readonly record struct MotionLook(double Scale, double Alpha, double Shade, bool IsDone);

// A dialog that grows into its place, or shrinks and fades. It is drawn once, and that picture is shown in other sizes.
// While it opens, Full belongs to the window; when it closes, the window goes on without that picture.
internal sealed unsafe class DialogMotion(bool isOpening) : IDisposable
{
    private const double OpenSeconds = 0.25;
    private const double CloseSeconds = 0.1;
    // Of the smallest look of Desktop Plus, where nothing is seen any more.
    private const double Gone = 0.01;
    private const int Corner = 6;
    // As far as its shadow is seen.
    private const int Around = 24;

    private DibSurface? _behind;
    private DibSurface? _shown;

    public bool IsOpening => isOpening;

    public DibSurface? Full { get; set; }

    public Rectangle Box { get; set; }

    public static MotionLook LookAt(bool isOpening, double seconds)
    {
        var faded = Math.Clamp(seconds / CloseSeconds, 0, 1);
        var gone = 1 - ((1 - Gone) * Bezier(faded, (0.42, 0), (1, 1)));
        return isOpening
            ? new(0.75 + (0.25 * Bezier(Math.Clamp(seconds / OpenSeconds, 0, 1), (0.175, 0.885), (0.32, 1.275))), 1, Bezier(faded, (0.42, 0), (1, 1)), seconds >= OpenSeconds)
            : new(1 - (0.75 * Bezier(faded, (0.6, -0.28), (0.735, 0.045))), gone, gone, seconds >= CloseSeconds);
    }

    // The curves of style sheets: from 0 to 1, bent by two points.
    public static double Bezier(double at, (double X, double Y) first, (double X, double Y) second)
    {
        var (low, high) = (0.0, 1.0);
        for (var i = 0; i < 24; i++)
        {
            var middle = (low + high) / 2;
            (low, high) = On(middle, first.X, second.X) < at ? (middle, high) : (low, middle);
        }

        return On(high, first.Y, second.Y);

        static double On(double t, double a, double b) => (3 * (1 - t) * (1 - t) * t * a) + (3 * (1 - t) * t * t * b) + (t * t * t);
    }

    // The window as it is without the dialog.
    public void KeepBehind(DibSurface frame)
    {
        _ = PInvoke.GdiFlush();
        if (_behind?.Size != frame.Size)
        {
            _behind?.Dispose();
            _behind = new DibSurface(frame.Size);
        }

        frame.Pixels().CopyTo(_behind.Pixels());
    }

    public DibSurface Draw(DibSurface frame, MotionLook look, Func<DibSurface, Canvas> canvasOn)
    {
        var (behind, full) = isOpening ? (_behind!, frame) : (frame, Full!);
        if (_shown?.Size != frame.Size)
        {
            _shown?.Dispose();
            _shown = new DibSurface(frame.Size);
        }

        behind.Pixels().CopyTo(_shown.Pixels());
        var canvas = canvasOn(_shown);
        canvas.Dim(new Rectangle(Point.Empty, frame.Size), (float)(Dialog.Shade * look.Shade));
        var (width, height) = ((int)(Box.Width * look.Scale), (int)(Box.Height * look.Scale));
        var box = new Rectangle(Box.X + ((Box.Width - width) / 2), Box.Y + ((Box.Height - height) / 2), width, height);
        var area = Rectangle.Intersect(Rectangle.Inflate(box, canvas.Scaled(Around), canvas.Scaled(Around)), new Rectangle(Point.Empty, frame.Size));
        var under = look.Alpha < 1 ? Copy(_shown, area) : [];
        canvas.Panel(box);
        DrawInside(_shown, full, Rectangle.Inflate(box, -1, -1), canvas.Scaled(Corner));
        if (look.Alpha < 1)
        {
            Fade(_shown, area, under, (int)(look.Alpha * 255));
        }

        return _shown;
    }

    public void Dispose()
    {
        _behind?.Dispose();
        _shown?.Dispose();
        if (!isOpening)
        {
            Full?.Dispose();
        }
    }

    private void DrawInside(DibSurface target, DibSurface full, Rectangle place, int corner)
    {
        var from = Rectangle.Inflate(Box, -1, -1);
        var region = PInvoke.CreateRoundRectRgn(place.Left, place.Top, place.Right + 1, place.Bottom + 1, 2 * corner, 2 * corner);
        _ = PInvoke.SelectClipRgn(target.Dc, region);
        // The other ways leave out whole lines of the letters.
        _ = PInvoke.SetStretchBltMode(target.Dc, STRETCH_BLT_MODE.HALFTONE);
        _ = PInvoke.StretchBlt(target.Dc, place.X, place.Y, place.Width, place.Height, full.Dc, from.X, from.Y, from.Width, from.Height, ROP_CODE.SRCCOPY);
        _ = PInvoke.SelectClipRgn(target.Dc, HRGN.Null);
        _ = PInvoke.DeleteObject(region);
        _ = PInvoke.GdiFlush();
    }

    private static uint[] Copy(DibSurface surface, Rectangle area)
    {
        var copy = new uint[area.Width * area.Height];
        for (var y = 0; y < area.Height; y++)
        {
            Row(surface, area, y).CopyTo(copy.AsSpan(y * area.Width));
        }

        return copy;
    }

    private static void Fade(DibSurface surface, Rectangle area, uint[] under, int alpha)
    {
        for (var y = 0; y < area.Height; y++)
        {
            var row = Row(surface, area, y);
            for (var x = 0; x < row.Length; x++)
            {
                row[x] = Strokes.Mix(under[(y * area.Width) + x], row[x], alpha);
            }
        }
    }

    private static Span<uint> Row(DibSurface surface, Rectangle area, int y) => surface.Pixels().Slice(((area.Y + y) * surface.Size.Width) + area.X, area.Width);
}