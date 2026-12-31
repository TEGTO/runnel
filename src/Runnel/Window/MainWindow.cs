using Runnel.Branches;
using Runnel.Changes;
using Runnel.Git;
using Runnel.History;
using Runnel.Native;
using Runnel.People;
using Runnel.Remotes;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Worktrees;
using System.Collections.Concurrent;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Runnel.Window;

// What the window works with. Git is null when it isn't installed or too old.
internal sealed record WindowServices(Action<AppSettings> Save, RepositoryBook Book, GitRunner? Git)
{
    public Action<string> Log { get; init; } = _ => { };

    // Only for addresses that Runnel has built itself.
    public Action<string> OpenPage { get; init; } = page => Shell.Open(page);

    // Null when no pictures of people are wanted at all.
    public Func<string, string?, PictureSource, byte[]?>? FindPicture { get; init; }

    // Where the program that Git asks can find this window.
    public string? QuestionAddress { get; init; }
}

internal sealed unsafe partial class MainWindow : IDisposable
{
    private const string Title = "Runnel";
    private const uint WmPosted = PInvoke.WM_APP;

    private readonly NativeWindow _window;
    private readonly WindowServices _services;
    private readonly ConcurrentQueue<Action> _posted = [];
    private AppSettings _settings;
    private Palette _palette;
    private float _dpiScale;
    private Fonts _fonts;
    private DibSurface? _frame;
    // What has changed since the last frame. Neither when Windows itself asks for a new one, which then has to be complete.
    private bool _isStale;
    private bool _isDiffMoved;
    private Rectangle _branchButton;

    public MainWindow(AppSettings settings, WindowServices services)
    {
        (_settings, _services, _palette) = (settings, services, Palette.For(settings.Theme));
        _pictures = services.FindPicture is { } find ? new Pictures(find, Post, Redraw) : null;
        var bounds = new Rectangle(PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT, MinWidth, MinHeight);
        _window = new NativeWindow("Runnel.Main", new WindowOptions(Style: WINDOW_STYLE.WS_OVERLAPPEDWINDOW | WINDOW_STYLE.WS_CLIPCHILDREN, Bounds: bounds), OnMessage);
        _dpiScale = PInvoke.GetDpiForWindow(Handle) / 96f;
        _fonts = new Fonts(_dpiScale);
        _host = new PopupHost(Handle, Redraw, ClosePopup);
        _changes = new ChangesView(new ChangesActions
        {
            ReadDiff = (file, head, isForced) => _worker?.ReadDiff(file, head, null, _settings.Diff.HidesWhitespace, isForced),
            Diff = CreateDiffActions(),
            Redraw = Redraw,
            Commit = () => Commit(),
            Undo = Undo,
            Discard = () => AskToDiscard(_changes!.SelectedFiles),
            ShowFileMenu = ShowFileMenu,
            ShowHeaderMenu = ShowHeaderMenu,
            ShowLinesMenu = ShowLinesMenu,
            ChooseTab = ShowTab,
            SaveIsTree = isTree => SaveSettings(_settings with { IsTree = isTree }),
            ShowInExplorer = file => Shell.ShowInExplorer(FullPath(file)),
            Stashes = CreateStashActions(),
            ReadStashDiff = ReadDiff,
            ShowStashFileMenu = (file, at) => Choose(at, ItemsFor(file)),
            Suggestions = () => Suggestions,
            AddCoAuthor = AskForCoAuthor,
        })
        { IsTree = settings.IsTree };
        _changes.Attach(Handle, Key);
        _history = CreateHistory();
        _history.Attach(Handle, Key, settings.IsGraph, settings.ShowsAllBranches);
        _ = PInvoke.SetWindowText(Handle, Title);
        PInvoke.DragAcceptFiles(Handle, true);
        // Windows asked for the frame while the window was being created, before it could answer.
        _ = PInvoke.SetWindowPos(Handle, HWND.Null, 0, 0, (int)(MinWidth * _dpiScale), (int)(MinHeight * _dpiScale),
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

    // Runs it on the window's thread. For other threads.
    public void Post(Action action)
    {
        _posted.Enqueue(action);
        _ = PInvoke.PostMessage(Handle, WmPosted, 0, 0);
    }

    public void Dispose()
    {
        _searching?.Cancel();
        _searching?.Dispose();
        _listening?.Cancel();
        _listening?.Dispose();
        CloseQuestion();
        ClosePopup();
        foreach (var sync in _syncs.Values)
        {
            sync.Stop();
        }

        _worker?.Dispose();
        _changes.Dispose();
        _history.Dispose();
        _window.Dispose();
        _frame?.Dispose();
        _fonts.Dispose();
    }

    private nint? OnMessage(uint msg, WPARAM wParam, LPARAM lParam) => OnFrameMessage(msg, wParam, lParam) ?? OnInputMessage(msg, wParam, lParam) ?? msg switch
    {
        WmPosted => Done(RunPosted),
        PInvoke.WM_ACTIVATEAPP => Done(wParam.Value == 0 ? SaveDraft : Refresh),
        PInvoke.WM_PAINT => Done(Paint),
        PInvoke.WM_ERASEBKGND => 1, // Paint covers everything; erasing first would flicker
        PInvoke.WM_SIZE => Done(Redraw),
        PInvoke.WM_TIMER when wParam.Value == DragTimer => Done(DragOn),
        PInvoke.WM_TIMER when wParam.Value == FetchTimer => Done(PlanFetch),
        PInvoke.WM_TIMER => Done(wParam.Value == NoticeTimer ? Forget : ShowTip),
        PInvoke.WM_MEASUREITEM when _contextMenu is { } menu => Done(() => menu.Measure((MEASUREITEMSTRUCT*)lParam.Value)),
        PInvoke.WM_DRAWITEM when _contextMenu is { } menu => Done(() => menu.Draw((DRAWITEMSTRUCT*)lParam.Value)),
        PInvoke.WM_MENUCHAR when _contextMenu is { } menu => menu.Choose((char)(wParam.Value & 0xFFFF), lParam.Value),
        PInvoke.WM_SETTINGCHANGE => Done(ApplyTheme),
        PInvoke.WM_DPICHANGED => Done(() => DpiChanged((int)(wParam.Value & 0xFFFF), *(RECT*)lParam.Value)),
        PInvoke.WM_CLOSE => Done(Close),
        PInvoke.WM_ENDSESSION when wParam.Value != 0 => Done(SaveAll), // Windows ends the process without closing the window
        PInvoke.WM_DESTROY => Done(() => PInvoke.PostQuitMessage(0)),
        _ => null,
    };

    private static nint Done(Action action)
    {
        action();
        return 0;
    }

    private void RunPosted()
    {
        while (_posted.TryDequeue(out var action))
        {
            action();
        }
    }

    private void Close()
    {
        var (syncing, sync) = _syncs.OrderBy(s => s.Value.IsForAll).FirstOrDefault(s => s.Value.MustFinish);
        if ((_writingIn ?? syncing) is not { } busy)
        {
            CloseNow();
            return;
        }

        var what = _writingIn == null && sync.IsForAll ? "Runnel is still pulling repositories." : $"Git is changing \"{Path.GetFileName(busy)}\" right now.";
        Ask("Runnel is still working", [new TextLines($"{what} Closing Runnel could stop it halfway.")], "Close anyway", _ => CloseNow(), isDangerous: true);
    }

    private void CloseNow()
    {
        SaveAll();
        _ = PInvoke.DestroyWindow(Handle);
    }

    private void SaveAll()
    {
        RunAfterFrame();
        SaveDraft();
        SavePlace();
    }

    private void SavePlace() => SaveSettings(_settings with { Window = Place, SidebarWidth = _sidebar ?? _settings.SidebarWidth });

    private void SaveSettings(AppSettings settings)
    {
        if (settings != _settings)
        {
            _settings = settings;
            _services.Save(settings);
        }
    }

    private void DpiChanged(int dpi, RECT suggested)
    {
        _dpiScale = dpi / 96f;
        _fonts.Dispose();
        _fonts = new Fonts(_dpiScale);
        _ = PInvoke.SetWindowPos(Handle, HWND.Null, suggested.left, suggested.top, suggested.Width, suggested.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Redraw();
    }

    private void ApplyTheme()
    {
        _palette = Palette.For(_settings.Theme);
        int dark = _palette.IsDark ? 1 : 0;
        _ = PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(int));
        foreach (var field in Fields)
        {
            field.Repaint();
        }

        Redraw();
    }

    private void Redraw()
    {
        _isStale = true;
        _ = PInvoke.InvalidateRect(Handle, (RECT*)null, false);
    }

    // The file list costs twice as much as the diff, and would make scrolling the diff miss frames.
    private void RedrawDiff()
    {
        _isDiffMoved = true;
        var area = DiffArea;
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
                _isStale = true;
            }

            var isDiffOnly = _isDiffMoved && !_isStale && _popup == null && _problem == null && _tip == null;
            // Before drawing, which may ask for another frame.
            (_isDiffMoved, _isStale) = (false, false);
            Compose(_frame, isDiffOnly);
            _ = PInvoke.BitBlt(dc, 0, 0, size.Width, size.Height, _frame.Dc, 0, 0, ROP_CODE.SRCCOPY);
        }

        _ = PInvoke.EndPaint(Handle, paint);
        if (Fields.Any(f => f.IsDue))
        {
            Post(() => Fields.ToList().ForEach(f => f.Appear()));
        }

        if (_afterFrame != null)
        {
            Post(RunAfterFrame);
        }
    }

    private void Compose(DibSurface frame, bool isDiffOnly)
    {
        var canvas = new Canvas(frame, _dpiScale, _palette, _fonts, _popup == null ? _mouse : null) { FocusedStop = _popup == null ? _focusedStop : -1, Pictures = _pictures };
        if (isDiffOnly && _isHistory)
        {
            _history.DrawDiff(canvas);
        }
        else if (isDiffOnly)
        {
            _changes.DrawDiff(canvas);
        }
        else
        {
            var window = new Rectangle(Point.Empty, frame.Size);
            frame.Fill(window, _palette.Background);
            DrawContent(canvas, window);
            TitleBar.Draw(canvas, _dpiScale, IsMaximized, _hovered, menu => OpenMenu(menu, isByKeyboard: false));
            _menusEnd = MenuBar.Bounds(canvas)[^1].Right;
            if (_popup != null)
            {
                // Its own areas are the only ones that count.
                canvas = new Canvas(frame, _dpiScale, _palette, _fonts, _mouse) { Pictures = _pictures };
                _popup.Draw(canvas, window);
            }

            if (DraggedText is { } dragged && _mouse is { } at)
            {
                _ = new ToolTip(dragged, at).Draw(canvas, window);
            }

            (_stops, _stopKeys) = (canvas.Stops, canvas.StopKeys);
            var tip = _tip?.Draw(canvas, window) ?? Rectangle.Empty;
            // Windows has decided already where this frame can be seen, so what was cut out now needs another one.
            var isCut = false;
            foreach (var field in Fields)
            {
                isCut |= field.CutOut(tip);
            }

            if (isCut)
            {
                Post(Redraw);
            }

            _areas = canvas.Areas;
            _hot = HotAt(_mouse);
        }

        // GDI batches its text, and the pixels are read by the next frame's strokes.
        _ = PInvoke.GdiFlush();
    }

    private void DrawContent(Canvas canvas, Rectangle window)
    {
        var top = _path == null && _services.Book.All.Count == 0 ? TitleBar.Height(_dpiScale) : Toolbar.Bottom(canvas);
        var area = Rectangle.FromLTRB(0, top, window.Right, window.Bottom);
        if (Notice is { } notice)
        {
            var bar = area with { Height = canvas.Scaled(NoticeBar.Height) };
            NoticeBar.Draw(canvas, notice, bar);
            area = Rectangle.FromLTRB(0, bar.Bottom, window.Right, window.Bottom);
        }

        if (_problem != null || _path == null)
        {
            _changes.HideFields();
            _history.Search!.Hide();
        }

        if (_problem != null)
        {
            BlankView.DrawProblem(canvas, area, _problem);
        }
        else if (_path == null)
        {
            BlankView.DrawStart(canvas, area, StartCards);
        }
        else
        {
            var width = SidebarWidth(window.Width);
            if (_isHistory)
            {
                _history.Draw(canvas, area, width, _changes.Status?.Files.Count ?? 0, isCovered: _popup != null);
            }
            else
            {
                _changes.Draw(canvas, area, width, isCovered: _popup != null);
            }

            _ = canvas.Area(new HotArea(new Rectangle(canvas.Scaled(width) - canvas.Scaled(3), area.Top, canvas.Scaled(6), area.Height), DragSidebar, IsDivider: true));
        }

        if (top == Toolbar.Bottom(canvas))
        {
            var open = _popup switch
            {
                RepositoryPopup => ToolbarList.Repositories,
                BranchPopup => ToolbarList.Branches,
                WorktreePopup => ToolbarList.Worktrees,
                SyncPopup => ToolbarList.Sync,
                _ => ToolbarList.None,
            };
            var state = new ToolbarState(MainPath, BranchName, _changes.Status is { Branch: null, Head: not null }, _isMissing, open, SyncButton) { Worktree = HasWorktrees && !_isMissing ? Path.GetFileName(_path) : null, Rebased = Stopped is { Kind: OperationKind.Rebase } rebase ? rebase.Theirs : null };
            _branchButton = Toolbar.Draw(canvas, state, SidebarWidth(window.Width), ToolbarPlaces.Width,
                new ToolbarActions(OpenRepositoryList, at => Choose(at, ItemsFor(_services.Book.Find(ListedPath!) ?? new Repository(ListedPath!))), OpenBranchList, at =>
                {
                    if (CurrentBranch is { } branch)
                    {
                        ChooseForBranch(at, branch);
                    }
                }, OpenSyncList, OpenWorktreeList));
        }
    }
}