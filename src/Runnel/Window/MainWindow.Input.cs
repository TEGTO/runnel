using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;

namespace Runnel.Window;

// Mouse and keyboard. What a click does was registered while the last frame was drawn.
internal sealed unsafe partial class MainWindow
{
    private const int WheelNotch = 120;
    private const int RowsPerNotch = 3;
    private const int MinSidebar = 220;
    private const int MinContent = 500;
    private const int MaxPath = 32768;
    private const uint TipDelay = 500;
    private const nuint TipTimer = 1;

    private readonly PopupHost _host;
    private IReadOnlyList<HotArea> _areas = [];
    private Point? _mouse;
    private HotArea? _hot;
    private Action<Point>? _drag;
    private Popup? _popup;
    private int _menusEnd;
    private int _wheel;
    private bool _altAlone;
    private ToolTip? _tip;
    // For the keyboard, where there is no list to move in.
    private IReadOnlyList<Action> _stops = [];
    // -1 until Tab is pressed for the first time.
    private int _focusedStop;
    // Once it was moved. Saved with the window's place.
    private int? _sidebar;

    // For tests: what is open over the window.
    public Popup? Popup => _popup;

    private nint? OnInputMessage(uint msg, WPARAM wParam, LPARAM lParam) => msg switch
    {
        PInvoke.WM_MOUSEMOVE => Done(() => MouseMoved(PointIn(lParam))),
        PInvoke.WM_MOUSELEAVE => Done(() => MouseMoved(null)),
        PInvoke.WM_LBUTTONDOWN => Done(() => Press(PointIn(lParam))),
        PInvoke.WM_LBUTTONUP => Done(() => PInvoke.ReleaseCapture()),
        PInvoke.WM_CAPTURECHANGED => Done(() => _drag = null),
        PInvoke.WM_RBUTTONUP => Done(() => HotAt(PointIn(lParam))?.Menu?.Invoke(PointIn(lParam))),
        PInvoke.WM_SETCURSOR when _hot is { IsDivider: true } && (lParam.Value & 0xFFFF) == PInvoke.HTCLIENT => SetCursor(),
        PInvoke.WM_MOUSEWHEEL => Done(() => Wheel((short)(wParam.Value >> 16), ClientPoint(lParam))),
        PInvoke.WM_KEYDOWN => Key((int)wParam.Value) ? 0 : null,
        PInvoke.WM_SYSKEYDOWN => AltKey((int)wParam.Value) ? 0 : null,
        PInvoke.WM_SYSKEYUP or PInvoke.WM_SYSCHAR => AltEnds(msg, (int)wParam.Value),
        PInvoke.WM_COMMAND when wParam.Value >> 16 == PInvoke.EN_CHANGE => Done(() => _popup?.TextChanged()),
        PInvoke.WM_CTLCOLOREDIT => _popup?.EditOf(new HWND(lParam.Value))?.Colors(new HDC((nint)wParam.Value), _palette),
        PInvoke.WM_DROPFILES => Done(() => Dropped(new HDROP((nint)wParam.Value))),
        _ => null,
    };

    private void ClosePopup()
    {
        var popup = _popup;
        _popup = null;
        if (popup != null)
        {
            _ = PInvoke.SetFocus(Handle);
            popup.Dispose();
            Redraw();
        }
    }

    // The mouse has rested on something.
    private void ShowTip()
    {
        _ = PInvoke.KillTimer(Handle, TipTimer);
        if (_drag == null && _mouse is { } at && HotAt(at)?.Tip is { } text)
        {
            _tip = new ToolTip(text, at);
            Redraw();
        }
    }

    private void HideTip()
    {
        _ = PInvoke.KillTimer(Handle, TipTimer);
        if (_tip != null)
        {
            _tip = null;
            Redraw();
        }
    }

    // Instead of what was open.
    private void OpenPopup(Func<Popup> create)
    {
        ClosePopup();
        _popup = create();
        Redraw();
    }

    private HotArea? HotAt(Point? at) => at is { } point ? _areas.LastOrDefault(a => a.Bounds.Contains(point)) : null;

    private void MouseMoved(Point? at)
    {
        if (_mouse == null && at != null)
        {
            var track = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE, hwndTrack = Handle };
            _ = PInvoke.TrackMouseEvent(ref track);
        }

        _mouse = at;
        if (_drag != null && at is { } to)
        {
            _drag(to);
            return;
        }

        var hot = HotAt(at);
        if (hot?.Bounds != _hot?.Bounds)
        {
            HideTip();
            _hot = hot;
            if (hot?.Tip != null)
            {
                _ = PInvoke.SetTimer(Handle, TipTimer, TipDelay, null);
            }

            Redraw();
        }
    }

    private void Press(Point at)
    {
        _altAlone = false;
        HideTip();
        // A click can come without the mouse having moved, for example after a window above was closed.
        _mouse = at;
        if (HotAt(at)?.Press is { } press)
        {
            if (press(at) is { } drag)
            {
                _ = PInvoke.SetCapture(Handle);
                _drag = drag;
            }
            else
            {
                Redraw();
            }
        }
    }

    private void Wheel(int delta, Point at)
    {
        HideTip();
        // Touchpads send parts of a notch.
        _wheel += delta * RowsPerNotch;
        var rows = _wheel / WheelNotch;
        _wheel -= rows * WheelNotch;
        if (_popup != null)
        {
            _popup.Scroll(-rows);
        }
        else if (_changes.Scroll(at, -rows))
        {
            RedrawDiff();
        }
        else
        {
            Redraw();
        }
    }

    // Returns whether it was used.
    private bool Key(int key)
    {
        HideTip();
        if (_popup != null)
        {
            return _popup.Key(key) || (!_popup.IsDialog && Shortcut(key));
        }

        if (Shortcut(key) || MoveFocus(key))
        {
            return true;
        }

        var rows = _changes.Diff.Rows;
        switch (key)
        {
            case Keyboard.F10:
                OpenMenu(0, isByKeyboard: true);
                return true;
            case Keyboard.Up or Keyboard.Down:
                _changes.Move(key == Keyboard.Down ? 1 : -1);
                Redraw();
                return true;
            case Keyboard.PageUp or Keyboard.PageDown or Keyboard.Home or Keyboard.End:
                _changes.ScrollDiff(key switch
                {
                    Keyboard.PageUp => rows.Y - rows.View,
                    Keyboard.PageDown => rows.Y + rows.View,
                    Keyboard.Home => 0,
                    _ => double.MaxValue,
                });
                RedrawDiff();
                return true;
            default:
                return false;
        }
    }

    // On the start and the missing-repository screen.
    private bool MoveFocus(int key)
    {
        if (_stops.Count == 0)
        {
            return false;
        }

        switch (key)
        {
            case Keyboard.Tab:
                var isBack = Keyboard.IsDown(Keyboard.Shift);
                _focusedStop = isBack ? (Math.Max(_focusedStop, 0) + _stops.Count - 1) % _stops.Count : (_focusedStop + 1) % _stops.Count;
                Redraw();
                return true;
            case Keyboard.Enter or Keyboard.Space:
                if (_focusedStop >= 0)
                {
                    _stops[Math.Min(_focusedStop, _stops.Count - 1)]();
                }

                return true;
            default:
                return false;
        }
    }

    // Alt together with a letter opens the menu that has it underlined; pressed alone it opens the first one.
    private bool AltKey(int key)
    {
        _altAlone = key == Keyboard.Alt;
        if (_popup is { IsDialog: true } || key == Keyboard.Alt)
        {
            return false;
        }

        if (key == Keyboard.F10 || Shortcut(key))
        {
            return Key(key);
        }

        if (MenuPopup.IndexOfLetter(MenuBar.Titles, key) is { } menu)
        {
            OpenMenu(menu, isByKeyboard: true);
            return true;
        }

        return false;
    }

    // Windows would beep at the letter, and look for a menu of its own when Alt is released.
    private nint? AltEnds(uint msg, int key)
    {
        if (msg == PInvoke.WM_SYSCHAR)
        {
            return key == Keyboard.Space ? null : 0;
        }

        if (key == Keyboard.Alt && _altAlone && _popup == null)
        {
            OpenMenu(0, isByKeyboard: true);
        }

        return key == Keyboard.Alt ? 0 : null;
    }

    private void Dropped(HDROP drop)
    {
        var path = new char[MaxPath];
        fixed (char* start = path)
        {
            _ = PInvoke.DragQueryFile(drop, 0, start, MaxPath);
            PInvoke.DragFinish(drop);
            var dropped = new string(start);
            OpenFolder(File.Exists(dropped) ? Path.GetDirectoryName(dropped)! : dropped);
        }
    }

    private Action<Point>? DragSidebar(Point from)
    {
        var start = SidebarWidth(ClientSize.Width);
        return to =>
        {
            _sidebar = Limited(start + (int)((to.X - from.X) / _dpiScale), ClientSize.Width);
            Redraw();
        };
    }

    private int SidebarWidth(int window) => Limited(_sidebar ?? _settings.SidebarWidth, window);

    private int Limited(int width, int window) => Math.Clamp(width, MinSidebar, Math.Max(MinSidebar, (int)(window / _dpiScale) - MinContent));

    private static nint SetCursor()
    {
        _ = PInvoke.SetCursor(PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_SIZEWE));
        return 1;
    }

    private static Point PointIn(LPARAM lParam) => new((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));

    // From a place on the screen.
    private Point ClientPoint(LPARAM lParam)
    {
        var point = PointIn(lParam);
        _ = PInvoke.ScreenToClient(Handle, &point);
        return point;
    }

    private Point ScreenPoint(Point point)
    {
        _ = PInvoke.ClientToScreen(Handle, &point);
        return point;
    }
}