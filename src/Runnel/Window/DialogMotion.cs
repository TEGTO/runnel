using Runnel.Native;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Win32;

namespace Runnel.Window;

// How far a dialog is: its size as a share of the real one, how much of it can be seen, and how much of the shade behind it.
internal readonly record struct MotionLook(double Scale, double Alpha, double Shade, bool IsDone);

// A dialog that grows into its place, or shrinks and fades. It is drawn once, and that picture is shown in other sizes.
// While it opens, Full belongs to the window; when it closes, the window goes on without that picture.
internal sealed class DialogMotion(bool isOpening) : IDisposable
{
    private const double OpenSeconds = 0.25;
    private const double CloseSeconds = 0.1;
    // Of the smallest look of Desktop Plus, where nothing is seen any more.
    private const double Gone = 0.01;
    private const int Corner = 6;
    // As far as its shadow is seen.
    private const int Around = 24;

    private static readonly int Parts = Math.Min(4, Environment.ProcessorCount);

    private DibSurface? _behind;
    private DibSurface? _shown;
    // Of the last frame.
    private float _shade = -1;
    private Rectangle _covered;
    // What the dialog lies over while it fades. Kept, because it is large.
    private uint[] _under = [];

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
            _shade = -1;
        }

        // Before the other threads read it.
        _ = PInvoke.GdiFlush();
        // Only what the dialog covered before, once the shade behind it stays as it is.
        var share = (float)(Dialog.Shade * look.Shade);
        Restore(_shown, behind, share.Equals(_shade) ? _covered : new Rectangle(Point.Empty, frame.Size), share);
        _shade = share;
        var canvas = canvasOn(_shown);
        var (width, height) = ((int)(Box.Width * look.Scale), (int)(Box.Height * look.Scale));
        var box = new Rectangle(Box.X + ((Box.Width - width) / 2), Box.Y + ((Box.Height - height) / 2), width, height);
        _covered = Rectangle.Intersect(Rectangle.Inflate(box, canvas.Scaled(Around), canvas.Scaled(Around)), new Rectangle(Point.Empty, frame.Size));
        if (look.Alpha < 1)
        {
            KeepUnder(_shown, _covered);
        }

        canvas.Panel(box);
        DrawInside(_shown, full, Rectangle.Inflate(box, -1, -1), canvas.Scaled(Corner));
        if (look.Alpha < 1)
        {
            Fade(_shown, _covered, _under, (uint)(look.Alpha * 256));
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

    // The window behind the dialog, darker by that share.
    private static void Restore(DibSurface target, DibSurface behind, Rectangle area, float share)
    {
        var keep = (uint)((1 - share) * 256);
        Together(area.Height, y => Mix(Row(target, area, y), Row(behind, area, y), [], keep));
    }

    // StretchBlt of Windows would do, but its only smooth way takes longer than a frame may.
    private void DrawInside(DibSurface target, DibSurface full, Rectangle place, int corner)
    {
        var from = Rectangle.Intersect(Rectangle.Inflate(Box, -1, -1), new Rectangle(Point.Empty, full.Size));
        if (place.Width <= 0 || place.Height <= 0 || from.Width < 2 || from.Height < 2)
        {
            return;
        }

        var seen = Rectangle.Intersect(place, new Rectangle(Point.Empty, target.Size));
        // Of each column: the left one of the two that it lies between, and how far it is to the right one, of 256.
        var columns = new (int From, uint Share)[seen.Width];
        for (var x = 0; x < columns.Length; x++)
        {
            columns[x] = Between(seen.X - place.X + x, place.Width, from.Width);
        }

        Together(seen.Height, i =>
        {
            Span<uint> line = stackalloc uint[from.Width];
            var y = seen.Top + i;
            var (above, share) = Between(y - place.Top, place.Height, from.Height);
            Mix(line, Row(full, from, above), Row(full, from, above + 1), 256 - share);
            var row = target.Pixels().Slice(y * target.Size.Width, target.Size.Width);
            var inset = Inset(Math.Min(y - place.Top, place.Bottom - 1 - y), corner);
            for (var x = Math.Max(seen.Left, place.Left + inset); x < Math.Min(seen.Right, place.Right - inset); x++)
            {
                var (left, part) = columns[x - seen.Left];
                row[x] = Mix(line[left], line[left + 1], 256 - part);
            }
        });
    }

    // One processor alone needs most of the time between two frames, and all of it while something else runs.
    private static void Together(int count, Action<int> draw) => Parallel.For(0, Parts, part =>
    {
        for (var i = count * part / Parts; i < count * (part + 1) / Parts; i++)
        {
            draw(i);
        }
    });

    private static (int From, uint Share) Between(int at, int length, int all)
    {
        var place = Math.Clamp(((at + 0.5f) * all / length) - 0.5f, 0, all - 1.001f);
        return ((int)place, (uint)((place - (int)place) * 256));
    }

    // How far a round corner leaves out the start of a line.
    private static int Inset(int line, int corner) => line >= corner ? 0 : corner - (int)MathF.Sqrt((corner * corner) - ((corner - line) * (corner - line)));

    private static uint Mix(uint first, uint second, uint keep) => 0xFF000000
        | ((((first & 0xFF00FF) * keep) + ((second & 0xFF00FF) * (256 - keep))) >> 8 & 0xFF00FF)
        | ((((first >> 8) & 0xFF) * keep) + (((second >> 8) & 0xFF) * (256 - keep)) & 0xFF00);

    // The same for a whole line, several pixels at a time. Without a second one, with black.
    private static void Mix(Span<uint> target, ReadOnlySpan<uint> first, ReadOnlySpan<uint> second, uint keep)
    {
        var (odd, middle, solid) = (new Vector<uint>(0xFF00FF), new Vector<uint>(0xFF00), new Vector<uint>(0xFF000000));
        var to = MemoryMarshal.Cast<uint, Vector<uint>>(target);
        var one = MemoryMarshal.Cast<uint, Vector<uint>>(first);
        var other = MemoryMarshal.Cast<uint, Vector<uint>>(second);
        for (var i = 0; i < to.Length; i++)
        {
            var (sides, between) = ((one[i] & odd) * keep, (Vector.ShiftRightLogical(one[i], 8) & odd) * keep);
            if (i < other.Length)
            {
                sides += (other[i] & odd) * (256 - keep);
                between += (Vector.ShiftRightLogical(other[i], 8) & odd) * (256 - keep);
            }

            to[i] = solid | (Vector.ShiftRightLogical(sides, 8) & odd) | (between & middle);
        }

        for (var x = to.Length * Vector<uint>.Count; x < target.Length; x++)
        {
            target[x] = Mix(first[x], second.Length > 0 ? second[x] : 0, keep);
        }
    }

    private void KeepUnder(DibSurface surface, Rectangle area)
    {
        if (_under.Length < area.Width * area.Height)
        {
            _under = new uint[area.Width * area.Height];
        }

        for (var y = 0; y < area.Height; y++)
        {
            Row(surface, area, y).CopyTo(_under.AsSpan(y * area.Width));
        }
    }

    private static void Fade(DibSurface surface, Rectangle area, uint[] under, uint alpha)
    {
        Together(area.Height, y =>
        {
            var row = Row(surface, area, y);
            Mix(row, row, under.AsSpan(y * area.Width, area.Width), alpha);
        });
    }

    private static Span<uint> Row(DibSurface surface, Rectangle area, int y) => surface.Pixels().Slice(((area.Y + y) * surface.Size.Width) + area.X, area.Width);
}