using Windows.Win32;

namespace Runnel.App;

internal static class MessageLoop
{
    // Blocks in GetMessage, so an idle window burns no CPU.
    public static void Run()
    {
        while (PInvoke.GetMessage(out var msg, default, 0, 0) > 0)
        {
            _ = PInvoke.TranslateMessage(msg);
            _ = PInvoke.DispatchMessage(msg);
        }
    }
}