using Runnel.Native;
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
    private const nuint DragTimer = 3;
    private const uint DragDelay = 40;

    private readonly PopupHost _host;
    private IReadOnlyList<HotArea> _areas = [];
    private Point? _mouse;
    private HotArea? _hot;
    // What of it is under the mouse.
    private int? _part;
    private Action<Point>? _drag;
    private Action<Point>? _drop;
    private Popup? _popup;
    // While Windows runs it.
    private ContextMenu? _contextMenu;
    private int _menusEnd;
    private int _wheel;
    // The text field that had the keyboard before something was opened over the window.
    private InlineEdit? _fieldBefore;
    // Or until the mouse button went down, which takes the keyboard away from it.
    private InlineEdit? _fieldPressed;
    private bool _altAlone;
    private ToolTip? _tip;
    // For the keyboard, where there is no list to move in.
    private IReadOnlyList<Action> _stops = [];
    private Func<int, bool>? _stopKeys;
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
        PInvoke.WM_LBUTTONUP => Done(() => ReleaseMouse(PointIn(lParam))),
        PInvoke.WM_CAPTURECHANGED => Done(StopDragging),
        PInvoke.WM_RBUTTONUP => Done(() => HotAt(PointIn(lParam))?.Menu?.Invoke(PointIn(lParam))),
        PInvoke.WM_SETCURSOR when (lParam.Value & 0xFFFF) == PInvoke.HTCLIENT && _hot is { IsDivider: true } => SetCursor(PInvoke.IDC_SIZEWE),
        PInvoke.WM_SETCURSOR when (lParam.Value & 0xFFFF) == PInvoke.HTCLIENT && _mouse is { } over && _hot?.IsText?.Invoke(over) == true => SetCursor(PInvoke.IDC_IBEAM),
        PInvoke.WM_MOUSEWHEEL => Done(() => Wheel((short)(wParam.Value >> 16), ClientPoint(lParam))),
        PInvoke.WM_MOUSEHWHEEL => Done(() => WheelSideways((short)(wParam.Value >> 16))),
        PInvoke.WM_KEYDOWN => Key((int)wParam.Value) ? 0 : null,
        PInvoke.WM_SYSKEYDOWN => AltKey((int)wParam.Value) ? 0 : null,
        PInvoke.WM_SYSKEYUP or PInvoke.WM_SYSCHAR => AltEnds(msg, (int)wParam.Value),
        PInvoke.WM_COMMAND when FieldOf(new HWND(lParam.Value)) is { } field => Done(() => FieldSays(field, (uint)(wParam.Value >> 16))),
        PInvoke.WM_CTLCOLOREDIT => FieldOf(new HWND(lParam.Value))?.Colors(new HDC((nint)wParam.Value), _palette),
        PInvoke.WM_DROPFILES => Done(() => Dropped(new HDROP((nint)wParam.Value))),
        _ => null,
    };

    private IEnumerable<InlineEdit> Fields => (_isHistory ? new[] { _history.Search } : [_changes.Filter, _changes.Panel?.Summary, _changes.Panel?.Description]).OfType<InlineEdit>();

    private InlineEdit? FocusedField => Fields.FirstOrDefault(f => f.HasFocus);

    private InlineEdit? FieldOf(HWND window) => _popup?.EditOf(window) ?? Fields.FirstOrDefault(f => f.Handle == window);

    private void FieldSays(InlineEdit field, uint what)
    {
        var isOwn = Fields.Contains(field);
        switch (what)
        {
            case PInvoke.EN_CHANGE:
                HideTip();
                field.TextChanged();
                if (!isOwn)
                {
                    _popup?.TextChanged();
                }
                else if (field == _changes.Filter)
                {
                    _changes.FilterChanged();
                }
                else if (field == _history.Search)
                {
                    _history.SearchChanged();
                }

                Redraw();
                break;
            case PInvoke.EN_SETFOCUS or PInvoke.EN_KILLFOCUS when isOwn:
                _focusedStop = what == PInvoke.EN_SETFOCUS ? -1 : _focusedStop;
                _changes.LoseFocus();
                _history.LoseFocus();
                Redraw();
                break;
            default:
                break;
        }
    }

    private void ClosePopup()
    {
        var popup = _popup;
        _popup = null;
        if (popup != null)
        {
            // Of something in it.
            HideTip();
            // Shown again first, because what isn't there can't have the keyboard.
            var field = _fieldBefore;
            _fieldBefore = null;
            field?.Return();
            if (field == null)
            {
                _ = PInvoke.SetFocus(Handle);
            }

            popup.Dispose();
            if (_below != null)
            {
                (_popup, _below) = (_below, null);
            }

            Redraw();
            if (_questions.Count > 0)
            {
                Post(ShowQuestion);
            }
        }
    }

    // The mouse has rested on something.
    private void ShowTip()
    {
        _ = PInvoke.KillTimer(Handle, TipTimer);
        if (_drag == null && _mouse is { } at && HotAt(at) is { } area && (area.Tip ?? area.TipAt?.Invoke(at)) is { } text)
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
        HideTip();
        _fieldBefore = FocusedField ?? _fieldPressed;
        _ = PInvoke.SetFocus(Handle);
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
        var part = at is { } over ? hot?.Part?.Invoke(over) : null;
        if (hot?.Bounds == _hot?.Bounds && part != _part)
        {
            HideTip();
            _part = part;
            StartTip(hot, at);
            RedrawDiff();
        }
        else if (hot?.Bounds != _hot?.Bounds)
        {
            HideTip();
            (_hot, _part) = (hot, part);
            StartTip(hot, at);
            Redraw();
        }
    }

    private void StartTip(HotArea? hot, Point? at)
    {
        if (at is { } over && (hot?.Tip ?? hot?.TipAt?.Invoke(over)) != null)
        {
            _ = PInvoke.SetTimer(Handle, TipTimer, TipDelay, null);
        }
    }

    private void Press(Point at)
    {
        _altAlone = false;
        HideTip();
        // A click can come without the mouse having moved, for example after a window above was closed.
        _mouse = at;
        _fieldPressed = _popup == null ? FocusedField : null;
        _focusedStop = -1;
        if (_fieldPressed != null)
        {
            _ = PInvoke.SetFocus(Handle);
        }

        // The menu above it can still copy what is selected.
        if (_popup == null && at.Y >= TitleBar.Height(_dpiScale) && !DiffArea.Contains(at))
        {
            ShownDiff?.Leave();
        }

        if (HotAt(at) is { Press: { } press } area)
        {
            if (press(at) is { } drag)
            {
                _ = PInvoke.SetCapture(Handle);
                (_drag, _drop) = (drag, area.Drop);
                if (area.IsText != null)
                {
                    _ = PInvoke.SetTimer(Handle, DragTimer, DragDelay, null);
                }
            }
            else
            {
                Redraw();
            }
        }
    }

    // Goes on scrolling while the mouse rests above or below the text.
    private void DragOn()
    {
        if (_mouse is { } at && (at.Y < DiffArea.Top || at.Y >= DiffArea.Bottom))
        {
            _drag?.Invoke(at);
        }
    }

    private void ReleaseMouse(Point at)
    {
        var drop = _drop;
        _drop = null;
        _ = PInvoke.ReleaseCapture();
        drop?.Invoke(at);
    }

    // Also when another window took the mouse away, and then nothing is let go here.
    private void StopDragging()
    {
        _drag = null;
        _ = PInvoke.KillTimer(Handle, DragTimer);
        if (_drop != null)
        {
            _drop = null;
            _history.StopMoving();
        }
    }

    private void WheelSideways(int delta)
    {
        const double Step = 90;
        if (_popup == null)
        {
            ShownDiff?.ScrollSideways(Step * delta / WheelNotch);
        }
    }

    private void Wheel(int delta, Point at)
    {
        HideTip();
        if (Keyboard.IsDown(Keyboard.Shift) && DiffArea.Contains(at))
        {
            WheelSideways(-delta);
            return;
        }

        // Touchpads send parts of a notch.
        _wheel += delta * RowsPerNotch;
        var rows = _wheel / WheelNotch;
        _wheel -= rows * WheelNotch;
        if (_popup != null)
        {
            _popup.Scroll(-rows);
        }
        else if (_isHistory ? _history.Scroll(at, -rows) : _changes.Scroll(at, -rows))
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
        if (_drop != null && key == Keyboard.Escape)
        {
            _ = PInvoke.ReleaseCapture();
            return true;
        }

        if (_popup != null)
        {
            return _popup.Key(key) || (!_popup.IsDialog && Shortcut(key));
        }

        if (IsShowingChanges && key == Keyboard.Enter && Keyboard.IsDown(Keyboard.Control))
        {
            Commit();
            return true;
        }

        if (Shortcut(key) || MoveFocus(key) || (IsShowingChanges && MoveInChanges(key)) || (IsShowingHistory && HistoryKey(key)))
        {
            return true;
        }

        if (FocusedField != null)
        {
            return false;
        }

        if (IsShowingRepository && !IsOnStop && Keyboard.IsForMenu(key))
        {
            var place = _isHistory ? _history.SelectedPlace : _changes.SelectedPlace;
            HotAt(place)?.Menu?.Invoke(place!.Value);
            return true;
        }

        var rows = (_isHistory ? _history.Diff : _changes.ShownDiff).Rows;
        switch (key)
        {
            case Keyboard.F10:
                OpenMenu(0, isByKeyboard: true);
                return true;
            case Keyboard.PageUp or Keyboard.PageDown or Keyboard.Home or Keyboard.End:
                rows.ScrollTo(key switch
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

    private bool IsShowingRepository => _path != null && _problem == null;

    private bool IsShowingChanges => IsShowingRepository && !_isHistory;

    // First the list, then the text fields, then the buttons below them.
    private void MoveOn(bool isBack)
    {
        var fields = Fields.ToList();
        var count = 1 + fields.Count + _stops.Count;
        var now = _focusedStop >= 0 ? 1 + fields.Count + _focusedStop : 1 + fields.FindIndex(f => f.HasFocus);
        var next = (now + (isBack ? count - 1 : 1)) % count;
        _focusedStop = next - 1 - fields.Count;
        // Those are of the stop before, and the next key may come before the next frame.
        _stopKeys = null;
        if (next == 0)
        {
            FocusList();
        }
        else if (next <= fields.Count)
        {
            fields[next - 1].Focus();
        }
        else
        {
            _ = PInvoke.SetFocus(Handle);
            _changes.LoseFocus();
            _history.LoseFocus();
            Redraw();
        }
    }

    // The keys of the list are not for it then: Delete would discard what nobody is looking at.
    private bool IsOnStop => _focusedStop >= 0 && _focusedStop < _stops.Count;

    private bool MoveBetweenStops(int key)
    {
        if (key == Keyboard.Tab)
        {
            MoveOn(Keyboard.IsDown(Keyboard.Shift));
            return true;
        }

        if (_focusedStop >= 0 && _stopKeys is { } keys)
        {
            if (key == Keyboard.Escape)
            {
                FocusList();
                return true;
            }

            return keys(key);
        }

        if (_focusedStop >= 0 && _focusedStop < _stops.Count && key is Keyboard.Enter or Keyboard.Space)
        {
            var press = _stops[_focusedStop];
            // Not left on the button: "Commit" is gone while Git works, and "Undo" would be the next one in its place.
            FocusList();
            press();
            return true;
        }

        if (IsOnStop && key == Keyboard.Escape)
        {
            FocusList();
            return true;
        }

        return false;
    }

    // Between the list, the filter and the commit message, and in the list.
    private bool MoveInChanges(int key)
    {
        if (MoveBetweenStops(key))
        {
            return true;
        }

        var field = FocusedField;
        if (field == null && IsOnStop)
        {
            return false;
        }

        if (field == null)
        {
            _focusedStop = -1;
            var isUsed = _changes.Key(key);
            if (isUsed)
            {
                Redraw();
            }

            return isUsed;
        }

        switch (key)
        {
            case Keyboard.Escape:
                if (field == _changes.Filter)
                {
                    field.Clear();
                }

                FocusList();
                return true;
            case Keyboard.Down or Keyboard.Enter when field == _changes.Filter:
                FocusList();
                return true;
            case Keyboard.Down or Keyboard.Enter when field == _changes.Panel!.Summary:
                _changes.Panel.Description.Focus();
                return true;
            default:
                return false;
        }
    }

    private void FocusList()
    {
        _focusedStop = -1;
        _ = PInvoke.SetFocus(Handle);
        if (_isHistory)
        {
            _history.FocusList();
        }
        else
        {
            _changes.FocusList();
        }

        Redraw();
    }

    // On the start and the missing-repository screen.
    private bool MoveFocus(int key)
    {
        if (_stops.Count == 0 || IsShowingRepository)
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

    private static nint SetCursor(PCWSTR cursor)
    {
        _ = PInvoke.SetCursor(PInvoke.LoadCursor(HINSTANCE.Null, cursor));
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