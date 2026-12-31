using Runnel.Git;
using Runnel.Native;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Window;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Runnel.Integration.Tests.Window;

[Category("Window")]
public sealed partial class MainWindowTests
{
    private const uint WmClose = 0x0010;
    private const uint WmPaint = 0x000F;
    private const uint WmNcHitTest = 0x0084;
    private const uint WmNcMouseMove = 0x00A0;
    private const uint WmNcMouseLeave = 0x02A2;
    private const uint WmNcLeftDown = 0x00A1;
    private const uint WmNcLeftUp = 0x00A2;
    private const uint Remove = 1;
    private const uint WmDpiChanged = 0x02E0;
    private const uint ClientOnlyFullContent = 3;
    private const nint HitCaption = 2;
    private const nint HitMinimize = 8;
    private const nint HitMaximize = 9;
    private const nint HitTop = 12;
    private const nint HitTopLeft = 13;
    private const nint HitClose = 20;

    private static readonly WindowPlace Place = new(100, 100, 1000, 700, IsMaximized: false);

    private MainWindow _window = null!;
    private readonly List<string> _opened = [];
    private AppSettings? _saved;
    private RepositoryBook _book = null!;

    [SetUp]
    public void SetUp()
    {
        _saved = null;
        _opened.Clear();
        _book = new RepositoryBook([], _ => { });
        _window = new MainWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place }, Services());
        _window.Show();
    }

    // A double click must not start a real editor.
    private WindowServices Services() => new(changed => _saved = changed, _book, new GitRunner(GitExecutable.Find()!)) { OpenFile = _opened.Add, RunEditor = (_, paths) => _opened.AddRange(paths) };

    [TearDown]
    public void TearDown() => _window.Dispose();

    private nint Handle
    {
        get
        {
            unsafe
            {
                return (nint)_window.Handle.Value;
            }
        }
    }

    private float Scale => GetDpiForWindow(Handle) / 96f;

    [Test]
    public void Close_NothingWasMoved_HasNothingToSave()
    {
        _ = SendMessageW(Handle, WmClose, 0, 0);

        Assert.That(_saved, Is.Null);
    }

    [Test]
    public void HitTest_PartsOfTheTitleBar_AreWhatWindowsExpects()
    {
        _ = GetClientRect(Handle, out var client);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Hit(600, 14), Is.EqualTo(HitCaption));
            Assert.That(Hit(300, 1), Is.EqualTo(HitTop));
            Assert.That(Hit(1, 1), Is.EqualTo(HitTopLeft));
            Assert.That(Hit((client.Right / Scale) - 10, 14), Is.EqualTo(HitClose));
        }
    }

    [Test]
    public void Paint_MouseOverClose_TurnsItRedUntilTheMouseLeaves()
    {
        _ = GetClientRect(Handle, out var client);
        var corner = new Point(client.Right - 3, (int)(6 * Scale));
        _ = SendMessageW(Handle, WmNcMouseMove, HitClose, 0);
        var hovered = PixelAt(corner);
        _ = SendMessageW(Handle, WmNcMouseLeave, 0, 0);

        Assert.That((hovered, PixelAt(corner)), Is.EqualTo((Palette.CloseHover & 0xFFFFFF, Palette.TitleBar & 0xFFFFFF)));
    }

    [Test]
    public void DpiChanged_LargerScale_TakesTheSizeWindowsSuggests()
    {
        var suggested = new Area(50, 60, 1350, 960);
        unsafe
        {
            _ = SendMessageW(Handle, WmDpiChanged, 120, (nint)(&suggested));
        }

        _ = SendMessageW(Handle, WmClose, 0, 0);

        Assert.That((_saved!.Window!.Width, _saved.Window.Height), Is.EqualTo((1300, 900)));
    }

    [Test]
    public void CaptionButtons_Clicked_MaximizeRestoreAndMinimize()
    {
        Click(HitMaximize);
        var isMaximized = IsZoomed(Handle);
        Click(HitMaximize);
        var isRestored = !IsZoomed(Handle);
        Click(HitMinimize);
        var isMinimized = IsIconic(Handle);
        _window.BringToFront();

        Assert.That((isMaximized, isRestored, isMinimized, IsIconic(Handle)), Is.EqualTo((true, true, true, false)));
    }

    [Test]
    public void CaptionButtons_ReleasedOverAnotherOne_DoNothing()
    {
        _ = SendMessageW(Handle, WmNcLeftDown, HitClose, 0);
        _ = SendMessageW(Handle, WmNcLeftUp, HitMaximize, 0);
        Pump();

        Assert.That((IsZoomed(Handle), _saved), Is.EqualTo((false, (AppSettings?)null)));
    }

    [Test]
    public void Close_MinimizedFromMaximized_RemembersThatItWasMaximized()
    {
        Click(HitMaximize);
        Click(HitMinimize);

        _ = SendMessageW(Handle, WmClose, 0, 0);

        Assert.That(_saved!.Window, Is.EqualTo(Place with { IsMaximized = true }));
    }

    [Test]
    public void Show_MaximizedLastTime_IsMaximizedAgain()
    {
        using var window = new MainWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Light, Window = Place with { IsMaximized = true } }, new WindowServices(_ => { }, _book, Git: null));
        window.Show();

        unsafe
        {
            Assert.That(IsZoomed((nint)window.Handle.Value), Is.True);
        }
    }

    private void Click(nint button)
    {
        _ = SendMessageW(Handle, WmNcLeftDown, button, 0);
        _ = SendMessageW(Handle, WmNcLeftUp, button, 0);
        Pump();
    }

    private static void Pump()
    {
        while (PeekMessageW(out var message, 0, 0, 0, Remove))
        {
            _ = DispatchMessageW(in message);
        }
    }

    private nint Hit(float x, float y)
    {
        var at = new ScreenPoint((int)(x * Scale), (int)(y * Scale));
        _ = ClientToScreen(Handle, ref at);
        return SendMessageW(Handle, WmNcHitTest, 0, (at.Y << 16) | (at.X & 0xFFFF));
    }

    private uint PixelAt(Point at)
    {
        _ = SendMessageW(Handle, WmPaint, 0, 0);
        var dc = GetDC(Handle);
        var color = GetPixel(dc, at.X, at.Y);
        _ = ReleaseDC(Handle, dc);
        return ((color & 0xFF) << 16) | (color & 0xFF00) | (color >> 16);
    }

    // What was drawn last, also under other windows. PixelAt draws the whole window first.
    private uint[] Shown(IEnumerable<Point> places)
    {
        _ = GetClientRect(Handle, out var client);
        using var picture = new DibSurface(new Size(client.Right, client.Bottom));
        unsafe
        {
            Assert.That(PrintWindow(Handle, (nint)picture.Dc.Value, ClientOnlyFullContent));
        }

        return [.. places.Select(p => picture.Pixels()[(p.Y * client.Right) + p.X])];
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Area(int Left, int Top, int Right, int Bottom);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct ScreenPoint(int X, int Y);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out Area area);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ClientToScreen(nint window, ref ScreenPoint point);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(nint window, nint dc, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InvalidateRect(nint window, nint area, [MarshalAs(UnmanagedType.Bool)] bool erase);

    [LibraryImport("gdi32.dll")]
    private static partial uint GetPixel(nint dc, int x, int y);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Message(nint Window, uint Id, nint WParam, nint LParam, uint Time, int X, int Y);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsZoomed(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out Message message, nint window, uint first, uint last, uint remove);

    [LibraryImport("user32.dll")]
    private static partial nint DispatchMessageW(in Message message);
}