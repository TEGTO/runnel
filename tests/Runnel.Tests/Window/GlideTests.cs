using Runnel.Window;

namespace Runnel.Tests.Window;

public sealed class GlideTests
{
    // At 60, 144 and 240 frames per second.
    [Test]
    public void After_AnyFrameRate_GetsThereExactlyAndSlowerAndSlower([Values(1 / 60.0, 1 / 144.0, 1 / 240.0)] double frame, [Values(100, -100, 1)] int pixels)
    {
        var glide = default(Glide).With(pixels);
        List<int> steps = [];
        while (!glide.IsDone && steps.Count < 1000)
        {
            (glide, var step) = glide.After(frame);
            steps.Add(step);
        }

        Assert.That((steps.Sum(), steps.Count * frame < 0.3), Is.EqualTo((pixels, true)));
        Assert.That((Math.Abs(pixels) == 1 || Math.Abs(steps[0]) > Math.Abs(steps[^1])) && steps.TrueForAll(s => s * pixels >= 0), Is.True);
    }

    [Test]
    public void With_MoreOnTheWay_AddsUp()
    {
        var (glide, _) = default(Glide).With(100).After(0.03);

        Assert.That(glide.With(100).Left, Is.EqualTo(glide.Left + 100));
        Assert.That(glide.With(-100), Is.EqualTo(new Glide(-100, -100)));
    }
}