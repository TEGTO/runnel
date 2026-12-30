using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Memory;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Native;

internal static unsafe class Shell
{
    private const uint CfUnicodeText = 13;

    // Starts whatever Windows has for it: a program, a folder or a page. Never pass an address or a path that was not checked.
    public static void Open(string target, string? folder = null)
    {
        fixed (char* verb = "open", file = target, start = folder)
        {
            _ = PInvoke.ShellExecute(HWND.Null, verb, file, null, start, SHOW_WINDOW_CMD.SW_SHOWNORMAL);
        }
    }

    public static void CopyText(HWND owner, string text)
    {
        if (!PInvoke.OpenClipboard(owner))
        {
            return;
        }

        _ = PInvoke.EmptyClipboard();
        var memory = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE | GLOBAL_ALLOC_FLAGS.GMEM_ZEROINIT, (nuint)(text.Length + 1) * sizeof(char));
        text.CopyTo(new Span<char>(PInvoke.GlobalLock(memory), text.Length));
        _ = PInvoke.GlobalUnlock(memory);
        if (PInvoke.SetClipboardData(CfUnicodeText, new HANDLE(memory.Value)).IsNull)
        {
            _ = PInvoke.GlobalFree(memory); // still ours: the clipboard only takes it over on success
        }

        _ = PInvoke.CloseClipboard();
    }

    // False if it is still there. Windows shows the progress, and asks when the folder is too large for the Recycle Bin.
    public static bool Recycle(HWND owner, string path)
    {
        fixed (char* from = path + "\0\0")
        {
            var operation = new SHFILEOPSTRUCTW
            {
                hwnd = owner,
                wFunc = PInvoke.FO_DELETE,
                pFrom = from,
                fFlags = (ushort)(FILEOPERATION_FLAGS.FOF_ALLOWUNDO | FILEOPERATION_FLAGS.FOF_NOCONFIRMATION | FILEOPERATION_FLAGS.FOF_WANTNUKEWARNING),
            };
            return PInvoke.SHFileOperation(&operation) == 0 && !operation.fAnyOperationsAborted;
        }
    }

    // Null when nothing was chosen.
    public static string? AskForFolder(HWND owner, string title)
    {
        var id = typeof(FileOpenDialog).GUID;
        IFileOpenDialog* dialog;
        var wanted = IFileOpenDialog.IID_Guid;
        _ = PInvoke.CoInitializeEx(null, COINIT.COINIT_APARTMENTTHREADED);
        if (PInvoke.CoCreateInstance(&id, null, CLSCTX.CLSCTX_INPROC_SERVER, &wanted, (void**)&dialog).Failed)
        {
            return null;
        }

        IShellItem* item = null;
        PWSTR path = default;
        try
        {
            fixed (char* text = title)
            {
                dialog->SetTitle(text);
            }

            dialog->SetOptions(FILEOPENDIALOGOPTIONS.FOS_PICKFOLDERS | FILEOPENDIALOGOPTIONS.FOS_FORCEFILESYSTEM);
            // Closing it without an answer counts as a failure.
            if (((delegate* unmanaged[Stdcall]<void*, HWND, HRESULT>)(*(void***)dialog)[3])(dialog, owner).Failed)
            {
                return null;
            }

            dialog->GetResult(&item);
            item->GetDisplayName(SIGDN.SIGDN_FILESYSPATH, &path);
            return path.ToString();
        }
        finally
        {
            PInvoke.CoTaskMemFree(path.Value);
            if (item != null)
            {
                _ = item->Release();
            }

            _ = dialog->Release();
        }
    }
}