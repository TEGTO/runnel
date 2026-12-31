using Runnel.Window;

namespace Runnel.Tests.Window;

public sealed class GlideTests
{
    private const double Strength = 38;

    // At 60, 144 and 240 frames per second.
    [Test]
    public void After_AnyFrameRate_GetsThereSoftlyAndExactly([Values(1 / 60.0, 1 / 144.0, 1 / 240.0)] double frame, [Values(100, -100, 1)] int pixels)
    {
        var glide = default(Glide).With(pixels);
        List<int> steps = [];
        while (!glide.IsDone && steps.Count < 1000)
        {
            (glide, var step) = glide.After(frame, Strength);
            steps.Add(step);
        }

        var largest = steps.Max(Math.Abs);
        Assert.That((steps.Sum(), steps.Count * frame < 0.3), Is.EqualTo((pixels, true)));
        // Not the largest at once, as a jump would be.
        Assert.That(Math.Abs(pixels) == 1 || (Math.Abs(steps[0]) < largest && steps.TrueForAll(s => s * pixels >= 0)), Is.True, string.Join(' ', steps));
    }

    [Test]
    public void With_MoreOnTheWay_KeepsItsSpeed()
    {
        var (glide, _) = default(Glide).With(100).After(0.03, Strength);

        Assert.That((glide.With(100).Speed, glide.With(100).Left), Is.EqualTo((glide.Speed, glide.Left + 100)));
        Assert.That(glide.With(-100), Is.EqualTo(new Glide(-100, 0, -100)));
    }
}