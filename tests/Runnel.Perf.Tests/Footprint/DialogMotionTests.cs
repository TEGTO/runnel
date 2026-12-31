using Runnel.Native;
using Runnel.Window;
using System.Diagnostics;
using System.Drawing;

namespace Runnel.Perf.Tests.Footprint;

// As large as a window that fills a screen, with the options in it.
[Category("Footprint")]
public sealed class DialogMotionTests
{
    // The rest of the 16 ms is for showing it.
    private const double MaxMilliseconds = 10;
    private const int Warming = 150;

    [TestCase(true)]
    [TestCase(false)]
    public void Draw_WindowFillsTheScreen_StaysWithinBudget(bool isOpening)
    {
        using var fonts = new Fonts(1.25f);
        using var frame = new DibSurface(new Size(1920, 1150));
        using var motion = new DialogMotion(isOpening) { Full = isOpening ? null : new DibSurface(frame.Size), Box = new Rectangle(585, 70, 750, 1010) };
        motion.KeepBehind(frame);
        var times = new List<double>();
        // The first ones are slower here than in the published exe, which is compiled in advance.
        for (var i = -Warming; i < 60; i++)
        {
            if (i == 0)
            {
                times.Clear();
            }

            var look = DialogMotion.LookAt(isOpening, (i + Warming) % 15 * (isOpening ? 0.016 : 0.0066));
            var start = Stopwatch.GetTimestamp();
            _ = motion.Draw(frame, look, surface => new Canvas(surface, 1.25f, Palette.Light, fonts, null));
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        times.Sort();
        TestContext.Out.WriteLine($"dialog {(isOpening ? "opens" : "closes")}: median {times[30]:0.0} ms, 95% {times[57]:0.0} ms");
        Assert.That(times[57], Is.LessThan(MaxMilliseconds));
    }
}