using Runnel.Window;
using System.Drawing;

namespace Runnel.Tests.Window;

public sealed class ShapesTests
{
    private const uint Back = 0xFF102030;
    private const uint Fill = 0xFFFFFFFF;
    private const uint Border = 0xFF00FF00;
    private static readonly Size Size = new(40, 30);

    private uint[] _pixels = null!;

    [SetUp]
    public void SetUp()
    {
        _pixels = new uint[Size.Width * Size.Height];
        Array.Fill(_pixels, Back);
    }

    [Test]
    public void Picture_HalfSolid_IsACircleMixedWithWhatIsBehind()
    {
        // Half of white, already multiplied.
        var picture = Enumerable.Repeat(0x80808080u, 100).ToArray();

        Shapes.Picture(_pixels, Size, new Rectangle(5, 5, 10, 5), new Rectangle(5, 5, 10, 10), picture);

        Assert.That((At(5, 5), At(10, 9), At(10, 10)), Is.EqualTo((Back, 0xFF878F97, Back)));
    }

    [Test]
    public void RoundBox_InsideTheFrame_LeavesOutItsCorners()
    {
        Shapes.RoundBox(_pixels, Size, new Rectangle(Point.Empty, Size), new Rectangle(5, 5, 20, 20), 6, 1, Fill, Border);

        Assert.That((At(5, 5), At(15, 5), At(5, 15), At(24, 15), At(15, 24), At(15, 15), At(25, 15)), Is.EqualTo((Back, Border, Border, Border, Border, Fill, Back)));
    }

    [Test]
    public void RoundBox_ReachingOutOfTheFrame_DrawsWhatIsInside()
    {
        Shapes.RoundBox(_pixels, Size, new Rectangle(Point.Empty, Size), new Rectangle(-10, -10, 100, 30), 6, 1, Fill, Border);

        Assert.That((At(0, 0), At(39, 10), At(20, 19), At(20, 20)), Is.EqualTo((Fill, Fill, Border, Back)));
    }

    [Test]
    public void Dim_PartOfTheFrame_DarkensOnlyThat()
    {
        Shapes.Dim(_pixels, Size, new Rectangle(10, 10, 100, 100), 0.5f);

        Assert.That((At(9, 10), At(10, 10), At(39, 29)), Is.EqualTo((Back, 0xFF081018, 0xFF081018)));
    }

    private uint At(int x, int y) => _pixels[(y * Size.Width) + x];
}