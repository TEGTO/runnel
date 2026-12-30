using Runnel.Changes;
using Runnel.Native;
using Runnel.Settings;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Window;

internal sealed unsafe partial class MainWindow : IDisposable
{
    private const string Title = "Runnel";
    private const int DefaultWidth = 960;
    private const int DefaultHeight = 660;

    private readonly NativeWindow _window;
    private readonly Action<AppSettings> _save;
    private AppSettings _settings;
    private Palette _palette;
    private float _dpiScale;
    private TextPainter _text;
    private TextPainter _code;
    private DibSurface? _frame;
    private bool _onlyDiffMoved;

    public MainWindow(AppSettings settings, Action<AppSettings> save)
    {
        (_settings, _save, _palette) = (settings, save, Palette.For(settings.Theme));
        var bounds = new Rectangle(PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT, DefaultWidth, DefaultHeight);
        _window = new NativeWindow("Runnel.Main", new WindowOptions(Style: WINDOW_STYLE.WS_OVERLAPPEDWINDOW | WINDOW_STYLE.WS_CLIPCHILDREN, Bounds: bounds), OnMessage);
        _dpiScale = PInvoke.GetDpiForWindow(Handle) / 96f;
        (_text, _code) = (new TextPainter(_dpiScale), new TextPainter(_dpiScale, TextPainter.Code));
        _changes = new ChangesView((file, head) => _worker?.ReadDiff(file, head)) { Message = NothingOpen };
        _ = PInvoke.SetWindowText(Handle, Title);
        // Windows asked for the frame while the window was being created, before it could answer.
        _ = PInvoke.SetWindowPos(Handle, HWND.Null, 0, 0, (int)(DefaultWidth * _dpiScale), (int)(DefaultHeight * _dpiScale),
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
        if (settings.Window is { } place)
        {
            RestorePlace(place);
        }

        ApplyTheme();
    }

    public HWND Handle => _window.Handle;

    private Size ClientSize
    {
        get
        {
            _ = PInvoke.GetClientRect(Handle, out var client);
            return new Size(client.Width, client.Height);
        }
    }

    public void Show() => PInvoke.ShowWindow(Handle, _settings.Window is { IsMaximized: true } ? SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED : SHOW_WINDOW_CMD.SW_SHOWNORMAL);

    public void Dispose()
    {
        _worker?.Dispose();
        _window.Dispose();
        _frame?.Dispose();
        _text.Dispose();
        _code.Dispose();
    }

    private nint? OnMessage(uint msg, WPARAM wParam, LPARAM lParam) => OnFrameMessage(msg, wParam, lParam) ?? OnChangesMessage(msg, wParam, lParam) ?? msg switch
    {
        PInvoke.WM_PAINT => Done(Paint),
        PInvoke.WM_ERASEBKGND => 1, // Paint covers everything; erasing first would flicker
        PInvoke.WM_SIZE => Done(Redraw),
        PInvoke.WM_SETTINGCHANGE => Done(ApplyTheme),
        PInvoke.WM_DPICHANGED => Done(() => DpiChanged((int)(wParam.Value & 0xFFFF), *(RECT*)lParam.Value)),
        PInvoke.WM_CLOSE => Done(Close),
        PInvoke.WM_ENDSESSION when wParam.Value != 0 => Done(SavePlace), // Windows ends the process without closing the window
        PInvoke.WM_DESTROY => Done(() => PInvoke.PostQuitMessage(0)),
        _ => null,
    };

    private static nint Done(Action action)
    {
        action();
        return 0;
    }

    private void Close()
    {
        SavePlace();
        _ = PInvoke.DestroyWindow(Handle);
    }

    private void SavePlace()
    {
        _settings = _settings with { Window = Place };
        _save(_settings);
    }

    private void DpiChanged(int dpi, RECT suggested)
    {
        _dpiScale = dpi / 96f;
        _text.Dispose();
        _code.Dispose();
        (_text, _code) = (new TextPainter(_dpiScale), new TextPainter(_dpiScale, TextPainter.Code));
        _ = PInvoke.SetWindowPos(Handle, HWND.Null, suggested.left, suggested.top, suggested.Width, suggested.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Redraw();
    }

    private void ApplyTheme()
    {
        _palette = Palette.For(_settings.Theme);
        int dark = _palette.IsDark ? 1 : 0;
        _ = PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(int));
        Redraw();
    }

    private void Redraw()
    {
        _onlyDiffMoved = false;
        _ = PInvoke.InvalidateRect(Handle, (RECT*)null, false);
    }

    // The file list costs twice as much as the diff, and would make scrolling the diff miss frames.
    private void RedrawDiff()
    {
        var area = _changes.DiffArea;
        var box = new RECT(area.Left, area.Top, area.Right, area.Bottom);
        _ = PInvoke.InvalidateRect(Handle, &box, false);
    }

    private void Paint()
    {
        var size = ClientSize;
        var dc = PInvoke.BeginPaint(Handle, out var paint);
        if (size.Width > 0 && size.Height > 0)
        {
            if (_frame?.Size != size)
            {
                _frame?.Dispose();
                _frame = new DibSurface(size);
                _onlyDiffMoved = false;
            }

            Compose(_frame);
            // Until something asks for all of it again.
            _onlyDiffMoved = true;
            _ = PInvoke.BitBlt(dc, 0, 0, size.Width, size.Height, _frame.Dc, 0, 0, ROP_CODE.SRCCOPY);
        }

        _ = PInvoke.EndPaint(Handle, paint);
    }

    private void Compose(DibSurface frame)
    {
        var canvas = new Canvas(frame, _dpiScale, _palette, _text, _code);
        if (_onlyDiffMoved)
        {
            _changes.DrawDiff(canvas);
        }
        else
        {
            var area = new Rectangle(Point.Empty, frame.Size);
            frame.Fill(area, _palette.Background);
            _changes.Draw(canvas, Rectangle.FromLTRB(0, TitleBar.Height(_dpiScale), area.Right, area.Bottom));
            TitleBar.Draw(frame, _dpiScale, _text, _title, IsMaximized, _hovered);
        }

        // GDI batches its text, and the pixels are read by the next frame's strokes.
        _ = PInvoke.GdiFlush();
    }
}