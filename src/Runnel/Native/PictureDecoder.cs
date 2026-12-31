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

    // In that size, with the colours multiplied by how solid they are. Null when it is no picture.
    public static uint[]? Decode(byte[] file, int side)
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
                decoder->GetFrame(0, &frame);
                uint width, height;
                frame->GetSize(&width, &height);
                if (width > MaxSide || height > MaxSide)
                {
                    return null;
                }

                var format = PInvoke.GUID_WICPixelFormat32bppPBGRA;
                factory->CreateFormatConverter(&converter);
                converter->Initialize((IWICBitmapSource*)frame, &format, WICBitmapDitherType.WICBitmapDitherTypeNone, null, 0, WICBitmapPaletteType.WICBitmapPaletteTypeCustom);
                factory->CreateBitmapScaler(&scaler);
                scaler->Initialize((IWICBitmapSource*)converter, (uint)side, (uint)side, WICBitmapInterpolationMode.WICBitmapInterpolationModeFant);
                var pixels = new uint[side * side];
                fixed (uint* start = pixels)
                {
                    scaler->CopyPixels(null, (uint)side * sizeof(uint), (uint)pixels.Length * sizeof(uint), (byte*)start);
                }

                return pixels;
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

    private static void Release(IUnknown* used)
    {
        if (used != null)
        {
            _ = used->Release();
        }
    }
}