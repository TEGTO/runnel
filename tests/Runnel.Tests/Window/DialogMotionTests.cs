using Runnel.Native;
using Runnel.Window;
using System.Drawing;

namespace Runnel.Tests.Window;

public sealed class DialogMotionTests
{
    private const uint Blue = 0xFF0366D6;
    private const uint White = 0xFFFFFFFF;

    [TestCase(0, 0)]
    [TestCase(0.25, 0.4085)]
    [TestCase(0.5, 0.8024)]
    [TestCase(1, 1)]
    public void Bezier_EaseOfStyleSheets_IsTheirCurve(double at, double expected) =>
        Assert.That(DialogMotion.Bezier(at, (0.25, 0.1), (0.25, 1)), Is.EqualTo(expected).Within(0.001));

    [Test]
    public void LookAt_Opening_GrowsBeyondItsSizeAndBack()
    {
        double[] scales = [.. new[] { 0, 0.15, 0.25 }.Select(s => DialogMotion.LookAt(isOpening: true, s).Scale)];

        Assert.That((scales[0], scales[1] > 1, scales[2]), Is.EqualTo((0.75, true, 1.0)).Within(0.0001));
    }

    [Test]
    public void LookAt_Closing_ShrinksAndFades()
    {
        var (start, end) = (DialogMotion.LookAt(isOpening: false, 0), DialogMotion.LookAt(isOpening: false, 0.1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(new[] { start.Scale, start.Alpha, start.Shade }, Is.All.EqualTo(1).Within(0.0001));
            Assert.That((end.Scale, end.IsDone), Is.EqualTo((0.25, true)));
            Assert.That(end.Alpha, Is.EqualTo(0.01).Within(0.0001));
        }
    }

    [Test]
    public void Draw_AtFullSize_IsTheDialogOverADarkerWindow()
    {
        using var fonts = new Fonts(1);
        using var frame = Filled(Blue);
        using var window = Filled(White);
        using var motion = new DialogMotion(isOpening: true) { Box = new Rectangle(50, 40, 101, 80) };
        motion.KeepBehind(window);

        _ = motion.Draw(frame, new MotionLook(0.8, 1, 1, false), CanvasOn);
        var shown = motion.Draw(frame, new MotionLook(1, 1, 1, false), CanvasOn);

        var pixels = shown.Pixels().ToArray();
        var keep = (uint)((1 - Dialog.Shade) * 256) * 255 / 256;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(pixels[(80 * 200) + 100], Is.EqualTo(Blue));
            Assert.That(pixels[(52 * 200) + 53], Is.EqualTo(Blue));
            Assert.That(pixels[199], Is.EqualTo(0xFF000000 | (keep << 16) | (keep << 8) | keep));
        }

        Canvas CanvasOn(DibSurface surface) => new(surface, 1, Palette.Light, fonts, null);
    }

    private static DibSurface Filled(uint color)
    {
        var surface = new DibSurface(new Size(200, 160));
        surface.Fill(new Rectangle(0, 0, 200, 160), color);
        return surface;
    }
}