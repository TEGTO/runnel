using Runnel.Window;
using System.Drawing;

namespace Runnel.Tests.Window;

public sealed class TitleBarTests
{
    [TestCase(999, 5, 1f, ExpectedResult = "Close")]
    [TestCase(930, 5, 1f, ExpectedResult = "Maximize")]
    [TestCase(870, 5, 1f, ExpectedResult = "Minimize")]
    [TestCase(861, 5, 1f, ExpectedResult = null)]
    [TestCase(999, 28, 1f, ExpectedResult = null)]
    [TestCase(862, 40, 1.5f, ExpectedResult = "Maximize")]
    public string? ButtonAt_WindowOf1000Pixels_FindsTheButton(int x, int y, float dpiScale) =>
        TitleBar.ButtonAt(new Point(x, y), 1000, dpiScale)?.ToString();
}