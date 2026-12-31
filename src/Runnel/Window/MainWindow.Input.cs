using Runnel.Branches;
using Runnel.Native;
using Runnel.Repositories;
using Runnel.Settings;
using System.Diagnostics;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Window;

// Mouse and keyboard. What a click does was registered while the last frame was drawn.
internal sealed unsafe partial class MainWindow
{
    private const int WheelNotch = 120;
    // At 96 dpi.
    private const double WheelLine = 100 / 3.0;
    // It begins a frame earlier, or the first one would show nothing.
    private const double FirstGlide = 0.016;
    private const int TipReach = 10;
    private const int MaxTipTarget = 60;
    private const int MinSidebar = 220;
    private const int MinContent = 500;
    private const int MaxPath = 32768;
    private const uint TipDelay = 400;
    private const nuint TipTimer = 1;
    private const nuint DragTimer = 3;
    private const uint DragDelay = 40;

    private readonly PopupHost _host;
    private IReadOnlyList<HotArea> _areas = [];
    // Those of what is open over the window.
    private IReadOnlyList<HotArea?> _popupAreas = [];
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
    // Of a pixel, times a notch: what is left over of the last movement.
    private int _wheel;
    // How far it still has to scroll, and where the mouse was.
    private Glide _glide;
    private Point _glideAt;
    private long _glidedAt;
    // When the screen has shown its last frame.
    private long _shownAt;
    private volatile bool _isGliding;
    // Whether the window still has to answer to the last frame of the screen.
    private int _isGlideAsked;
    // The text field that had the keyboard before something was opened over the window.
    private InlineEdit? _fieldBefore;
    // Or until the mouse button went down, which takes the keyboard away from it.
    private InlineEdit? _fieldPressed;
    private bool _altAlone;
    private const nint ScanCode = 0xFF0000;
    // Had the keyboard when another program was chosen.
    private HWND _focusBefore;
    // The list whose thumb is moved.
    private RowList? _held;
    private Rectangle _heldTrack;
    private readonly Clicks _dividerClicks = new();
    private ToolTip? _tip;
    // For the keyboard, where there is no list to move in.
    private IReadOnlyList<Action> _stops = [];
    private Func<int, bool>? _stopKeys;
    // -1 until Tab is pressed for the first time.
    private int _focusedStop;
    // Once it was moved. Saved with the window's place.
    private int? _sidebar;
    // Then the text fields are drawn into the frame: as windows of their own they would move apart from it, and flicker.
    private bool _isResizing;
    private bool _isActive = true;
    // The same for the files of a commit or a stash.
    private int? _files;

    // For tests: what is open over the window.
    public Popup? Popup => _popup;

    private nint? OnInputMessage(uint msg, WPARAM wParam, LPARAM lParam) => msg switch
    {
        PInvoke.WM_LBUTTONDOWN or PInvoke.WM_RBUTTONDOWN or PInvoke.WM_MBUTTONDOWN when IsPanning => Done(StopGliding),
        PInvoke.WM_MOUSEMOVE when IsPanning => Done(() => PanTo(PointIn(lParam))),
        PInvoke.WM_MOUSELEAVE when IsPanning => 0,
        PInvoke.WM_MBUTTONDOWN => Done(() => MiddleDown(PointIn(lParam))),
        PInvoke.WM_MBUTTONUP => Done(MiddleUp),
        PInvoke.WM_MOUSEMOVE => Done(() => MouseMoved(PointIn(lParam))),
        PInvoke.WM_MOUSELEAVE => Done(() => MouseMoved(null)),
        PInvoke.WM_LBUTTONDOWN => Done(() => Press(PointIn(lParam))),
        PInvoke.WM_LBUTTONUP => Done(() => ReleaseMouse(PointIn(lParam))),
        PInvoke.WM_CAPTURECHANGED => Done(StopDragging),
        PInvoke.WM_ACTIVATE => Done(() => Activated((wParam.Value & 0xFFFF) != PInvoke.WA_INACTIVE)),
        PInvoke.WM_RBUTTONUP => Done(() => HotAt(PointIn(lParam))?.Menu?.Invoke(PointIn(lParam))),
        PInvoke.WM_SETCURSOR when (lParam.Value & 0xFFFF) == PInvoke.HTCLIENT && _hot is { IsDivider: true } => SetCursor(PInvoke.IDC_SIZEWE),
        PInvoke.WM_SETCURSOR when (lParam.Value & 0xFFFF) == PInvoke.HTCLIENT && _mouse is { } over && _hot?.IsText?.Invoke(over) == true => SetCursor(PInvoke.IDC_IBEAM),
        PInvoke.WM_SETCURSOR when (lParam.Value & 0xFFFF) == PInvoke.HTCLIENT && _mouse is { } on && _hot?.IsHand?.Invoke(on) == true => SetCursor(PInvoke.IDC_HAND),
        PInvoke.WM_MOUSEWHEEL => Done(() => Wheel((short)(wParam.Value >> 16), ClientPoint(lParam))),
        PInvoke.WM_MOUSEHWHEEL => Done(() => WheelSideways((short)(wParam.Value >> 16))),
        PInvoke.WM_KEYDOWN => Key((int)wParam.Value) ? 0 : null,
        PInvoke.WM_SYSKEYDOWN => AltKey((int)wParam.Value, isPressed: (lParam.Value & ScanCode) != 0) ? 0 : null,
        PInvoke.WM_SYSKEYUP or PInvoke.WM_SYSCHAR => AltEnds(msg, (int)wParam.Value),
        PInvoke.WM_COMMAND when FieldOf(new HWND(lParam.Value)) is { } field => Done(() => FieldSays(field, (uint)(wParam.Value >> 16))),
        PInvoke.WM_CTLCOLOREDIT or PInvoke.WM_CTLCOLORSTATIC => FieldOf(new HWND(lParam.Value))?.Colors(new HDC((nint)wParam.Value), _palette),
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
            case PInvoke.EN_VSCROLL:
                Redraw();
                break;
            case PInvoke.EN_SETFOCUS or PInvoke.EN_KILLFOCUS when isOwn:
                _focusedStop = what == PInvoke.EN_SETFOCUS ? -1 : _focusedStop;
                _changes.LoseFocus();
                _history.LoseFocus();
                Redraw();
                break;
            case PInvoke.EN_SETFOCUS:
                _popup?.EditFocused(field);
                break;
            default:
                break;
        }
    }

    // Windows itself would give the keyboard to the window, not to the text field in it.
    private void Activated(bool isActive)
    {
        _isActive = isActive;
        Redraw();
        if (!isActive)
        {
            StopGliding();
            _focusBefore = PInvoke.GetFocus();
        }
        else if (!PInvoke.IsIconic(Handle))
        {
            _ = PInvoke.SetFocus(FieldOf(_focusBefore) != null && PInvoke.IsWindowVisible(_focusBefore) ? _focusBefore : Handle);
        }
    }

    private void ClosePopup()
    {
        StopGliding();
        var popup = _popup;
        _popup = null;
        if (popup != null)
        {
            // Of something in it.
            HideTip();
            if (popup is Dialog dialog)
            {
                CloseMoving(dialog);
            }

            // A button of it that is held down is gone.
            _drop = null;
            var hasBelow = _below.TryPop(out var below);
            // Shown again first, because what isn't there can't have the keyboard. It can be on the other tab by now.
            var field = hasBelow ? below!.Edit : Fields.FirstOrDefault(f => f == _fieldBefore);
            field?.Return();
            if (field == null)
            {
                _ = PInvoke.SetFocus(Handle);
            }

            popup.Dispose();
            _popup = below;
            _fieldBefore = hasBelow ? _fieldBefore : null;
            (below as RepositoryPopup)?.Refresh();
            if (_motion != null)
            {
                _ = below?.Edit?.CutOut(new Rectangle(Point.Empty, ClientSize));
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
        if (_drag == null && _contextMenu == null && _mouse is { } at && HotAt(at) is { } area && HasTip(area, at))
        {
            var (text, place) = (area.Tip ?? area.TipAt?.Invoke(at) ?? string.Empty, area.TipFor?.Invoke(at) ?? area.Bounds);
            _tip = (place.Width <= MaxTipTarget * _dpiScale ? new ToolTip(text, place) : TipAt(text, at)) with { By = area.MadeByAt?.Invoke(at) };
            Redraw();
        }
    }

    private static bool HasTip(HotArea area, Point at) => (area.Tip ?? area.TipAt?.Invoke(at)) != null || area.MadeByAt?.Invoke(at) != null;

    // For something wide: below the mouse, not below its middle.
    private ToolTip TipAt(string text, Point at) => new(text, Rectangle.Inflate(new Rectangle(at, Size.Empty), (int)(TipReach * _dpiScale), (int)(TipReach * _dpiScale)));

    private void HideTip()
    {
        _ = PInvoke.KillTimer(Handle, TipTimer);
        if (_tip != null)
        {
            _tip = null;
            Redraw();
        }
    }

    private bool IsListOpen => _popup is RepositoryPopup or BranchPopup { IsForDrop: false };

    // Before a dialog that is not about what is in the list.
    private void CloseList()
    {
        if (IsListOpen)
        {
            ClosePopup();
        }
    }

    // The one that is open, also below a dialog.
    private T? Opened<T>() where T : Popup => _popup as T ?? _below.OfType<T>().FirstOrDefault();

    // Instead of what was open. A dialog leaves the list it was opened from below it.
    private void OpenPopup(Func<Popup> create, bool isDialog = false)
    {
        if (!isDialog || !IsListOpen)
        {
            ClosePopup();
        }

        // The one that lay below a dialog.
        if (!isDialog)
        {
            CloseList();
        }

        HideTip();
        if (isDialog && IsListOpen)
        {
            _popup!.Edit?.Hide();
            _below.Push(_popup);
        }

        if (_below.Count == 0)
        {
            _fieldBefore = FocusedField ?? _fieldPressed;
        }

        _ = PInvoke.SetFocus(Handle);
        _popup = create();
        if (_services.IsAnimated && _popup is Dialog)
        {
            Move(new DialogMotion(isOpening: true));
        }
        else if (_motion != null)
        {
            StopMoving();
        }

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
            var wasStale = _isStale;
            _drag(to);
            if (_held != null)
            {
                _isStale = wasStale;
                RedrawAt(_heldTrack);
            }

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
            foreach (var place in new[] { _hot?.Bounds, hot?.Bounds }.OfType<Rectangle>())
            {
                RedrawAt(place);
            }

            (_hot, _part) = (hot, part);
            StartTip(hot, at);
        }
        else
        {
            _popup?.MouseStays(at);
        }
    }

    private void StartTip(HotArea? hot, Point? at)
    {
        if (at is { } over && hot != null && HasTip(hot, over))
        {
            _ = PInvoke.SetTimer(Handle, TipTimer, TipDelay, null);
        }
    }

    private void Press(Point at)
    {
        _altAlone = false;
        HideTip();
        StopGliding();
        // A click can come without the mouse having moved, for example after a window above was closed.
        _mouse = at;
        var hot = HotAt(at);
        if (_popup is { IsPart: true } && !_popupAreas.Contains(hot))
        {
            ClosePopup();
        }

        _fieldPressed = _popup == null ? FocusedField : null;
        if (_focusedStop >= 0)
        {
            Redraw();
        }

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

        // Pressing a row gives it back. Moving the list with its bar leaves it alone.
        if (_popup == null && hot?.Scrolled == null)
        {
            _changes.LoseFocus();
            _history.LoseFocus();
            Redraw();
        }

        if (hot is { Press: { } press } area)
        {
            if (press(at) is { } drag)
            {
                _ = PInvoke.SetCapture(Handle);
                (_drag, _drop, _held, _heldTrack) = (drag, area.Drop, area.Scrolled, area.Bounds);
                if (area.IsText != null || area.Drop != null)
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

    // Goes on scrolling while the mouse rests above or below the text, or near the end of the list.
    private void DragOn()
    {
        if (_mouse is { } at && !DiffArea.Contains(at))
        {
            _drag?.Invoke(at);
        }
    }

    private void ReleaseMouse(Point at)
    {
        var drop = _drop;
        _drop = null;
        _ = PInvoke.ReleaseCapture();
        if (drop != null)
        {
            drop(at);
            Redraw();
        }

        _fieldPressed = null;
    }

    // Also when another window took the mouse away, and then nothing is let go here.
    private void StopDragging()
    {
        StopGliding();
        _drag = null;
        if (_isResizing)
        {
            // Hidden meanwhile, it has lost the keyboard.
            (_popup as RepositoryPopup)?.Edit.Return();
        }

        if (_held != null || _isResizing)
        {
            (_held, _isResizing) = (null, false);
            Redraw();
        }

        _ = PInvoke.KillTimer(Handle, DragTimer);
        if (_drop != null)
        {
            _drop = null;
            _history.StopMoving();
            if (_popup is BranchPopup { IsForDrop: true })
            {
                ClosePopup();
            }
        }
    }

    private void WheelSideways(int delta)
    {
        const double Step = 90;
        if (_popup is null or { IsPart: true })
        {
            ShownDiff?.ScrollSideways(Step * delta / WheelNotch);
        }
    }

    // As far as the mouse settings of Windows say: some lines, or a whole screen.
    public int PixelsPerNotch
    {
        get
        {
            uint lines = 3;
            _ = PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETWHEELSCROLLLINES, 0, &lines, 0);
            return (int)Math.Min(lines * WheelLine * _dpiScale, ClientSize.Height);
        }
    }

    private void Wheel(int delta, Point at)
    {
        HideTip();
        if (IsPanning)
        {
            StopGliding();
        }

        if (Keyboard.IsDown(Keyboard.Shift) && DiffArea.Contains(at))
        {
            WheelSideways(-delta);
            return;
        }

        _wheel += delta * PixelsPerNotch;
        var pixels = _wheel / WheelNotch;
        _wheel -= pixels * WheelNotch;
        // Touchpads send parts of a notch, so many of them that it is smooth already.
        if (delta % WheelNotch != 0)
        {
            StopGliding();
            ScrollBy(-pixels, at);
            return;
        }

        // The other way at once.
        (_glide, _glideAt) = (_glide.With(-pixels), at);
        if (_isGliding)
        {
            return;
        }

        StartFollowing();
        GlideBy(FirstGlide);
    }

    private void StartFollowing()
    {
        (_isGliding, _glidedAt) = (true, Stopwatch.GetTimestamp());
        _ = Task.Run(FollowScreen);
    }

    // A timer of Windows is late and out of step with the screen, which looks like stuttering.
    private void FollowScreen()
    {
        while (_isGliding || _isMoving)
        {
            if (PInvoke.DwmFlush().Failed)
            {
                Thread.Sleep(10);
            }

            Volatile.Write(ref _shownAt, Stopwatch.GetTimestamp());
            if ((_isGliding || _isMoving) && Interlocked.Exchange(ref _isGlideAsked, 1) == 0)
            {
                _ = PInvoke.PostMessage(Handle, WmGlide, 0, 0);
            }
        }
    }

    private void GlideOn()
    {
        if (_isGliding)
        {
            // Not the time now: this comes a little late at times, and the way would be too long in one frame and too short in the next.
            var now = Math.Max(_glidedAt, Volatile.Read(ref _shownAt));
            var seconds = Stopwatch.GetElapsedTime(_glidedAt, now).TotalSeconds;
            _glidedAt = now;
            GlideBy(seconds);
        }

        if (_isMoving)
        {
            _ = PInvoke.InvalidateRect(Handle, (RECT*)null, false);
            _ = PInvoke.UpdateWindow(Handle);
        }

        // Not before it is drawn: then there would always be a next one, and Windows tells of the mouse and the keyboard only after those.
        _ = Interlocked.Exchange(ref _isGlideAsked, 0);
    }

    private void GlideBy(double seconds)
    {
        if (IsPanning)
        {
            PanBy(seconds);
            return;
        }

        (_glide, var step) = _glide.After(seconds);
        if (step != 0)
        {
            ScrollBy(step, _glideAt);
            _ = PInvoke.UpdateWindow(Handle);
        }

        if (_glide.IsDone)
        {
            StopGliding();
        }
    }

    public bool IsGliding => _isGliding;

    private void StopGliding()
    {
        (_glide, _isGliding) = (default, false);
        EndPanning();
    }

    // Of an open list, only that is drawn again: what lies behind it takes longer.
    private void ChangeList(Action change)
    {
        var wasStale = _isStale;
        change();
        if (_popup is ListPopup or Dialog)
        {
            (_isStale, _isListMoved) = (wasStale, true);
        }
    }

    private void ScrollBy(int pixels, Point at)
    {
        if (_popup is { IsPart: false })
        {
            ChangeList(() => _popup.Scroll(pixels));
        }
        else if (_isHistory ? _history.Scroll(at, pixels) : _changes.Scroll(at, pixels))
        {
            RedrawDiff(isScrolled: true);
        }
        else
        {
            RedrawAt(new Rectangle(at, new Size(1, 1)));
        }
    }

    // Returns whether it was used.
    private bool Key(int key)
    {
        HideTip();
        var wasPanning = IsPanning;
        StopGliding();
        if (wasPanning && key == Keyboard.Escape)
        {
            return true;
        }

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

        if (Shortcut(key) || MoveFocus(key) || DiffKey(key) || (IsShowingChanges && MoveInChanges(key)) || (IsShowingHistory && HistoryKey(key)))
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

        if (key == Keyboard.F10)
        {
            OpenMenu(0, isByKeyboard: true);
            return true;
        }

        return ScrollDiff(key);
    }

    private bool ScrollDiff(int key)
    {
        var rows = (_isHistory ? _history.Diff : _changes.ShownDiff).Rows;
        double? to = key switch
        {
            Keyboard.PageUp => rows.Y - rows.View,
            Keyboard.PageDown => rows.Y + rows.View,
            Keyboard.Home => 0,
            Keyboard.End => double.MaxValue,
            _ => null,
        };
        if (to is { } y)
        {
            rows.ScrollTo(y);
            RedrawDiff();
        }

        return to != null;
    }

    // After a click into it. Then the keys don't belong to the list any more: Delete would discard what nobody is looking at.
    private bool DiffKey(int key)
    {
        if (ShownDiff is not { IsActive: true } diff || FocusedField != null || IsOnStop)
        {
            return false;
        }

        if (key is Keyboard.Up or Keyboard.Down)
        {
            diff.Rows.ScrollTo(diff.Rows.Y + (key == Keyboard.Up ? -diff.Rows.RowHeight : diff.Rows.RowHeight));
            RedrawDiff();
            return true;
        }

        return ScrollDiff(key) || key is Keyboard.Space or Keyboard.Delete;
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
        ShownDiff?.Leave();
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
            var hadFile = _changes.Selected != null;
            var isUsed = _changes.Key(key);
            if (isUsed && hadFile && _changes.Selected != null && key is Keyboard.Up or Keyboard.Down or Keyboard.PageUp or Keyboard.PageDown)
            {
                // The diff follows when Git has answered.
                RedrawAt(_changes.ListArea);
                RedrawAt(_changes.FileHeader);
            }
            else if (isUsed)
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
        ShownDiff?.Leave();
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
    // Editors send an Alt that nobody pressed, which has no scan code, to be allowed to come to the front.
    private bool AltKey(int key, bool isPressed)
    {
        _altAlone = key == Keyboard.Alt && isPressed;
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

        if (key == Keyboard.Alt && _altAlone && _popup is null or MenuPopup)
        {
            _altAlone = false;
            if (_popup == null)
            {
                OpenMenu(0, isByKeyboard: true);
            }
            else
            {
                ClosePopup();
            }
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

    // Twice at the same place gives it back the width it had at first.
    private Action<Point>? DragSidebar(Point from)
    {
        if (_dividerClicks.Add(from) == 2)
        {
            _sidebar = Limited(new AppSettings().SidebarWidth, ClientSize.Width);
            Redraw();
            return null;
        }

        var start = SidebarWidth(ClientSize.Width);
        return to =>
        {
            _isResizing = true;
            _sidebar = Limited(start + (int)((to.X - from.X) / _dpiScale), ClientSize.Width);
            Redraw();
        };
    }

    private void ResizeFiles(int width)
    {
        _files = width;
        Redraw();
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