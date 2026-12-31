using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;

namespace Runnel.Native;

// Pictures as Windows reads them: PNG, JPEG, GIF and more. Not for the window's thread.
internal static unsafe class PictureDecoder
{
    // A small file can say that it is huge.
    private const uint MaxSide = 4096;

    private const int MaxFrames = 32;

    public static bool CanRead(string path) => Path.GetExtension(path).ToUpperInvariant() is ".PNG" or ".JPG" or ".JPEG" or ".GIF" or ".BMP" or ".ICO";

    // In that size, with the colours multiplied by how solid they are. Null when it is no picture.
    public static uint[]? Decode(byte[] file, int side) => Decode(file, size => size.Width > MaxSide || size.Height > MaxSide ? null : new Size(side, side))?.Pixels;

    // Not wider or higher than that.
    public static Picture? DecodeWhole(byte[] file, int maxSide) => Decode(file, size =>
    {
        var share = Math.Min(1, (double)maxSide / Math.Max(size.Width, size.Height));
        return new Size(Math.Max(1, (int)(size.Width * share)), Math.Max(1, (int)(size.Height * share)));
    });

    private static Picture? Decode(byte[] file, Func<Size, Size?> sizeFor)
    {
        var started = PInvoke.CoInitializeEx(null, COINIT.COINIT_MULTITHREADED);
        IWICImagingFactory* factory = null;
        IWICStream* stream = null;
        IWICBitmapDecoder* decoder = null;
        IWICBitmapFrameDecode* frame = null;
        IWICFormatConverter* converter = null;
        IWICBitmapScaler* scaler = null;
        try
        {
            var kind = PInvoke.CLSID_WICImagingFactory;
            var wanted = IWICImagingFactory.IID_Guid;
            PInvoke.CoCreateInstance(&kind, null, CLSCTX.CLSCTX_INPROC_SERVER, &wanted, (void**)&factory).ThrowOnFailure();
            fixed (byte* bytes = file)
            {
                factory->CreateStream(&stream);
                stream->InitializeFromMemory(bytes, (uint)file.Length);
                decoder = factory->CreateDecoderFromStream((IStream*)stream, null, WICDecodeOptions.WICDecodeMetadataCacheOnDemand);
                frame = LargestFrame(decoder, out var whole);
                if (sizeFor(whole) is not { } size)
                {
                    return null;
                }

                var format = PInvoke.GUID_WICPixelFormat32bppPBGRA;
                factory->CreateFormatConverter(&converter);
                converter->Initialize((IWICBitmapSource*)frame, &format, WICBitmapDitherType.WICBitmapDitherTypeNone, null, 0, WICBitmapPaletteType.WICBitmapPaletteTypeCustom);
                factory->CreateBitmapScaler(&scaler);
                scaler->Initialize((IWICBitmapSource*)converter, (uint)size.Width, (uint)size.Height, WICBitmapInterpolationMode.WICBitmapInterpolationModeFant);
                var pixels = new uint[size.Width * size.Height];
                fixed (uint* start = pixels)
                {
                    scaler->CopyPixels(null, (uint)size.Width * sizeof(uint), (uint)pixels.Length * sizeof(uint), (byte*)start);
                }

                return new Picture(whole, size, pixels);
            }
        }
        // Whatever Windows has said about it.
        catch (Exception ex) when (ex.HResult < 0)
        {
            return null;
        }
        finally
        {
            Release((IUnknown*)scaler);
            Release((IUnknown*)converter);
            Release((IUnknown*)frame);
            Release((IUnknown*)decoder);
            Release((IUnknown*)stream);
            Release((IUnknown*)factory);
            if (started.Succeeded)
            {
                PInvoke.CoUninitialize();
            }
        }
    }

    // An icon has the same picture in several sizes.
    private static IWICBitmapFrameDecode* LargestFrame(IWICBitmapDecoder* decoder, out Size size)
    {
        uint count;
        decoder->GetFrameCount(&count);
        IWICBitmapFrameDecode* largest = null;
        size = default;
        for (var i = 0u; i < Math.Min(count, MaxFrames); i++)
        {
            IWICBitmapFrameDecode* frame;
            decoder->GetFrame(i, &frame);
            uint width, height;
            frame->GetSize(&width, &height);
            if (largest == null || width > size.Width)
            {
                Release((IUnknown*)largest);
                largest = frame;
                size = new Size((int)width, (int)height);
            }
            else
            {
                Release((IUnknown*)frame);
            }
        }

        return largest;
    }

    private static void Release(IUnknown* used)
    {
        if (used != null)
        {
            _ = used->Release();
        }
    }
}