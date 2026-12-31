using System.Drawing;
using Runnel.Native;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Tests.Native;

public sealed class TextPainterTests
{
    private const uint White = 0xFFFFFFFF;

    [Test]
    public void Measure_Text_IsAsWideAsDrawn([Values(TextPainter.Interface, TextPainter.SemiBold, TextPainter.Code)] string face, [Values(11, 12, 14)] int size, [Values(1, 1.25f, 1.5f)] float scale)
    {
        using var painter = new TextPainter(scale, face, size);
        const string Text = "Version 0.0.0 (x64) (";

        Assert.That(End(painter, $"{Text}|") - End(painter, "|"), Is.EqualTo(painter.Measure(Text)).Within(1));
    }

    [TestCase("a bb ccc", "a bb ccc", 1)]
    [TestCase("a bb ccc", "a bb", 2)]
    [TestCase("a bb\r\n\nccc", "a bb ccc", 3)]
    [TestCase("aaaaaaaaaa", "aaaaa", 2)]
    public void HeightOf_Text_HasALineForEachThatFits(string text, string widest, int lines)
    {
        using var painter = new TextPainter(1, TextPainter.Interface, 12);

        Assert.That(painter.HeightOf(text, painter.Measure(widest)), Is.EqualTo(lines * 18));
    }

    // Measured in pictures of Desktop Plus.
    [TestCase("Publish branch", 0xFFFFFFFFu, 0xFF24292Eu, 259)]
    [TestCase("First commit", 0xFF24292Eu, 0xFFFFFFFFu, 151)]
    public void Draw_Text_HasTheWeightOfDesktopPlus(string text, uint color, uint back, int ink)
    {
        using var painter = new TextPainter(1, TextPainter.SemiBold, 12);
        using var picture = new DibSurface(new Size(200, 30));
        picture.Fill(new Rectangle(0, 0, 200, 30), back);

        painter.Draw(picture.Dc, text, new Rectangle(0, 0, 200, 30), color, DRAW_TEXT_FORMAT.DT_LEFT);

        var drawn = picture.Pixels().ToArray().Sum(p => Enumerable.Range(0, 3).Select(i => 8 * i).Sum(shift => Math.Abs((int)((p >> shift) & 0xFF) - (int)((back >> shift) & 0xFF)))) / 765.0;
        Assert.That(drawn, Is.EqualTo(ink).Within(8));
    }

    // The last column with something in it.
    private static int End(TextPainter painter, string text)
    {
        using var picture = new DibSurface(new Size(600, 40));
        painter.Draw(picture.Dc, text, new Rectangle(0, 0, 600, 40), White, DRAW_TEXT_FORMAT.DT_LEFT);
        var pixels = picture.Pixels().ToArray();
        return Enumerable.Range(0, pixels.Length).Where(i => (pixels[i] & 0x808080) != 0).Max(i => i % 600);
    }
}