using Runnel.Settings;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Window;

// The window without Windows' own title bar.
internal sealed unsafe partial class MainWindow
{
    private const int TopResizeZone = 4;
    // At 96 dpi, as in Desktop Plus.
    private const int MinWidth = 960;
    private const int MinHeight = 660;

    private CaptionButton? _hovered;
    private CaptionButton? _pressed;
    // Where the window was before it filled the screen. Null while it doesn't.
    private WindowPlace? _placeBefore;

    private bool IsMaximized => PInvoke.IsZoomed(Handle);

    private WindowPlace Place
    {
        get
        {
            if (_placeBefore != null)
            {
                return _placeBefore;
            }

            var placement = new WINDOWPLACEMENT { length = (uint)sizeof(WINDOWPLACEMENT) };
            _ = PInvoke.GetWindowPlacement(Handle, &placement);
            var normal = placement.rcNormalPosition;
            var isMaximized = placement.showCmd == SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED || (placement.showCmd == SHOW_WINDOW_CMD.SW_SHOWMINIMIZED && placement.flags.HasFlag(WINDOWPLACEMENT_FLAGS.WPF_RESTORETOMAXIMIZED));
            return new WindowPlace(normal.left, normal.top, normal.Width, normal.Height, isMaximized);
        }
    }

    // Over the task bar too. The title bar stays, because it has the menus.
    public void ToggleFullScreen()
    {
        if (_placeBefore is { } before)
        {
            _placeBefore = null;
            _ = PInvoke.SetWindowLongPtr(Handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE, PInvoke.GetWindowLongPtr(Handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE) | (nint)WINDOW_STYLE.WS_OVERLAPPEDWINDOW);
            RestorePlace(before);
            _ = PInvoke.ShowWindow(Handle, before.IsMaximized ? SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED : SHOW_WINDOW_CMD.SW_SHOWNORMAL);
            return;
        }

        var place = Place;
        if (place.IsMaximized)
        {
            _ = PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_SHOWNORMAL);
        }

        _placeBefore = place;
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        _ = PInvoke.GetMonitorInfo(PInvoke.MonitorFromWindow(Handle, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST), &info);
        _ = PInvoke.SetWindowLongPtr(Handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE, PInvoke.GetWindowLongPtr(Handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE) & ~(nint)WINDOW_STYLE.WS_OVERLAPPEDWINDOW);
        var screen = info.rcMonitor;
        _ = PInvoke.SetWindowPos(Handle, HWND.Null, screen.left, screen.top, screen.Width, screen.Height, SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    public void BringToFront()
    {
        if (PInvoke.IsIconic(Handle))
        {
            _ = PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_RESTORE);
        }

        _ = PInvoke.SetForegroundWindow(Handle);
    }

    private nint? OnFrameMessage(uint msg, WPARAM wParam, LPARAM lParam) => msg switch
    {
        PInvoke.WM_NCCALCSIZE when wParam.Value != 0 => CalculateClient(wParam, lParam),
        PInvoke.WM_GETMINMAXINFO => Done(() => ((MINMAXINFO*)lParam.Value)->ptMinTrackSize = new Point((int)(MinWidth * _dpiScale), (int)(MinHeight * _dpiScale))),
        PInvoke.WM_NCHITTEST => HitTest(lParam),
        PInvoke.WM_NCMOUSEMOVE => MouseMoveInFrame(ButtonFor(wParam)),
        PInvoke.WM_NCMOUSELEAVE => Done(() =>
        {
            _pressed = null;
            Hover(null);
        }),
        // Windows would draw its own old-style buttons over ours while they are held.
        PInvoke.WM_NCLBUTTONDOWN or PInvoke.WM_NCLBUTTONDBLCLK when ButtonFor(wParam) is { } button => Done(() =>
        {
            _pressed = button;
            HideTip();
            Redraw();
        }),
        PInvoke.WM_NCLBUTTONUP when ButtonFor(wParam) is { } button => Done(() => Release(button)),
        _ => null,
    };

    // Everything but the top edge stays as Windows wants it, which keeps its shadow, borders and resizing.
    private nint CalculateClient(WPARAM wParam, LPARAM lParam)
    {
        ref var client = ref ((NCCALCSIZE_PARAMS*)lParam.Value)->rgrc.AsSpan()[0];
        var top = client.top;
        var result = PInvoke.DefWindowProc(Handle, PInvoke.WM_NCCALCSIZE, wParam, lParam);
        // A maximized window reaches past the edges of the screen by the width of its frame.
        client.top = IsMaximized ? top + FrameThickness : top;
        return result.Value;
    }

    private int FrameThickness
    {
        get
        {
            var dpi = PInvoke.GetDpiForWindow(Handle);
            return PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CYSIZEFRAME, dpi) + PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXPADDEDBORDER, dpi);
        }
    }

    private nint HitTest(LPARAM lParam)
    {
        var hit = PInvoke.DefWindowProc(Handle, PInvoke.WM_NCHITTEST, 0, lParam).Value;
        var at = ClientPoint(lParam);
        if (hit != PInvoke.HTCLIENT || at.Y >= TitleBar.Height(_dpiScale))
        {
            return hit;
        }

        var width = ClientSize.Width;
        var zone = (int)(TopResizeZone * _dpiScale);
        if (!IsMaximized && _placeBefore == null && at.Y < zone)
        {
            var right = at.X >= width - zone ? PInvoke.HTTOPRIGHT : PInvoke.HTTOP;
            return (nint)(at.X < zone ? PInvoke.HTTOPLEFT : right);
        }

        return (nint)(TitleBar.ButtonAt(at, width, _dpiScale) switch
        {
            CaptionButton.Minimize => PInvoke.HTMINBUTTON,
            CaptionButton.Maximize => PInvoke.HTMAXBUTTON, // Windows 11 shows its window layouts there
            CaptionButton.Close => PInvoke.HTCLOSE,
            null when at.X < _menusEnd || _popup is MenuPopup || _placeBefore != null => PInvoke.HTCLIENT,
            null or _ => PInvoke.HTCAPTION,
        });
    }

    private static CaptionButton? ButtonFor(WPARAM hit) => (uint)hit.Value switch
    {
        PInvoke.HTMINBUTTON => CaptionButton.Minimize,
        PInvoke.HTMAXBUTTON => CaptionButton.Maximize,
        PInvoke.HTCLOSE => CaptionButton.Close,
        _ => null,
    };

    private nint? MouseMoveInFrame(CaptionButton? button)
    {
        var track = new TRACKMOUSEEVENT
        {
            cbSize = (uint)sizeof(TRACKMOUSEEVENT),
            dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE | TRACKMOUSEEVENT_FLAGS.TME_NONCLIENT,
            hwndTrack = Handle,
        };
        _ = PInvoke.TrackMouseEvent(ref track);
        Hover(button);
        return null;
    }

    private void Hover(CaptionButton? button)
    {
        if (_hovered != button)
        {
            _hovered = button;
            Redraw();
        }
    }

    private void Release(CaptionButton button)
    {
        if (button == _pressed && button == CaptionButton.Maximize && _placeBefore != null)
        {
            ToggleFullScreen();
        }
        else if (button == _pressed)
        {
            var command = button switch
            {
                CaptionButton.Minimize => PInvoke.SC_MINIMIZE,
                CaptionButton.Maximize => IsMaximized ? PInvoke.SC_RESTORE : PInvoke.SC_MAXIMIZE,
                CaptionButton.Close or _ => PInvoke.SC_CLOSE,
            };
            _ = PInvoke.PostMessage(Handle, PInvoke.WM_SYSCOMMAND, command, 0);
        }

        _pressed = null;
        Redraw();
    }

    // Windows itself brings back a place that is no longer on any screen.
    private void RestorePlace(WindowPlace place)
    {
        var placement = new WINDOWPLACEMENT
        {
            length = (uint)sizeof(WINDOWPLACEMENT),
            showCmd = SHOW_WINDOW_CMD.SW_HIDE,
            rcNormalPosition = new RECT(place.X, place.Y, place.X + place.Width, place.Y + place.Height),
        };
        // Twice, because arriving on a screen with another scale changes the size.
        _ = PInvoke.SetWindowPlacement(Handle, &placement);
        _ = PInvoke.SetWindowPlacement(Handle, &placement);
    }
}