using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.LibraryLoader;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Native;

// Null instead of an item is a line between two groups. Keys are shown at the right. In the menus of the title bar, an "&" stands in front of the letter that chooses it.
// Without Run it is shown, but can't be chosen. With Items it opens another menu.
internal sealed record MenuItem(string Text, string Keys, Action? Run, bool IsChecked = false, IReadOnlyList<MenuItem?>? Items = null);

internal sealed record MenuLook(TextPainter Font, float Scale, bool IsDark, uint Background, uint Selected, uint Line, uint Text, uint QuietText);

// Windows runs the menu, with its keys, submenus and the edges of the screen; the owner passes on the messages in which it asks for the look.
// Sizes are those of the menus of Desktop Plus, for 96 dpi.
internal sealed unsafe class ContextMenu(MenuLook look)
{
    private const string MenuClass = "#32768";
    private const int SetPreferredAppMode = 135;
    private const int FlushMenuThemes = 136;
    private const int ForceDark = 2;
    private const int ForceLight = 3;
    private const int RowHeight = 28;
    private const int DividerHeight = 17;
    private const int DividerLine = 8;
    private const int Side = 20;
    private const int KeysGap = 30;
    // Above the first row and below the last one, without the frame that Windows draws.
    private const int Padding = 9;
    private const int ExecuteItem = 2;
    private const int SelectItem = 3;

    // In the order of their numbers, which start at 1, and whether they are the first or last of their menu.
    private readonly List<(MenuItem? Item, bool IsFirst, bool IsLast)> _all = [];
    private readonly Dictionary<nint, IReadOnlyList<MenuItem?>> _menus = [];

    // Returns once an item was chosen (and not yet run) or the menu was closed. The point is on the screen.
    public MenuItem? Ask(HWND owner, Point at, IReadOnlyList<MenuItem?> items)
    {
        UseTheme(look.IsDark);
        var background = PInvoke.CreateSolidBrush(TextPainter.ColorRef(look.Background));
        var menu = Create(items, background);
        var chosen = PInvoke.TrackPopupMenuEx(menu, (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON), at.X, at.Y, owner, null).Value;
        _ = PInvoke.DestroyMenu(menu);
        _ = PInvoke.DeleteObject(new HGDIOBJ(background.Value));
        return chosen == 0 ? null : _all[chosen - 1].Item;
    }

    // WM_MEASUREITEM
    public void Measure(MEASUREITEMSTRUCT* place)
    {
        var (item, isFirst, isLast) = _all[(int)place->itemData - 1];
        place->itemHeight = (uint)(Scaled(item == null ? DividerHeight : RowHeight) + (isFirst ? Scaled(Padding) : 0) + (isLast ? Scaled(Padding) : 0));
        if (item != null)
        {
            var keys = item.Keys.Length > 0 ? look.Font.Measure(item.Keys) + Scaled(KeysGap) : 0;
            // Windows adds the width of a tick, but takes a little for its frame. How much depends on its version and the scale, so there is some room left.
            place->itemWidth = (uint)(look.Font.Measure(item.Text) + keys + (2 * Scaled(Side + 3)) - PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXMENUCHECK));
        }
    }

    // WM_DRAWITEM
    public void Draw(DRAWITEMSTRUCT* place)
    {
        var (item, isFirst, isLast) = _all[(int)place->itemData - 1];
        var dc = place->hDC;
        if (isFirst)
        {
            RoundFrames();
        }

        var all = Rectangle.FromLTRB(place->rcItem.left, place->rcItem.top, place->rcItem.right, place->rcItem.bottom);
        var row = Rectangle.FromLTRB(all.Left, all.Top + (isFirst ? Scaled(Padding) : 0), all.Right, all.Bottom - (isLast ? Scaled(Padding) : 0));
        Fill(dc, all, look.Background);
        if (item == null)
        {
            Fill(dc, row with { Y = row.Y + Scaled(DividerLine), Height = Scaled(1) }, look.Line);
            return;
        }

        var isEnabled = IsEnabled(item);
        if (isEnabled && place->itemState.HasFlag(ODS_FLAGS.ODS_SELECTED))
        {
            Fill(dc, row, look.Selected);
        }

        var color = isEnabled ? look.Text : look.QuietText;
        var inner = Rectangle.Inflate(row, -Scaled(Side), 0);
        look.Font.Draw(dc, item.Text, inner, color, DRAW_TEXT_FORMAT.DT_LEFT);
        look.Font.Draw(dc, item.Items == null ? item.Keys : "›", inner, look.QuietText, DRAW_TEXT_FORMAT.DT_RIGHT);
        if (item.IsChecked)
        {
            look.Font.Draw(dc, "✓", row with { Width = Scaled(Side) }, color, DRAW_TEXT_FORMAT.DT_CENTER);
        }

        if (item.Items != null)
        {
            // Or Windows draws its own arrow over it.
            _ = PInvoke.ExcludeClipRect(dc, all.Left, all.Top, all.Right, all.Bottom);
        }
    }

    // WM_MENUCHAR: Windows doesn't know the first letters of items it doesn't draw. The only item with it is chosen, of several the first is selected.
    public nint? Choose(char letter, nint menu)
    {
        var found = _menus[menu].Index().Where(i => IsEnabled(i.Item) && i.Item!.Text.StartsWith(letter.ToString(), StringComparison.CurrentCultureIgnoreCase)).Select(i => i.Index).ToList();
        var what = found.Count == 1 ? ExecuteItem : SelectItem;
        return found.Count == 0 ? null : (what << 16) | found[0];
    }

    private static bool IsEnabled(MenuItem? item) => item is { Run: not null } or { Items: not null };

    // Windows gives menus whose rows it doesn't draw the square grey frame of old programs. Windows 10 knows neither of the two and keeps it.
    // All menus are looked for: while one fades in, its rows are drawn into a picture that belongs to no window.
    private void RoundFrames()
    {
        for (var window = Next(HWND.Null); !window.IsNull; window = Next(window))
        {
            uint process;
            if (PInvoke.GetWindowThreadProcessId(window, &process) == PInvoke.GetCurrentThreadId())
            {
                RoundFrame(window);
            }
        }

        static HWND Next(HWND before) => PInvoke.FindWindowEx(HWND.Null, before, MenuClass, null);
    }

    private void RoundFrame(HWND window)
    {
        var corners = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
        _ = PInvoke.DwmSetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners, sizeof(DWM_WINDOW_CORNER_PREFERENCE));
        var border = TextPainter.ColorRef(look.Background);
        _ = PInvoke.DwmSetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &border, (uint)sizeof(COLORREF));
    }

    private int Scaled(int size) => (int)MathF.Round(size * look.Scale);

    private static void Fill(HDC dc, Rectangle part, uint color)
    {
        var brush = PInvoke.CreateSolidBrush(TextPainter.ColorRef(color));
        var box = new RECT(part.Left, part.Top, part.Right, part.Bottom);
        _ = PInvoke.FillRect(dc, &box, brush);
        _ = PInvoke.DeleteObject(new HGDIOBJ(brush.Value));
    }

    private HMENU Create(IReadOnlyList<MenuItem?> items, HBRUSH background)
    {
        var menu = PInvoke.CreatePopupMenu();
        var info = new MENUINFO { cbSize = (uint)sizeof(MENUINFO), fMask = MENUINFO_MASK.MIM_BACKGROUND, hbrBack = background };
        _ = PInvoke.SetMenuInfo(menu, &info);
        _menus[(nint)menu.Value] = items;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            _all.Add((item, i == 0, i == items.Count - 1));
            var number = (nuint)_all.Count;
            var flags = MENU_ITEM_FLAGS.MF_OWNERDRAW | item switch
            {
                null => MENU_ITEM_FLAGS.MF_SEPARATOR,
                { Items: not null } => MENU_ITEM_FLAGS.MF_POPUP,
                { Run: null } => MENU_ITEM_FLAGS.MF_GRAYED,
                _ => 0,
            };
            _ = PInvoke.AppendMenu(menu, flags, item?.Items == null ? number : (nuint)(nint)Create(item.Items, background), new PCWSTR((char*)number));
        }

        return menu;
    }

    // Windows has no documented way to a dark frame; Explorer and other programs use these two functions, which have numbers but no names.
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