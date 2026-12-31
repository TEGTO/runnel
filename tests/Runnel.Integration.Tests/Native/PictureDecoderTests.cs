using Runnel.Native;

namespace Runnel.Integration.Tests.Native;

public sealed class PictureDecoderTests
{
    // 8 x 8 pixels, all of them 0xC81E3C.
    public const string Red = "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAIAAABLbSncAAAAFUlEQVR42mM8IWfDgA0wMeAAg1MCAOfgATIxMbZbAAAAAElFTkSuQmCC";

    [Test]
    public void Decode_Picture_IsInTheWantedSize()
    {
        var pixels = PictureDecoder.Decode(Convert.FromBase64String(Red), 20);

        Assert.That((pixels!.Length, pixels.Distinct().Single()), Is.EqualTo((400, 0xFFC81E3C)));
    }

    [TestCase(0)]
    [TestCase(10)]
    public void Decode_NoPicture_IsNull(int length) => Assert.That(PictureDecoder.Decode(Convert.FromBase64String(Red)[..length], 20), Is.Null);

    [Test]
    public void Decode_SaysItIsHuge_IsNull()
    {
        // The header of a bitmap with 30,000 x 30,000 pixels of one bit.
        var file = new byte[62];
        "BM"u8.CopyTo(file);
        (file[10], file[14], file[26], file[28]) = (62, 40, 1, 1);
        BitConverter.TryWriteBytes(file.AsSpan(18), 30_000);
        BitConverter.TryWriteBytes(file.AsSpan(22), 30_000);

        Assert.That(PictureDecoder.Decode(file, 20), Is.Null);
    }

    [Test]
    public void DecodeWhole_LargerThanWanted_IsShrunkButKnowsItsSize()
    {
        var picture = PictureDecoder.DecodeWhole(Convert.FromBase64String(Red), 1);

        Assert.That((picture!.Stored, picture.Pixels.Length, picture.Size.Width >= 1), Is.EqualTo((new System.Drawing.Size(1, 1), 1, true)));
    }

    [Test]
    public void Scaled_ToHalf_AveragesThePixels()
    {
        var picture = new Picture(new(2, 2), new(2, 2), [0xFF000000, 0xFF0000FF, 0xFF000000, 0xFF0000FF]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(picture.Scaled(new(1, 1)), Is.EqualTo([0xFF00007F]));
            Assert.That(picture.Scaled(new(2, 1)), Is.EqualTo([0xFF000000, 0xFF0000FF]));
        }
    }
}