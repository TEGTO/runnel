using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Runnel.Window;

// The middle button: what is under the mouse scrolls on its own, faster the further the mouse is from where it was pressed.
// A click keeps it going until the next one; after holding the button it ends on release.
internal sealed unsafe partial class MainWindow
{
    // At 96 dpi. Closer than that it rests.
    private const double PanRest = 15;
    // As in Chromium, for pixels in a second.
    private const double PanGrowth = 2.2;
    private const double PanSpeed = 0.008;
    private const double LongestPan = 0.05;

    private Point? _panFrom;
    private Point _panTo;
    private RowList? _panned;
    private bool _pansSideways;
    // The filter of an open list, which would take Escape for itself.
    private HWND _focusBeforePan;
    // Parts of a pixel that are left over.
    private (double X, double Y) _panRest;

    public bool IsPanning => _panFrom != null;

    private void MiddleDown(Point at)
    {
        var popup = _popup is { IsPart: false } ? _popup : null;
        var list = popup != null ? popup.Scrolled : ListAt(at);
        var isSideways = popup == null && DiffArea.Contains(at) && ShownDiff?.CanScrollSideways == true;
        if (_drag != null || (list?.CanScroll != true && !isSideways))
        {
            return;
        }

        HideTip();
        StopGliding();
        // Nothing lights up while it passes below the mouse.
        MouseMoved(null);
        (_panFrom, _panTo, _panned, _pansSideways, _panRest, _glideAt) = (at, at, list, isSideways, default, at);
        _ = PInvoke.SetCapture(Handle);
        _focusBeforePan = popup == null ? HWND.Null : PInvoke.SetFocus(Handle);
        ShowPanCursor();
        StartFollowing();
    }

    private void MiddleUp()
    {
        if (PanStep(1) != default)
        {
            StopGliding();
        }
    }

    private void PanTo(Point at)
    {
        _panTo = at;
        ShowPanCursor();
    }

    private RowList? ListAt(Point at)
    {
        if (!IsShowingRepository)
        {
            return null;
        }

        return _isHistory ? _history.ListAt(at) : _changes.ListAt(at);
    }

    private void EndPanning()
    {
        if (_panFrom == null)
        {
            return;
        }

        // First, because giving the mouse back ends it too.
        (_panFrom, _panned) = (null, null);
        _ = PInvoke.ReleaseCapture();
        _ = SetCursor(PInvoke.IDC_ARROW);
        if (_isActive && !_focusBeforePan.IsNull)
        {
            _ = PInvoke.SetFocus(_focusBeforePan);
        }

        MouseMoved(_panTo);
    }

    private void PanBy(double seconds)
    {
        var (byX, byY) = PanStep(Math.Min(seconds, LongestPan));
        _panRest = (_panRest.X + byX, _panRest.Y + byY);
        var (x, y) = ((int)_panRest.X, (int)_panRest.Y);
        _panRest = (_panRest.X - x, _panRest.Y - y);
        if (y != 0)
        {
            ScrollBy(y, _glideAt);
        }

        if (x != 0)
        {
            ShownDiff?.ScrollSideways(x);
        }

        if (x != 0 || y != 0)
        {
            _ = PInvoke.UpdateWindow(Handle);
        }
    }

    private (double X, double Y) PanStep(double seconds)
    {
        if (_panFrom is not { } from)
        {
            return default;
        }

        return (_pansSideways ? Along(_panTo.X - from.X) : 0, _panned?.CanScroll == true ? Along(_panTo.Y - from.Y) : 0);

        double Along(int distance)
        {
            var units = Math.Abs(distance) / _dpiScale;
            return units <= PanRest ? 0 : Math.Sign(distance) * Math.Pow(units, PanGrowth) * PanSpeed * _dpiScale * seconds;
        }
    }

    // Windows has these for its own edit boxes, but no names for them.
    private void ShowPanCursor()
    {
        var (x, y) = PanStep(1);
        var cursor = (Math.Sign(x), Math.Sign(y)) switch
        {
            (0, -1) => 32655,
            (0, 1) => 32656,
            (-1, 0) => 32657,
            (1, 0) => 32658,
            (-1, -1) => 32659,
            (1, -1) => 32660,
            (-1, 1) => 32661,
            (1, 1) => 32662,
            _ when !_pansSideways => 32652,
            _ when _panned?.CanScroll != true => 32653,
            _ => 32654,
        };
        _ = SetCursor(new PCWSTR((char*)cursor));
    }
}