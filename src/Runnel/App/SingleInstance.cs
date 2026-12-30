using Runnel.Native;
using System.Diagnostics;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.DataExchange;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.App;

// One window per user session: a second copy hands its folders to the first and ends.
internal sealed unsafe class SingleInstance : IDisposable
{
    private const nuint OpenFolders = 0x524E4E4C;
    private const char Separator = '\n'; // can't be part of a path
    private const int MaxCharacters = 1 << 20;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(10);

    private readonly string _name;
    // Its existence is the claim; nobody ever waits for it, so it doesn't matter which thread holds it.
    private readonly Mutex? _claim;
    private NativeWindow? _receiver;

    private SingleInstance(string name, Mutex? claim) => (_name, _claim) = (name, claim);

    // Null when a running copy took the folders. If that copy doesn't answer, this one opens a window of its own.
    public static SingleInstance? Claim(string name, IReadOnlyList<string> paths, TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        do
        {
            var claim = new Mutex(false, @"Local\" + name, out var isFirst);
            if (isFirst)
            {
                return new SingleInstance(name, claim);
            }

            claim.Dispose();
            var receiver = Find(name);
            if (!receiver.IsNull)
            {
                return Send(receiver, string.Join(Separator, paths), timeout) ? null : new SingleInstance(name, null);
            }

            Thread.Sleep(RetryDelay); // the other copy is still starting, or just ending
        }
        while (clock.Elapsed < timeout);

        return new SingleInstance(name, null);
    }

    // Receives no folders when the other copy was started without any.
    public void Listen(Action<string[]> open)
    {
        if (_claim == null)
        {
            return;
        }

        _receiver = new NativeWindow(_name, new WindowOptions(Style: WINDOW_STYLE.WS_POPUP, Bounds: Rectangle.Empty), (msg, _, lParam) =>
        {
            if (msg != PInvoke.WM_COPYDATA)
            {
                return null;
            }

            var data = (COPYDATASTRUCT*)lParam.Value;
            if (data->dwData != OpenFolders || data->cbData > MaxCharacters * sizeof(char))
            {
                return 0;
            }

            open(new string((char*)data->lpData, 0, (int)data->cbData / sizeof(char)).Split(Separator, StringSplitOptions.RemoveEmptyEntries));
            return 1;
        });
    }

    public void Dispose()
    {
        _receiver?.Dispose();
        _claim?.Dispose();
    }

    private static HWND Find(string name)
    {
        fixed (char* start = name)
        {
            return PInvoke.FindWindow(start, null);
        }
    }

    private static bool Send(HWND receiver, string text, TimeSpan timeout)
    {
        uint process;
        _ = PInvoke.GetWindowThreadProcessId(receiver, &process);
        _ = PInvoke.AllowSetForegroundWindow(process); // only the copy the user just started may pass this on
        fixed (char* start = text)
        {
            var data = new COPYDATASTRUCT { dwData = OpenFolders, cbData = (uint)(text.Length * sizeof(char)), lpData = start };
            nuint accepted;
            return PInvoke.SendMessageTimeout(receiver, PInvoke.WM_COPYDATA, 0, (nint)(&data), SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_NORMAL, (uint)timeout.TotalMilliseconds, &accepted) != 0
                && accepted == 1;
        }
    }
}