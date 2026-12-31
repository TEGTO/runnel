using Runnel.Window;

namespace Runnel.Tests.Window;

public sealed class GlideTests
{
    // At 60, 144 and 240 frames per second.
    [Test]
    public void After_AnyFrameRate_GetsThereExactlyWithASoftStartAndEnd([Values(1 / 60.0, 1 / 144.0, 1 / 240.0)] double frame, [Values(100, -100, 1)] int pixels)
    {
        var glide = default(Glide).With(pixels);
        List<int> steps = [];
        while (!glide.IsDone && steps.Count < 1000)
        {
            (glide, var step) = glide.After(frame);
            steps.Add(step);
        }

        Assert.That((steps.Sum(), steps.Count * frame < 0.3), Is.EqualTo((pixels, true)));
        var middle = Math.Abs(steps[steps.Count / 2]);
        Assert.That((Math.Abs(pixels) == 1 || (middle > Math.Abs(steps[0]) && middle > Math.Abs(steps[^1]))) && steps.TrueForAll(s => s * pixels >= 0), Is.True);
    }

    // Recorded in Desktop Plus, a notch about every 60 ms.
    [Test]
    public void With_MoreOnTheWay_MovesLikeDesktopPlus()
    {
        int[] recorded = [4, 12, 22, 36, 54, 75, 100, 127, 156, 186, 218, 252, 286, 319, 354, 388, 420, 448, 470, 485, 494];
        var (glide, place) = default(Glide).With(100).After(1 / 60.0);
        List<int> places = [];
        for (var frame = 1; frame <= recorded.Length; frame++)
        {
            (glide, var step) = glide.After(1 / 60.0);
            place += step;
            places.Add(place);
            glide = frame is 4 or 8 or 11 or 15 ? glide.With(100) : glide;
        }

        Assert.That(places, Is.EqualTo(recorded).Within(20));
    }

    [Test]
    public void With_TheOtherWay_TurnsAtOnce()
    {
        var (glide, _) = default(Glide).With(100).After(0.03);

        Assert.That(glide.With(-100), Is.EqualTo(default(Glide).With(-100)));
    }
}