using Runnel.Window;

namespace Runnel.Tests.Window;

public sealed class DialogMotionTests
{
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
}