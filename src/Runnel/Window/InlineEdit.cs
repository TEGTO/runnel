using Runnel.Native;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Window;

// A Windows edit box with one line, over a field of the window. The key handler sees each key first and returns whether it took it.
internal sealed unsafe class InlineEdit : IDisposable
{
    private const uint LastControlLetter = 0x1A;

    private readonly GCHandle _self;
    private readonly Func<int, bool> _key;
    private readonly string _hint;
    private TextPainter? _painter;
    private Palette _palette = Palette.Light;
    private Rectangle _place;
    private bool _swallowLetter;
    private HBRUSH _brush;

    public InlineEdit(HWND parent, string hint, Func<int, bool> key)
    {
        (_key, _hint) = (key, hint);
        _self = GCHandle.Alloc(this);
        fixed (char* name = "EDIT")
        {
            Handle = PInvoke.CreateWindowEx(0, name, null, WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | (WINDOW_STYLE)PInvoke.ES_AUTOHSCROLL,
                0, 0, 0, 0, parent, HMENU.Null, HINSTANCE.Null, null);
        }

        _ = PInvoke.SetWindowSubclass(Handle, &SubclassProc, 1, (nuint)GCHandle.ToIntPtr(_self));
        fixed (char* text = hint)
        {
            _ = PInvoke.SendMessage(Handle, PInvoke.EM_SETCUEBANNER, 1, (nint)text);
        }
    }

    public HWND Handle { get; }

    public string Text
    {
        get
        {
            var length = PInvoke.GetWindowTextLength(Handle);
            var text = new char[length + 1];
            fixed (char* start = text)
            {
                return new string(text, 0, PInvoke.GetWindowText(Handle, start, length + 1));
            }
        }
        set => PInvoke.SetWindowText(Handle, value);
    }

    // While drawing, so only when something changed.
    public void Place(Rectangle field, TextPainter painter)
    {
        var place = new Rectangle(field.X, field.Y + ((field.Height - painter.LineHeight) / 2), field.Width, painter.LineHeight);
        if (place != _place)
        {
            (_place, _painter) = (place, painter);
            _ = PInvoke.SendMessage(Handle, PInvoke.WM_SETFONT, new WPARAM((nuint)painter.Font.Value), 0);
            _ = PInvoke.SendMessage(Handle, PInvoke.EM_SETMARGINS, PInvoke.EC_LEFTMARGIN | PInvoke.EC_RIGHTMARGIN, 0);
            _ = PInvoke.SetWindowPos(Handle, HWND.Null, place.X, place.Y, place.Width, place.Height, SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        }
    }

    public void Focus()
    {
        _ = PInvoke.SetFocus(Handle);
        _ = PInvoke.SendMessage(Handle, PInvoke.EM_SETSEL, 0, -1);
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

    // Over the one Windows has drawn, which is too dark to read on a dark field.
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
        _painter.Draw(dc, _hint, new Rectangle(Point.Empty, _place.Size), _palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        _ = PInvoke.ReleaseDC(Handle, dc);
        _ = PInvoke.ShowCaret(Handle);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT SubclassProc(HWND window, uint msg, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        var self = (InlineEdit)GCHandle.FromIntPtr((nint)data).Target!;
        switch (msg)
        {
            case PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN:
                self._swallowLetter = false;
                if (self._key((int)wParam.Value))
                {
                    // The key may have closed what this box belongs to, and the box with it.
                    self._swallowLetter = true;
                    return default;
                }

                break;
            // The edit box beeps at letters it has no use for, such as the one Ctrl+F makes.
            case PInvoke.WM_CHAR when wParam.Value is Keyboard.Escape or Keyboard.Enter or Keyboard.Tab || (self._swallowLetter && wParam.Value <= LastControlLetter):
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