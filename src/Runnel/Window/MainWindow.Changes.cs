using Runnel.Changes;
using Runnel.Git;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Runnel.Window;

// The open repository.
internal sealed unsafe partial class MainWindow
{
    private const string NothingOpen = "No repository is open";
    private const uint WmRepositoryReady = PInvoke.WM_APP;
    private const int WheelNotch = 120;
    private const int RowsPerNotch = 3;
    private const int VkPageUp = 0x21;
    private const int VkPageDown = 0x22;
    private const int VkEnd = 0x23;
    private const int VkHome = 0x24;
    private const int VkUp = 0x26;
    private const int VkDown = 0x28;

    private readonly ChangesView _changes;
    private string _title = Title;
    private RepositoryWorker? _worker;
    private int _wheel;

    // For tests: what is on screen.
    public ChangesView Changes => _changes;

    // The worker may be reading already. A folder without a repository closes the one that was open.
    public void Open(string folder, RepositoryWorker? worker)
    {
        _worker?.Dispose();
        _worker = worker;
        _changes.Message = worker == null ? $"{folder} is not a Git repository" : null;
        _changes.Status = null;
        _title = worker == null ? Title : $"{Path.GetFileName(folder)} - {Title}";
        _ = PInvoke.SetWindowText(Handle, _title);
        if (worker != null)
        {
            if (_settings.Repository != folder)
            {
                _settings = _settings with { Repository = folder };
                _save(_settings);
            }

            var window = Handle;
            worker.NotifyWith(() => PInvoke.PostMessage(window, WmRepositoryReady, 0, 0));
        }

        Redraw();
    }

    public void Fail(string message)
    {
        _changes.Message = message;
        Redraw();
    }

    private nint? OnChangesMessage(uint msg, WPARAM wParam, LPARAM lParam) => msg switch
    {
        WmRepositoryReady => Done(Collect),
        PInvoke.WM_ACTIVATEAPP when wParam.Value != 0 => Done(() => _worker?.Refresh()),
        PInvoke.WM_LBUTTONDOWN => Changed(() => _changes.Click(new Point((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF)))),
        PInvoke.WM_MOUSEWHEEL => Done(() => Wheel((short)(wParam.Value >> 16), lParam)),
        PInvoke.WM_KEYDOWN => KeyDown((int)wParam.Value),
        _ => null,
    };

    private nint Changed(Action action)
    {
        action();
        Redraw();
        return 0;
    }

    private void Collect()
    {
        while (_worker?.Collect() is { } answer)
        {
            switch (answer)
            {
                case StatusRead read:
                    _changes.Message = null;
                    _changes.Status = read.Status;
                    break;
                case DiffRead read:
                    _changes.Show(read.File, read.Diff);
                    break;
                case ReadFailed failed:
                    _changes.Message = failed.Reason;
                    break;
                default:
                    break;
            }
        }

        Redraw();
    }

    private void Wheel(int delta, LPARAM lParam)
    {
        // Touchpads send parts of a notch.
        _wheel += delta * RowsPerNotch;
        var rows = _wheel / WheelNotch;
        _wheel -= rows * WheelNotch;
        if (_changes.Scroll(ClientPoint(lParam), -rows))
        {
            RedrawDiff();
        }
        else
        {
            Redraw();
        }
    }

    private nint? KeyDown(int key)
    {
        var rows = _changes.Diff.Rows;
        return key switch
        {
            VkUp => Changed(() => _changes.Move(-1)),
            VkDown => Changed(() => _changes.Move(1)),
            VkPageUp => ScrollDiff(rows.Y - rows.View),
            VkPageDown => ScrollDiff(rows.Y + rows.View),
            VkHome => ScrollDiff(0),
            VkEnd => ScrollDiff(double.MaxValue),
            _ => null,
        };
    }

    private nint ScrollDiff(double y)
    {
        _changes.ScrollDiff(y);
        RedrawDiff();
        return 0;
    }

    // From a place on the screen.
    private Point ClientPoint(LPARAM lParam)
    {
        var point = new Point((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
        _ = PInvoke.ScreenToClient(Handle, &point);
        return point;
    }
}