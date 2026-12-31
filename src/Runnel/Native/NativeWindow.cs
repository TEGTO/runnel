using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Native;

internal sealed record WindowOptions(
    WNDCLASS_STYLES ClassStyle = 0,
    WINDOW_EX_STYLE ExStyle = 0,
    WINDOW_STYLE Style = 0,
    Rectangle Bounds = default,
    HWND Parent = default,
    nint Background = 0); // class background brush, e.g. COLOR_WINDOW + 1

// Thin Win32 window: registers its own class and forwards every message to a handler.
internal sealed unsafe class NativeWindow : IDisposable
{
    // Return null to fall through to DefWindowProc.
    public delegate nint? MessageHandler(uint msg, WPARAM wParam, LPARAM lParam);

    // The compiler stores the project's ApplicationIcon under this resource id.
    private static readonly PCWSTR ApplicationIcon = new((char*)32512);

    public static void DrawApplicationIcon(Windows.Win32.Graphics.Gdi.HDC dc, Rectangle place)
    {
        var icon = PInvoke.LoadImage(new HINSTANCE(PInvoke.GetModuleHandle(default(PCWSTR)).Value), ApplicationIcon, GDI_IMAGE_TYPE.IMAGE_ICON, place.Width, place.Height, IMAGE_FLAGS.LR_DEFAULTCOLOR);
        _ = PInvoke.DrawIconEx(dc, place.X, place.Y, new HICON(icon.Value), place.Width, place.Height, 0, Windows.Win32.Graphics.Gdi.HBRUSH.Null, DI_FLAGS.DI_NORMAL);
        _ = PInvoke.DestroyIcon(new HICON(icon.Value));
    }

    private readonly string _className;
    private readonly HINSTANCE _instance;
    private readonly MessageHandler _handler;
    // Unmanaged callbacks can't capture `this`; the window carries a handle back to it in GWLP_USERDATA.
    private readonly GCHandle _self;
    private bool _disposed;

    public NativeWindow(string className, WindowOptions options, MessageHandler handler)
    {
        _className = className;
        _handler = handler;
        _instance = new HINSTANCE(PInvoke.GetModuleHandle(default(PCWSTR)).Value);

        fixed (char* name = className)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                style = options.ClassStyle,
                lpfnWndProc = &WndProc,
                hInstance = _instance,
                lpszClassName = name,
                hbrBackground = new Windows.Win32.Graphics.Gdi.HBRUSH(options.Background),
                hIcon = PInvoke.LoadIcon(_instance, ApplicationIcon),
                hCursor = PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
            };
            _ = PInvoke.RegisterClassEx(&windowClass);
            var b = options.Bounds;
            Handle = PInvoke.CreateWindowEx(options.ExStyle, name, name, options.Style, b.X, b.Y, b.Width, b.Height,
                options.Parent, HMENU.Null, _instance, null);
        }

        _self = GCHandle.Alloc(this);
        _ = PInvoke.SetWindowLongPtr(Handle, WINDOW_LONG_PTR_INDEX.GWLP_USERDATA, GCHandle.ToIntPtr(_self));
    }

    public HWND Handle { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = PInvoke.DestroyWindow(Handle);
        _self.Free();
        fixed (char* name = _className)
        {
            _ = PInvoke.UnregisterClass(name, _instance);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        var self = PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWLP_USERDATA);
        if (self != 0 && GCHandle.FromIntPtr(self).Target is NativeWindow window && window._handler(msg, wParam, lParam) is { } result)
        {
            return new LRESULT(result);
        }

        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }
}