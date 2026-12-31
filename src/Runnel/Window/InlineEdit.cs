using Runnel.Native;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Window;

// A Windows edit box over a field of the window. The key handler sees each key first and returns whether it took it.
internal sealed unsafe class InlineEdit : IDisposable
{
    private const uint LastControlLetter = 0x1A;
    private const uint DeletedWord = 0x7F;

    private readonly GCHandle _self;
    private readonly Func<int, bool> _key;
    private readonly bool _isMultiLine;
    private string _hint;
    private TextPainter? _painter;
    private Palette _palette = Palette.Light;
    private Rectangle _place;
    private bool _swallowLetter;
    private bool _isEmpty = true;
    private bool _isShown = true;
    private Rectangle _cutOut;
    private bool _isMoved;
    private bool _hasSize;
    private HBRUSH _brush;

    public InlineEdit(HWND parent, string hint, Func<int, bool> key, bool isMultiLine = false, bool isSecret = false)
    {
        (_key, _hint, _isMultiLine) = (key, hint, isMultiLine);
        var kind = isMultiLine ? PInvoke.ES_MULTILINE | PInvoke.ES_AUTOVSCROLL | PInvoke.ES_WANTRETURN : PInvoke.ES_AUTOHSCROLL;
        kind |= isSecret ? PInvoke.ES_PASSWORD : 0;
        _self = GCHandle.Alloc(this);
        fixed (char* name = "EDIT")
        {
            Handle = PInvoke.CreateWindowEx(0, name, null, WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | (WINDOW_STYLE)kind,
                0, 0, 0, 0, parent, HMENU.Null, HINSTANCE.Null, null);
        }

        _ = PInvoke.SetWindowSubclass(Handle, &SubclassProc, 1, (nuint)GCHandle.ToIntPtr(_self));
    }

    public HWND Handle { get; }

    // Drawn into the frame, but could be there itself.
    public bool IsDue { get; private set; }

    public bool HasFocus => PInvoke.GetFocus() == Handle;

    // Shown while nothing is typed.
    public string Hint
    {
        get => _hint;
        set
        {
            if (value != _hint)
            {
                _hint = value;
                _ = PInvoke.InvalidateRect(Handle, (RECT*)null, true);
            }
        }
    }

    // With "\n" as line break, whatever Windows has.
    public string Text
    {
        get
        {
            var length = PInvoke.GetWindowTextLength(Handle);
            var text = new char[length + 1];
            fixed (char* start = text)
            {
                return new string(text, 0, PInvoke.GetWindowText(Handle, start, length + 1)).ReplaceLineEndings("\n");
            }
        }
        set
        {
            if (value != Text)
            {
                _ = PInvoke.SetWindowText(Handle, value.ReplaceLineEndings("\r\n"));
                TextChanged();
            }
        }
    }

    // The hint is drawn over the box, which itself knows nothing of it and would leave parts of it there.
    public void TextChanged()
    {
        if (PInvoke.GetWindowTextLength(Handle) == 0 != _isEmpty)
        {
            _isEmpty = !_isEmpty;
            _ = PInvoke.InvalidateRect(Handle, (RECT*)null, true);
        }
    }

    // Isn't there while something lies over the window, because it would be on top of that. Then its text is drawn into the frame.
    // So it is in the first frame after that, because Windows takes several milliseconds to show the box again. Returning is up to Appear.
    public void Show(Canvas canvas, bool isCovered)
    {
        IsDue = !isCovered && !_isShown;
        if (isCovered)
        {
            SetShown(false);
        }

        if (!_isShown)
        {
            var (text, color) = _isEmpty ? (_hint, canvas.Palette.SecondaryText) : (Text, canvas.Palette.Text);
            if (_isMultiLine && !_isEmpty)
            {
                canvas.Fonts.Text.DrawLines(canvas.Dc, text, _place, color, DRAW_TEXT_FORMAT.DT_LEFT);
            }
            else
            {
                canvas.Fonts.Text.Draw(canvas.Dc, text, _place with { Height = canvas.Fonts.Text.LineHeight }, color, DRAW_TEXT_FORMAT.DT_LEFT);
            }
        }
    }

    public void Clear() => Text = string.Empty;

    public void Hide()
    {
        IsDue = false;
        SetShown(false);
    }

    // After Hide, when nothing lies over it.
    public void ShowAgain() => SetShown(true);

    public void Appear()
    {
        if (IsDue)
        {
            SetShown(true);
        }
    }

    public void Send(uint message) => PInvoke.SendMessage(Handle, message, 0, 0);

    public void SelectAll() => PInvoke.SendMessage(Handle, PInvoke.EM_SETSEL, 0, -1);

    public void Repaint() => PInvoke.InvalidateRect(Handle, (RECT*)null, true);

    // While drawing, so only when something changed.
    public void Place(Rectangle field, TextPainter painter)
    {
        var place = _isMultiLine ? field : new Rectangle(field.X, field.Y + ((field.Height - painter.LineHeight) / 2), field.Width, painter.LineHeight);
        if (painter != _painter)
        {
            _painter = painter;
            _ = PInvoke.SendMessage(Handle, PInvoke.WM_SETFONT, new WPARAM((nuint)painter.Font.Value), 0);
            _ = PInvoke.SendMessage(Handle, PInvoke.EM_SETMARGINS, PInvoke.EC_LEFTMARGIN | PInvoke.EC_RIGHTMARGIN, 0);
        }

        if (place != _place)
        {
            _place = place;
            _isMoved = true;
        }

        if (_isShown)
        {
            Move();
        }
    }

    // Not before the box is shown: this takes longer than drawing the rest of the frame.
    private void Move()
    {
        if (_isMoved)
        {
            _isMoved = false;
            _ = PInvoke.SetWindowPos(Handle, HWND.Null, _place.X, _place.Y, _place.Width, _place.Height, SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
            if (!_hasSize && _place.Width > 0)
            {
                _hasSize = true;
                ShowBeginning();
            }
        }
    }

    // Without a width the box has scrolled to the end of a text that was selected.
    private void ShowBeginning()
    {
        int start, end;
        _ = PInvoke.SendMessage(Handle, PInvoke.EM_GETSEL, (nuint)(&start), (nint)(&end));
        _ = PInvoke.SendMessage(Handle, PInvoke.EM_SETSEL, 0, 0);
        _ = PInvoke.SendMessage(Handle, PInvoke.EM_SCROLLCARET, 0, 0);
        _ = PInvoke.SendMessage(Handle, PInvoke.EM_SETSEL, (nuint)start, end);
    }

    // Lets a tooltip be seen that lies over it. Hiding the box instead would take the keyboard away from it.
    // Returns whether that changed anything.
    public bool CutOut(Rectangle covered)
    {
        covered.Intersect(_place);
        if (covered == _cutOut)
        {
            return false;
        }

        _cutOut = covered;
        var region = default(HRGN);
        if (!covered.IsEmpty)
        {
            covered.Offset(-_place.X, -_place.Y);
            region = PInvoke.CreateRectRgn(0, 0, _place.Width, _place.Height);
            var hole = PInvoke.CreateRectRgn(covered.Left, covered.Top, covered.Right, covered.Bottom);
            _ = PInvoke.CombineRgn(region, region, hole, RGN_COMBINE_MODE.RGN_DIFF);
            _ = PInvoke.DeleteObject(hole);
        }

        // Windows owns the region from now on.
        _ = PInvoke.SetWindowRgn(Handle, region, true);
        return true;
    }

    public void Focus()
    {
        SetShown(true);
        _ = PInvoke.SetFocus(Handle);
        SelectAll();
    }

    // Gets the keyboard back with the cursor where it was.
    public void Return()
    {
        SetShown(true);
        _ = PInvoke.SetFocus(Handle);
    }

    // Answers WM_CTLCOLOREDIT.
    public nint Colors(HDC dc, Palette palette)
    {
        _palette = palette;
        _ = PInvoke.SetTextColor(dc, TextPainter.ColorRef(palette.Text));
        _ = PInvoke.SetBkColor(dc, TextPainter.ColorRef(palette.Field));
        _ = PInvoke.DeleteObject(new HGDIOBJ(_brush.Value));
        _brush = PInvoke.CreateSolidBrush(TextPainter.ColorRef(palette.Field));
        return (nint)_brush.Value;
    }

    public void Dispose()
    {
        _ = PInvoke.RemoveWindowSubclass(Handle, &SubclassProc, 1);
        _ = PInvoke.DestroyWindow(Handle);
        _ = PInvoke.DeleteObject(new HGDIOBJ(_brush.Value));
        _self.Free();
    }

    private void SetShown(bool isShown)
    {
        if (isShown != _isShown)
        {
            (_isShown, IsDue) = (isShown, false);
            Move();
            _ = PInvoke.ShowWindow(Handle, isShown ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE);
        }
    }

    // What everybody expects of a text field, but this one doesn't do itself. Returns whether the key was one of these.
    private bool EditKey(int key)
    {
        if (!Keyboard.IsDown(Keyboard.Control) || Keyboard.IsDown(Keyboard.Shift) || Keyboard.IsDown(Keyboard.Alt))
        {
            return false;
        }

        switch (key)
        {
            case 'A':
                SelectAll();
                return true;
            case Keyboard.Backspace:
                DeleteWord();
                return true;
            default:
                return false;
        }
    }

    // The one before the cursor, or what is selected.
    private void DeleteWord()
    {
        int start, end;
        _ = PInvoke.SendMessage(Handle, PInvoke.EM_GETSEL, (nuint)(&start), (nint)(&end));
        if (start == end)
        {
            var before = Text.ReplaceLineEndings("\r\n").AsSpan(0, end).TrimEnd();
            start = before.LastIndexOfAny(' ', '\n') + 1;
            _ = PInvoke.SendMessage(Handle, PInvoke.EM_SETSEL, (nuint)start, end);
        }

        fixed (char* nothing = "\0")
        {
            _ = PInvoke.SendMessage(Handle, PInvoke.EM_REPLACESEL, 1, (nint)nothing);
        }
    }

    // Over what Windows has drawn.
    private void DrawHint()
    {
        if (_painter == null || _hint.Length == 0 || PInvoke.GetWindowTextLength(Handle) > 0)
        {
            return;
        }

        _ = PInvoke.HideCaret(Handle);
        var dc = PInvoke.GetDC(Handle);
        var box = new RECT(0, 0, _place.Width, _place.Height);
        _ = PInvoke.FillRect(dc, &box, _brush);
        _painter.Draw(dc, _hint, new Rectangle(0, 0, _place.Width, _painter.LineHeight), _palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        _ = PInvoke.ReleaseDC(Handle, dc);
        _ = PInvoke.ShowCaret(Handle);
    }

    // Undo, cut, copy and paste, which the box does itself although the menu of the window has them too.
    private static bool IsOwn(int key) => key is 'Z' or 'X' or 'C' or 'V' && Keyboard.IsDown(Keyboard.Control) && !Keyboard.IsDown(Keyboard.Shift) && !Keyboard.IsDown(Keyboard.Alt);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT SubclassProc(HWND window, uint msg, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        var self = (InlineEdit)GCHandle.FromIntPtr((nint)data).Target!;
        switch (msg)
        {
            case PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN:
                self._swallowLetter = false;
                if (self.EditKey((int)wParam.Value) || (!IsOwn((int)wParam.Value) && self._key((int)wParam.Value)))
                {
                    // The key may have closed what this box belongs to, and the box with it.
                    self._swallowLetter = true;
                    return default;
                }

                break;
            // The edit box beeps at letters it has no use for, such as the one Ctrl+F makes.
            case PInvoke.WM_CHAR when wParam.Value is Keyboard.Escape or Keyboard.Tab || (wParam.Value == Keyboard.Enter && !self._isMultiLine) || (self._swallowLetter && wParam.Value is <= LastControlLetter or DeletedWord or Keyboard.Space):
                return default;
            case PInvoke.WM_PAINT:
                var result = PInvoke.DefSubclassProc(window, msg, wParam, lParam);
                self.DrawHint();
                return result;
            default:
                break;
        }

        return PInvoke.DefSubclassProc(window, msg, wParam, lParam);
    }
}