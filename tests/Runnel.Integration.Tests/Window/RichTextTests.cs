using Runnel.Native;
using Runnel.Window;
using System.Drawing;

namespace Runnel.Integration.Tests.Window;

// On a frame of its own, without a window.
public sealed class RichTextTests
{
    private const string Path = @"C:\a-folder\with-a-long-name\and-another-one\in-it";
    private const int Line = 18;

    private static readonly Palette Look = Palette.Light;
    private static readonly RichStyle Style = new(Look.Text, Look.Text);

    private readonly DibSurface _frame = new(new Size(400, 200));
    private readonly Fonts _fonts = new(1);
    private Canvas _canvas = null!;

    [SetUp]
    public void SetUp()
    {
        _canvas = new Canvas(_frame, 1, Look, _fonts, null);
        _canvas.Fill(new Rectangle(Point.Empty, _frame.Size), Look.Background);
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        _fonts.Dispose();
        _frame.Dispose();
    }

    [Test]
    public void Draw_Name_HasABackgroundOfItsOwn()
    {
        RichText.Draw(_canvas, $"To {RichText.Name("main")}.", new Rectangle(0, 20, 400, Line), Style);
        var start = _fonts.Text.Measure("To") + _fonts.Text.Measure(" ");

        var row = Behind(20 + 1);

        Assert.That((row[0], row[^1]), Is.EqualTo((start, start + _fonts.Path.Measure("main") + 5)).Within(2));
    }

    [Test]
    public void Height_PathLongerThanALine_GoesOnBelow()
    {
        var text = $"At {RichText.Name(Path)}.";

        Assert.That((RichText.HeightOf(_canvas, text, 390), RichText.HeightOf(_canvas, text, 200)), Is.EqualTo((Line * 2, Line * 3)).Or.EqualTo((Line, Line * 3)));
    }

    [Test]
    public void Draw_PathLongerThanALine_StaysWithinIt()
    {
        RichText.Draw(_canvas, $"At {RichText.Name(Path)}.", new Rectangle(0, 20, 150, Line * 4), Style);

        Assert.That(Enumerable.Range(20, Line * 4).SelectMany(Behind).Max(), Is.LessThan(150));
    }

    [Test]
    public void Width_AsteriskInAName_IsAPartOfIt() =>
        Assert.That(RichText.WidthOf(_canvas, RichText.Name("a*b")), Is.EqualTo(_fonts.Path.Measure("a*b") + 7));

    private List<int> Behind(int y) => [.. Enumerable.Range(0, _frame.Size.Width).Where(x => _frame.Pixels()[(y * _frame.Size.Width) + x] == Look.PathBackground)];
}