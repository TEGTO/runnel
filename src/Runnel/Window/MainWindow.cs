using Runnel.App;
using Runnel.Branches;
using Runnel.Changes;
using Runnel.Git;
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

    public Action<string> OpenFile { get; init; } = path => Shell.Open(path);

    public Action<string, string[]> RunEditor { get; init; } = Shell.Run;

    // Null when no pictures of people are wanted at all.
    public Func<string, string?, PictureSource, byte[]?>? FindPicture { get; init; }

    // Null for a copy that was not installed.
    public Func<Update?>? FetchUpdate { get; init; }

    // Starts once the window is gone. With whether Runnel is started again.
    public Action<Update, bool> InstallUpdate { get; init; } = (_, _) => { };

    // Dialogs grow and shrink.
    public bool IsAnimated { get; init; }

    // Where the program that Git asks can find this window.
    public string? QuestionAddress { get; init; }
}

internal sealed unsafe partial class MainWindow : IDisposable
{
    private const string Title = "Runnel";
    private const uint WmPosted = PInvoke.WM_APP;
    private const uint WmGlide = PInvoke.WM_APP + 1;
    private const nuint SpinTimer = 6;
    // Until the diff before goes away.
    private const nuint WaitTimer = 8;
    private const uint LongWait = 150;
    private const uint SpinStep = 1000 / Icons.Turns;

    private readonly NativeWindow _window;
    private readonly WindowServices _services;
    private readonly ConcurrentQueue<Action> _posted = [];
    private AppSettings _settings;
    private Palette _palette;
    private float _dpiScale;
    private Fonts _fonts;
    private DibSurface? _frame;
    // What has changed since the last frame. Nothing when only Windows wants to see it again, which it also does without any area to draw.
    private bool _isStale;
    private bool _isDiffMoved;
    private bool _isDiffScrolled;
    private bool _isToolbarMoved;
    private bool _isListMoved;
    private readonly HashSet<Rectangle> _movedLists = [];
    private IReadOnlyList<HotArea> _areasBehind = [];
    // Of the buttons that Tab goes through, those before the toolbar.
    private int _stopsBefore;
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
            FilesWidth = () => _files ?? _settings.FilesWidth,
            ResizeFiles = ResizeFiles,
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
            Explore = Explore,
            Open = file => OpenInChosenEditor(FullPath(file)),
            IsTagged = commit => _branches?.Tagged.Contains(commit) == true,
            ShowAuthor = ShowAuthor,
            Stashes = CreateStashActions(),
            ReadStashDiff = ReadDiff,
            ShowStashFileMenu = (file, at) => Choose(at, ItemsFor(file)),
            Suggestions = () => Suggestions,
            AddCoAuthor = AskForCoAuthor,
            IsAddingCoAuthor = () => _popup is CoAuthorPopup,
            WarnsOfLongSummary = () => _settings.WarnsOfLongSummary,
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

    public void Show()
    {
        _ = PInvoke.ShowWindow(Handle, _settings.Window is { IsMaximized: true } ? SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED : SHOW_WINDOW_CMD.SW_SHOWNORMAL);
        PlanUpdate(FirstUpdateTime);
    }

    // Runs it on the window's thread. For other threads.
    public void Post(Action action)
    {
        _posted.Enqueue(action);
        _ = PInvoke.PostMessage(Handle, WmPosted, 0, 0);
    }

    public void Dispose()
    {
        StopGliding();
        _searching?.Cancel();
        _searching?.Dispose();
        _listening?.Cancel();
        _listening?.Dispose();
        CloseQuestion();
        while (_popup != null)
        {
            ClosePopup();
        }

        StopMoving();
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
        PInvoke.WM_TIMER when wParam.Value == OthersTimer => Done(FetchOthers),
        WmGlide => Done(GlideOn),
        PInvoke.WM_TIMER when wParam.Value == UpdateTimer => Done(LookForUpdate),
        PInvoke.WM_TIMER when wParam.Value == SpinTimer => Done(RedrawToolbar),
        PInvoke.WM_TIMER when wParam.Value == WaitTimer => Done(() =>
        {
            _ = PInvoke.KillTimer(Handle, WaitTimer);
            RedrawDiff();
        }),
        PInvoke.WM_TIMER when wParam.Value == CopiedTimer => Done(ForgetCopied),
        PInvoke.WM_TIMER => Done(wParam.Value == NoticeTimer ? Forget : ShowTip),
        PInvoke.WM_MEASUREITEM when _contextMenu is { } menu => Done(() => menu.Measure((MEASUREITEMSTRUCT*)lParam.Value)),
        PInvoke.WM_DRAWITEM when _contextMenu is { } menu => Done(() => menu.Draw((DRAWITEMSTRUCT*)lParam.Value)),
        PInvoke.WM_MENUCHAR when _contextMenu is { } menu => menu.Choose((char)(wParam.Value & 0xFFFF), lParam.Value),
        PInvoke.WM_SETTINGCHANGE => Done(ApplyTheme),
        PInvoke.WM_DPICHANGED => Done(() => DpiChanged((int)(wParam.Value & 0xFFFF), *(RECT*)lParam.Value)),
        PInvoke.WM_CLOSE => Done(() => Close(restarts: false)),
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

    private void Close(bool restarts)
    {
        var (syncing, sync) = _syncs.OrderBy(s => s.Value.IsForAll).FirstOrDefault(s => s.Value.MustFinish);
        if ((_writingIn ?? syncing) is not { } busy)
        {
            CloseNow(restarts);
            return;
        }

        var what = _writingIn == null && sync.IsForAll ? "Runnel is still pulling repositories." : $"Git is changing \"{Path.GetFileName(busy)}\" right now.";
        Ask("Runnel is still working", [new TextLines($"{what} Closing Runnel could stop it halfway.")], "Close anyway", _ => CloseNow(restarts), isDangerous: true);
    }

    private void CloseNow(bool restarts)
    {
        SaveAll();
        InstallUpdate(restarts);
        _ = PInvoke.DestroyWindow(Handle);
    }

    private void SaveAll()
    {
        RunAfterFrame();
        SaveDraft();
        SavePlace();
    }

    private void SavePlace() => SaveSettings(_settings with { Window = Place, SidebarWidth = _sidebar ?? _settings.SidebarWidth, FilesWidth = _files ?? _settings.FilesWidth });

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
        _palette = Palette.For(_triedTheme ?? _settings.Theme);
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
    private void RedrawDiff(bool isScrolled = false)
    {
        // Only as long as nothing else has changed since the last frame.
        _isDiffScrolled = isScrolled && (_isDiffScrolled || !_isDiffMoved);
        _isDiffMoved = true;
        var area = DiffArea;
        var box = new RECT(area.Left, area.Top, area.Right, area.Bottom);
        _ = PInvoke.InvalidateRect(Handle, &box, false);
    }

    // Only what has to be drawn with this place: all of a large window takes longer than a frame may.
    private void RedrawAt(Rectangle place)
    {
        if (_popup is { IsPart: false })
        {
            if (!_popup.IsAlone(place))
            {
                Redraw();
                return;
            }

            _isListMoved = true;
            _ = PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        }
        else if (DiffArea.Contains(place))
        {
            RedrawDiff();
        }
        else if (place.Top >= TitleBar.Height(_dpiScale) && place.Bottom <= (int)(Toolbar.Bottom96 * _dpiScale))
        {
            RedrawToolbar();
        }
        // The button with the focus is not known to a list that is drawn alone.
        else if (_focusedStop < 0 && Lists.FirstOrDefault(l => l.Area.Contains(place)).Area is { IsEmpty: false } area)
        {
            _ = _movedLists.Add(area);
            var box = new RECT(area.Left, area.Top, area.Right, area.Bottom);
            _ = PInvoke.InvalidateRect(Handle, &box, false);
        }
        else
        {
            Redraw();
        }
    }

    private IReadOnlyList<(Rectangle Area, Action<Canvas> Draw)> Lists => _isHistory ? _history.Lists : _changes.Lists;

    // What is in progress there turns.
    private void RedrawToolbar()
    {
        _ = PInvoke.KillTimer(Handle, SpinTimer);
        if (_changes is { IsBusy: true, IsCommitting: true })
        {
            // Its button turns too.
            Redraw();
            return;
        }

        _isToolbarMoved = true;
        var box = new RECT(0, 0, ClientSize.Width, (int)MathF.Ceiling(Toolbar.Bottom96 * _dpiScale));
        _ = PInvoke.InvalidateRect(Handle, &box, false);
    }

    private void Paint()
    {
        var size = ClientSize;
        var dc = PInvoke.BeginPaint(Handle, out var paint);
        if (size.Width > 0 && size.Height > 0)
        {
            var isNew = _frame?.Size != size;
            if (isNew)
            {
                _frame?.Dispose();
                _frame = new DibSurface(size);
                _isStale = true;
            }

            var isPart = !_isStale && _popup == null && _problem == null && _tip == null && !_history.IsDragging;
            var (isDiffOnly, isToolbarOnly, isRowsOnly) = (isPart && _isDiffMoved, isPart && _isToolbarMoved, isPart && _movedLists.Count > 0);
            var isListOnly = !_isStale && _isListMoved && !_isToolbarMoved && !_isDiffMoved && _popup != null && _motion == null && _tip == null && !_history.IsDragging;
            // While a dialog moves, everything else waits for the end of it: drawing the window takes longer than a frame may.
            var isChanged = _isStale || _isDiffMoved || _isToolbarMoved || _isListMoved || _movedLists.Count > 0;
            if (isChanged && (_motion == null || _movedSince == null || isNew))
            {
                // Before drawing, which may ask for another frame.
                (_isDiffMoved, _isToolbarMoved, _isListMoved, _isStale) = (false, false, false, false);
                if (isRowsOnly)
                {
                    ComposeRows(_frame!);
                }

                _movedLists.Clear();

                if (!isRowsOnly || isDiffOnly || isToolbarOnly)
                {
                    Compose(_frame!, isDiffOnly, isToolbarOnly, isListOnly);
                }
            }

            _ = PInvoke.BitBlt(dc, 0, 0, size.Width, size.Height, DrawMotion(_frame!).Dc, 0, 0, ROP_CODE.SRCCOPY);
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

    private void ComposeRows(DibSurface frame)
    {
        foreach (var (area, draw) in Lists.Where(l => _movedLists.Contains(l.Area)))
        {
            var canvas = new Canvas(frame, _dpiScale, _palette, _fonts, _mouse) { Pictures = _pictures, Held = _held };
            draw(canvas);
            // At their place among the others: what comes later lies on top.
            var first = _areas.TakeWhile(a => !area.Contains(a.Bounds)).Count();
            _areas = [.. _areas.Take(first), .. canvas.Areas, .. _areas.Skip(first).Where(a => !area.Contains(a.Bounds))];
        }

        _hot = HotAt(_mouse);
        _ = PInvoke.GdiFlush();
    }

    private void Compose(DibSurface frame, bool isDiffOnly, bool isToolbarOnly, bool isListOnly)
    {
        var focused = isToolbarOnly ? _focusedStop - _stopsBefore : _focusedStop;
        var canvas = new Canvas(frame, _dpiScale, _palette, _fonts, _popup is null or { IsPart: true } ? _mouse : null) { FocusedStop = _popup == null ? focused : -1, Pictures = _pictures, Held = _held };
        if (isToolbarOnly)
        {
            DrawToolbar(canvas, new Rectangle(Point.Empty, frame.Size));
        }

        if (isDiffOnly && _isHistory)
        {
            _history.DrawDiff(canvas, _isDiffScrolled);
        }
        else if (isDiffOnly)
        {
            _changes.DrawDiff(canvas, _isDiffScrolled);
        }
        else if (!isToolbarOnly)
        {
            var window = new Rectangle(Point.Empty, frame.Size);
            if (!isListOnly)
            {
                DrawBehind(canvas, window);
            }

            (_areas, _popupAreas) = (_areasBehind, []);
            foreach (var list in _below.Where(p => !isListOnly && p is not Dialog))
            {
                list.Draw(CanvasOn(frame), window);
            }

            if (_popup != null)
            {
                canvas = new Canvas(frame, _dpiScale, _palette, _fonts, _mouse) { Pictures = _pictures, Held = _held, IsDimmed = isListOnly };
                if (_motion is { IsOpening: true } motion)
                {
                    motion.KeepBehind(frame);
                }

                _popup.Draw(canvas, window);
                if (_motion != null && _popup is Dialog dialog)
                {
                    DrawEdits(canvas, dialog);
                }

                _popupAreas = canvas.Areas;
            }

            if (_history.IsDragging && _mouse is { } at)
            {
                _history.DrawCard(canvas, at, (_popup as BranchPopup)?.Target);
            }

            (_stops, _stopKeys) = (canvas.Stops, canvas.StopKeys);
            var tip = _tip?.Draw(canvas, window) ?? Rectangle.Empty;
            // Windows has decided already where this frame can be seen, so what was cut out now needs another one.
            var isCut = false;
            foreach (var field in Fields)
            {
                isCut |= field.CutOut(_motion == null ? tip : window);
            }

            if (isCut)
            {
                Post(Redraw);
            }

            _areas = [.. _areas, .. canvas.Areas];
            var hot = HotAt(_mouse);
            if (hot?.Bounds != _hot?.Bounds)
            {
                // It came to the mouse, not the mouse to it.
                StartTip(hot, _mouse);
            }

            _hot = hot;
        }

        // GDI batches its text, and the pixels are read by the next frame's strokes.
        _ = PInvoke.GdiFlush();
    }

    // Everything but what lies over the window.
    private void DrawBehind(Canvas canvas, Rectangle window)
    {
        canvas.Frame.Fill(window, _palette.Background);
        DrawContent(canvas, window);
        canvas.Mouse = _popup is null or { IsInToolbar: true } or { IsPart: true } ? _mouse : null;
        TitleBar.Draw(canvas, _dpiScale, IsMaximized, _hovered, _pressed, menu => OpenMenu(menu, isByKeyboard: false), _isActive);
        _menusEnd = MenuBar.Bounds(canvas)[^1].Right;
        // Below a popup at most those above it count.
        var above = Toolbar.Bottom(canvas);
        _areasBehind = _popup switch
        {
            { IsPart: true } => canvas.Areas,
            { IsInToolbar: true } => [.. canvas.Areas.Where(a => a.Bounds.Bottom <= above)],
            _ => [],
        };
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
                _history.Draw(canvas, area, width, _changes.Status?.Files.Count ?? 0, isCovered: _popup != null || _isResizing);
            }
            else
            {
                _changes.Draw(canvas, area, width, isCovered: _popup != null || _isResizing);
            }

            _ = canvas.Area(new HotArea(new Rectangle(canvas.Scaled(width) - canvas.Scaled(3), area.Top, canvas.Scaled(6), area.Height), DragSidebar, IsDivider: true));
        }

        if (top == Toolbar.Bottom(canvas))
        {
            canvas.Mouse = _popup is null or { IsInToolbar: true } or { IsPart: true } ? _mouse : null;
            _stopsBefore = canvas.Stops.Count;
            DrawToolbar(canvas, window);
        }
    }

    private void DrawToolbar(Canvas canvas, Rectangle window)
    {
        var open = (_popup is Dialog ? _below.FirstOrDefault(p => p is not Dialog) : _popup) switch
        {
            RepositoryPopup => ToolbarList.Repositories,
            BranchPopup => ToolbarList.Branches,
            WorktreePopup => ToolbarList.Worktrees,
            SyncPopup { IsInToolbar: true } => ToolbarList.Sync,
            _ => ToolbarList.None,
        };
        var sync = SyncButton;
        if (sync?.Share != null || _changes is { IsBusy: true, IsCommitting: true })
        {
            _ = PInvoke.SetTimer(Handle, SpinTimer, SpinStep, null);
        }

        var state = new ToolbarState(MainPath, BranchName, _changes.Status is { Branch: null, Head: not null }, _isMissing, open, sync) { Worktree = ShowsWorktrees ? Path.GetFileName(_path) : null, Rebased = Stopped is { Kind: OperationKind.Rebase } rebase ? rebase.Theirs : null };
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