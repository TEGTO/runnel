using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.LibraryLoader;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Native;

// Null instead of an item is a line between two groups. Keys are shown at the right. An "&" stands in front of the letter that chooses it.
// Without Run it is shown, but can't be chosen. With Items it opens another menu.
internal sealed record MenuItem(string Text, string Keys, Action? Run, bool IsChecked = false, IReadOnlyList<MenuItem?>? Items = null);

internal static unsafe class ContextMenu
{
    private const int SetPreferredAppMode = 135;
    private const int FlushMenuThemes = 136;
    private const int ForceDark = 2;
    private const int ForceLight = 3;

    // Returns once an item was chosen (and not yet run) or the menu was closed. The point is on the screen.
    public static MenuItem? Ask(HWND owner, Point at, IReadOnlyList<MenuItem?> items, bool isDark)
    {
        UseTheme(isDark);
        // In the order of their numbers, which start at 1.
        var all = new List<MenuItem?>();
        var menu = Create(items, all);
        var chosen = PInvoke.TrackPopupMenuEx(menu, (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON), at.X, at.Y, owner, null).Value;
        _ = PInvoke.DestroyMenu(menu);
        return chosen == 0 ? null : all[chosen - 1];
    }

    private static HMENU Create(IReadOnlyList<MenuItem?> items, List<MenuItem?> all)
    {
        var menu = PInvoke.CreatePopupMenu();
        foreach (var item in items)
        {
            all.Add(item);
            var id = (nuint)all.Count;
            var flags = item switch
            {
                null => MENU_ITEM_FLAGS.MF_SEPARATOR,
                { Items: not null } => MENU_ITEM_FLAGS.MF_POPUP,
                { Run: null } => MENU_ITEM_FLAGS.MF_GRAYED,
                { IsChecked: true } => MENU_ITEM_FLAGS.MF_CHECKED,
                _ => MENU_ITEM_FLAGS.MF_STRING,
            };
            fixed (char* text = item is { Keys.Length: > 0 } ? $"{item.Text}\t{item.Keys}" : item?.Text)
            {
                _ = PInvoke.AppendMenu(menu, flags, item?.Items == null ? id : (nuint)(nint)Create(item.Items, all), text);
            }
        }

        return menu;
    }

    // Windows has no documented way to a dark menu; Explorer and other programs use these two functions, which have numbers but no names.
    private static void UseTheme(bool isDark)
    {
        HMODULE library;
        fixed (char* name = "uxtheme.dll")
        {
            library = PInvoke.LoadLibraryEx(name, HANDLE.Null, LOAD_LIBRARY_FLAGS.LOAD_LIBRARY_SEARCH_SYSTEM32);
        }

        var set = PInvoke.GetProcAddress(library, new PCSTR((byte*)SetPreferredAppMode));
        var flush = PInvoke.GetProcAddress(library, new PCSTR((byte*)FlushMenuThemes));
        if (!set.IsNull && !flush.IsNull)
        {
            _ = ((delegate* unmanaged[Stdcall]<int, int>)set.Value)(isDark ? ForceDark : ForceLight);
            ((delegate* unmanaged[Stdcall]<void>)flush.Value)();
        }
    }
}