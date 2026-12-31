using System.Drawing;

namespace Runnel.Window;

// Polylines on a 16 x 16 grid.
internal static class Icons
{
    public const float Side = 16;
    public const float LineWidth = 1.4f;

    public static readonly PointF[][] Computer = [Box(1.2f, 2, 13.6f, 9), [new(8, 11), new(8, 13.8f)], [new(4.5f, 14), new(11.5f, 14)]];
    public static readonly PointF[][] Branch = [Circle(4, 3.5f, 1.8f), Circle(4, 12.7f, 1.8f), Circle(12, 3.5f, 1.8f), [new(4, 5.3f), new(4, 10.9f)], [new(12, 5.3f), new(12, 6.5f), new(10.8f, 8), new(5.5f, 8), new(4, 9.5f)]];
    public static readonly PointF[][] Down = [[new(4.6f, 6.6f), new(11.4f, 6.6f)], [new(5.8f, 7.6f), new(10.2f, 7.6f)], [new(7, 8.8f), new(9, 8.8f)], [new(7.9f, 9.7f), new(8.1f, 9.7f)]];
    public static readonly PointF[][] Up = [.. Down.Select(line => line.Select(p => new PointF(p.X, Side - p.Y)).ToArray())];
    public static readonly PointF[][] Cross = [[new(4, 4), new(12, 12)], [new(12, 4), new(4, 12)]];
    public static readonly PointF[][] Glass = [Circle(6.8f, 6.8f, 4.6f), [new(10.2f, 10.2f), new(14, 14)]];
    public static readonly PointF[][] Folder = [[new(1.3f, 3.5f), new(1.3f, 13), new(14.7f, 13), new(14.7f, 4.8f), new(7.6f, 4.8f), new(6, 2.7f), new(1.3f, 2.7f), new(1.3f, 4)]];
    public static readonly PointF[][] Folders = [Box(4.5f, 4.5f, 10, 8.5f), [new(1.5f, 10), new(1.5f, 1.8f), new(11, 1.8f)]];
    public static readonly PointF[][] Plus = [[new(3, 8), new(13, 8)], [new(8, 3), new(8, 13)]];
    public static readonly PointF[][] Tick = [[new(3, 8.5f), new(6.5f, 12), new(13.2f, 4.6f)]];
    public static readonly PointF[][] Dash = [[new(3.5f, 8), new(12.5f, 8)]];
    public static readonly PointF[][] List = [[new(5.5f, 3.5f), new(14, 3.5f)], [new(5.5f, 8), new(14, 8)], [new(5.5f, 12.5f), new(14, 12.5f)], [new(2, 3.5f), new(2.6f, 3.5f)], [new(2, 8), new(2.6f, 8)], [new(2, 12.5f), new(2.6f, 12.5f)]];
    public static readonly PointF[][] Open = [[new(4, 6), new(8, 10), new(12, 6)]];
    public static readonly PointF[][] Closed = [[new(6, 4), new(10, 8), new(6, 12)]];
    public static readonly PointF[][] Bulb = [[new(6, 11.5f), new(6, 10.3f), .. Arc(8, 6, 4.4f, 125, 415), new(10, 10.3f), new(10, 11.5f)], [new(6, 12), new(10, 12)], [new(6.8f, 14.5f), new(9.2f, 14.5f)]];
    public static readonly PointF[][] Code = [[new(5, 4), new(1.2f, 8), new(5, 12)], [new(11, 4), new(14.8f, 8), new(11, 12)]];
    public static readonly PointF[][] Warning = [[new(8, 1.8f), new(15, 14), new(1, 14), new(8, 1.8f)], [new(8, 6.3f), new(8, 9.6f)], [new(8, 11.7f), new(8, 11.8f)]];
    public static readonly PointF[][] Stop = [[new(5, 1.2f), new(11, 1.2f), new(14.8f, 5), new(14.8f, 11), new(11, 14.8f), new(5, 14.8f), new(1.2f, 11), new(1.2f, 5), new(5, 1.2f)], [new(8, 4.5f), new(8, 8.6f)], [new(8, 11.2f), new(8, 11.3f)]];
    public static readonly PointF[][] Question = [Circle(8, 8, 6.5f), [.. Arc(8, 6.4f, 1.9f, 180, 405), new(8, 9)], [new(8, 11.2f), new(8, 11.3f)]];
    public static readonly PointF[][] New = [StatusBox, [new(8, 5), new(8, 11)], [new(5, 8), new(11, 8)]];
    public static readonly PointF[][] Modified = [StatusBox, Circle(8, 8, 1.3f), [new(7.6f, 8), new(8.4f, 8)]];
    public static readonly PointF[][] Deleted = [StatusBox, [new(5, 8), new(11, 8)]];
    public static readonly PointF[][] Renamed = [StatusBox, [new(4.6f, 8), new(11.2f, 8)], [new(8.7f, 5.5f), new(11.2f, 8), new(8.7f, 10.5f)]];
    public static readonly PointF[][] Arrow = [[new(2.5f, 8), new(13, 8)], [new(9, 4), new(13, 8), new(9, 12)]];
    public static readonly PointF[][] Commit = [Circle(8, 8, 3), [new(1, 8), new(5, 8)], [new(11, 8), new(15, 8)]];
    public static readonly PointF[][] Trash = [[new(2.5f, 4), new(13.5f, 4)], [new(6, 4), new(6, 2), new(10, 2), new(10, 4)], [new(3.8f, 4), new(4.5f, 14), new(11.5f, 14), new(12.2f, 4)], [new(6.7f, 7), new(6.9f, 11.3f)], [new(9.3f, 7), new(9.1f, 11.3f)]];
    public static readonly PointF[][] ArrowUp = [[new(8, 13.5f), new(8, 3)], [new(3.8f, 7), new(8, 2.8f), new(12.2f, 7)]];
    public static readonly PointF[][] ArrowDown = [.. ArrowUp.Select(line => line.Select(p => new PointF(p.X, Side - p.Y)).ToArray())];
    public static readonly PointF[][] Forced = [[new(8, 14), new(8, 6)], [new(3.8f, 6), new(8, 1.8f), new(12.2f, 6)], [new(3.8f, 9.6f), new(8, 5.4f), new(12.2f, 9.6f)]];
    public static readonly PointF[][] Publish = [[new(8, 10.5f), new(8, 2)], [new(4.8f, 5), new(8, 1.8f), new(11.2f, 5)], [new(1.8f, 10), new(1.8f, 14), new(14.2f, 14), new(14.2f, 10)]];
    public static readonly PointF[][] Merge = [Circle(4, 3.5f, 1.8f), Circle(4, 12.7f, 1.8f), Circle(12, 9, 1.8f), [new(4, 5.3f), new(4, 10.9f)], [new(4, 5.3f), new(5.5f, 7.8f), new(7.8f, 9), new(10.2f, 9)]];
    public static readonly PointF[][] Tag = [[new(2, 2), new(8, 2), new(14, 8), new(8, 14), new(2, 8), new(2, 2)], [new(5, 5), new(5.2f, 5)]];
    public static readonly PointF[][] Sync = [Arc(8, 8, 6, 190, 335), Arc(8, 8, 6, 10, 155), [new(13.8f, 2), new(13.6f, 5.6f), new(10, 5.4f)], [new(2.2f, 14), new(2.4f, 10.4f), new(6, 10.6f)]];
    public static readonly PointF[][] Stash = [Box(0.8f, 0.8f, 10.6f, 10.6f), Circle(6.1f, 6.1f, 1), [new(6, 6.1f), new(6.2f, 6.1f)], [new(13.2f, 3.2f), new(13.2f, 13.2f), new(3.2f, 13.2f)], [new(15.3f, 5.2f), new(15.3f, 15.3f), new(5.2f, 15.3f)]];
    public static readonly PointF[][] Restore = [[new(2.8f, 1.2f), new(10.5f, 1.2f), new(13.6f, 4.3f), new(13.6f, 14.8f), new(2.8f, 14.8f), new(2.8f, 1.2f)], [new(8.2f, 4.2f), new(8.2f, 8.6f)], [new(6, 6.4f), new(10.4f, 6.4f)], [new(6, 11.2f), new(10.4f, 11.2f)]];
    public static readonly PointF[][] Next = [[new(6, 3.5f), new(10.5f, 8), new(6, 12.5f)]];
    public static readonly PointF[][] Pencil = [[new(2, 14), new(2.8f, 10.8f), new(11, 2.6f), new(13.4f, 5), new(5.2f, 13.2f), new(2, 14)], [new(9.3f, 4.3f), new(11.7f, 6.7f)]];
    public static readonly PointF[][] Worktree = [Box(1.3f, 1.5f, 5.4f, 3.6f), Box(9.3f, 6.2f, 5.4f, 3.6f), Box(9.3f, 10.9f, 5.4f, 3.6f), [new(4, 5.1f), new(4, 12.7f), new(9.3f, 12.7f)], [new(4, 8), new(9.3f, 8)]];
    public static readonly PointF[][] Reset = [Arc(8, 8.5f, 5.5f, -150, 130), [new(2.8f, 2.2f), new(3.2f, 5.9f), new(6.9f, 5.6f)]];
    public static readonly PointF[][] AddPerson = [Circle(6, 4.6f, 2.8f), [new(1, 14), new(1.2f, 12), new(2.4f, 10.4f), new(4.2f, 9.6f), new(7.8f, 9.6f), new(9.6f, 10.4f), new(10.8f, 12), new(11, 14)], [new(13, 4.5f), new(13, 9.5f)], [new(10.5f, 7), new(15.5f, 7)]];
    public static readonly PointF[][] Gear = [Circle(8, 8, 2.2f), [.. Enumerable.Range(0, 33).Select(i => Spoke(i))]];
    public static readonly PointF[][] ExpandUp = [[new(8, 9), new(8, 2.5f)], [new(5, 5.3f), new(8, 2.3f), new(11, 5.3f)], .. Dots(12.5f)];
    public static readonly PointF[][] ExpandDown = [.. ExpandUp.Select(line => line.Select(p => new PointF(p.X, Side - p.Y)).ToArray())];
    public static readonly PointF[][] Unfold = [[new(8, 5.5f), new(8, 1.5f)], [new(5.5f, 3.8f), new(8, 1.3f), new(10.5f, 3.8f)], [new(8, 10.5f), new(8, 14.5f)], [new(5.5f, 12.2f), new(8, 14.7f), new(10.5f, 12.2f)], .. Dots(8)];
    public static readonly PointF[][] Fold = [[new(8, 1.5f), new(8, 5.5f)], [new(5.5f, 3.2f), new(8, 5.7f), new(10.5f, 3.2f)], [new(8, 14.5f), new(8, 10.5f)], [new(5.5f, 12.8f), new(8, 10.3f), new(10.5f, 12.8f)], .. Dots(8)];
    public static readonly PointF[][] NoBreak = [[new(14, 4.5f), new(14, 8.5f), new(4, 8.5f)], [new(7, 5.5f), new(4, 8.5f), new(7, 11.5f)]];
    // Runnel's own.
    public static readonly PointF[][] Drop = [[new(8, 1.2f), .. Arc(8, 9.6f, 5, -30, 210), new(8, 1.2f)], Arc(8, 9.6f, 2.4f, 20, 100)];

    // Clockwise around its middle.
    public static PointF[][] Turned(PointF[][] icon, float degrees)
    {
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(degrees));
        return [.. icon.Select(line => line.Select(p => new PointF(8 + ((p.X - 8) * cos) - ((p.Y - 8) * sin), 8 + ((p.X - 8) * sin) + ((p.Y - 8) * cos))).ToArray())];
    }

    public static readonly PointF[][] Person = [Circle(8, 4.8f, 3.3f), [new(2.5f, 14.6f), .. Arc(8, 14, 5.4f, 190, 350), new(13.5f, 14.6f)]];
    public static readonly PointF[][] Brush = [[new(6.2f, 8), new(12.4f, 1.8f), .. Arc(13, 3, 1.4f, -110, 40), new(8, 9.8f)], [new(6.2f, 8), new(8, 9.8f)], [new(6, 8.2f), new(3.4f, 9.2f), new(2.9f, 12), new(1.2f, 13.8f), new(5, 14.4f), new(7.4f, 12.8f), new(7.9f, 10)]];

    public static readonly PointF[][] Repository = [[new(4.5f, 10.8f), new(13.2f, 10.8f)], [new(3.6f, 14.1f), new(2.8f, 12.5f), new(2.8f, 2.6f), new(3.3f, 1.3f), new(4.6f, 0.8f), new(13.2f, 0.8f), new(13.2f, 14.2f), new(11, 14.2f)], [new(2.8f, 12.5f), new(3.3f, 11.3f), new(4.5f, 10.8f)], [new(5.5f, 12.8f), new(5.5f, 15.4f), new(7, 14.4f), new(8.5f, 15.4f), new(8.5f, 12.8f)]];
    // A box with an arrow out of it.
    public static readonly PointF[][] Outside = [[new(6.5f, 2.8f), new(3.6f, 2.8f), new(2.8f, 3.6f), new(2.8f, 12.4f), new(3.6f, 13.2f), new(12.4f, 13.2f), new(13.2f, 12.4f), new(13.2f, 9.5f)], [new(9.8f, 1.8f), new(14.2f, 1.8f), new(14.2f, 6.2f)], [new(14.2f, 1.8f), new(8, 8)]];
    public static readonly PointF[][] CodeFile = [[new(13.2f, 6), new(13.2f, 4.8f), new(9.6f, 0.9f), new(3.8f, 0.9f), new(2.8f, 1.9f), new(2.8f, 14.1f), new(3.8f, 15.1f), new(12.2f, 15.1f), new(13.2f, 14.1f), new(13.2f, 4.8f)], [new(9.4f, 1), new(9.4f, 5), new(13, 5)], [new(6.6f, 7.8f), new(4.9f, 9.8f), new(6.6f, 11.8f)], [new(9.4f, 7.8f), new(11.1f, 9.8f), new(9.4f, 11.8f)]];
    // A box with an arrow into a repository.
    public static readonly PointF[][] Clone = [[new(12.5f, 0.8f), new(4.6f, 0.8f), new(3.3f, 1.3f), new(2.8f, 2.6f), new(2.8f, 12.5f), new(3.6f, 14.1f)], [new(4.5f, 10.8f), new(13.2f, 10.8f), new(13.2f, 14.2f), new(11, 14.2f)], [new(2.8f, 12.5f), new(3.3f, 11.3f), new(4.5f, 10.8f)], [new(5.5f, 12.8f), new(5.5f, 15.4f), new(7, 14.4f), new(8.5f, 15.4f), new(8.5f, 12.8f)], [new(15, 5.2f), new(8.2f, 5.2f)], [new(10.6f, 2.8f), new(8.2f, 5.2f), new(10.6f, 7.6f)]];
    public static readonly PointF[][] OpenGroup = [[new(4, 6), new(12, 6), new(8, 10), new(4, 6)], [new(6, 7), new(10, 7), new(8, 9), new(6, 7)]];
    public static readonly PointF[][] ClosedGroup = [[new(6, 4), new(6, 12), new(10, 8), new(6, 4)], [new(7, 6), new(7, 10), new(9, 8), new(7, 6)]];

    // Of one that goes round, in a second.
    public const int Turns = 36;

    // Kept, because what an icon looks like is worked out only once.
    private static readonly PointF[][][] Spinning = [.. Enumerable.Range(0, Turns).Select(i => Turned(Sync, i * 360f / Turns))];

    // At this moment.
    public static PointF[][] Turning => Spinning[Environment.TickCount64 % 1000 * Turns / 1000];

    private static PointF[][] Dots(float y) => [[new(2, y), new(3.6f, y)], [new(5.6f, y), new(7.2f, y)], [new(9.2f, y), new(10.8f, y)], [new(12.8f, y), new(14, y)]];

    // Eight teeth with four points each.
    private static PointF Spoke(int i)
    {
        var (sin, cos) = MathF.SinCos((i - 0.5f) * MathF.PI / 16);
        var radius = i % 4 < 2 ? 6.8f : 5;
        return new(8 + (radius * cos), 8 + (radius * sin));
    }

    private static PointF[] StatusBox => [new(3, 1.8f), new(13, 1.8f), new(14.2f, 3), new(14.2f, 13), new(13, 14.2f), new(3, 14.2f), new(1.8f, 13), new(1.8f, 3), new(3, 1.8f)];

    private static PointF[] Box(float x, float y, float width, float height) => [new(x, y), new(x + width, y), new(x + width, y + height), new(x, y + height), new(x, y)];

    private static PointF[] Circle(float x, float y, float radius) => Arc(x, y, radius, 0, 360);

    // Degrees, clockwise from the right.
    private static PointF[] Arc(float x, float y, float radius, float from, float to)
    {
        const int Steps = 24;
        return [.. Enumerable.Range(0, Steps + 1).Select(i => float.DegreesToRadians(from + ((to - from) * i / Steps))).Select(a => new PointF(x + (radius * MathF.Cos(a)), y + (radius * MathF.Sin(a))))];
    }
}