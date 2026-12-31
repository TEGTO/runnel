using Runnel.App;
using Runnel.Branches;
using Runnel.Native;
using Runnel.Remotes;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Worktrees;
using Windows.Win32;

namespace Runnel.Window;

// The menus, which are also the only place where shortcuts are defined. Items without an action come with later milestones.
internal sealed partial class MainWindow
{
    private IReadOnlyList<Menu> Menus => [FileMenu, EditMenu, ViewMenu, RepositoryMenu, BranchMenu, HelpMenu];

    private Menu FileMenu => new("File",
    [
        new("New &repository…", "Ctrl+N", () => AskToCreate()),
        null,
        new("Add &local repository…", "Ctrl+O", () => AskToAdd()),
        new("Add all repositories in a &folder…", string.Empty, AskToAddAll),
        new("Clo&ne repository…", "Ctrl+Shift+O", AskToClone),
        null,
        new("&Options…", "Ctrl+,", ShowOptions),
        new("Repository options…", "Ctrl+Shift+,", ListedPath is { } listed && _services.Book.Find(listed) is { } open ? () => ShowRepositoryOptions(open) : null),
        null,
        new("E&xit", "Alt+F4", () => Close(restarts: false)),
    ]);

    // For the text field that had the keyboard before the menu was opened.
    private Menu EditMenu => new("Edit",
    [
        new("&Undo", "Ctrl+Z", ForField(f => f.Send(PInvoke.WM_UNDO))),
        new("&Redo", "Ctrl+Y", null),
        null,
        new("Cu&t", "Ctrl+X", ForField(f => f.Send(PInvoke.WM_CUT))),
        new("&Copy", "Ctrl+C", ForField(f => f.Send(PInvoke.WM_COPY)) ?? ForSelectedCode(d => d.CopySelection)),
        new("&Paste", "Ctrl+V", ForField(f => f.Send(PInvoke.WM_PASTE))),
        new("Select &all", "Ctrl+A", ForField(f => f.SelectAll()) ?? ForSelectedCode(d => d.SelectAll)),
        null,
        new("&Find", "Ctrl+F", FindAction),
    ]);

    private Menu ViewMenu => new("View",
    [
        new("&Changes", "Ctrl+1", ForChanges(() => ShowTab(isHistory: false))),
        new("&History", "Ctrl+2", ForChanges(() => ShowTab(isHistory: true))),
        new("Repository &list", "Ctrl+T", OpenRepositoryList),
        new("&Branches list", "Ctrl+B", _branches == null || _problem != null ? null : OpenBranchList),
        new("&Worktrees list", "Ctrl+Alt+W", _branches != null && _problem == null ? OpenWorktreeList : null),
        null,
        new("Go to &Summary", "Ctrl+G", ForChanges(() =>
        {
            ShowTab(isHistory: false);
            _changes.Panel!.Summary.Focus();
        })),
        new(_changes.OpenedStash == null || _isHistory ? "Show stashed changes" : "Hide stashed changes", "Ctrl+H", IsShowingRepository && (_changes.OpenedStash != null || _changes.OwnStashes.Count > 0) ? ToggleStash : null),
        IsShowingHistory ? new("Search commits", "Ctrl+L", _history.Search!.Focus) : new("Filter changes", "Ctrl+L", ForChanges(() =>
        {
            ShowTab(isHistory: false);
            _changes.Filter!.Focus();
        })),
        new("Toggle &full screen", "F11", ToggleFullScreen),
    ]);

    private Menu RepositoryMenu => new("Repository",
    [
        new(NextStep?.Action == SyncAction.ForcePush ? "Force P&ush…" : "P&ush", "Ctrl+P", ForRemote(NextStep?.Action == SyncAction.ForcePush ? SyncAction.ForcePush : SyncAction.Push)),
        new("Pu&ll", "Ctrl+Shift+P", ForRemote(SyncAction.Pull)),
        new("&Fetch", "Ctrl+Shift+T", ForRemote(SyncAction.Fetch)),
        new("Pull all repositories", string.Empty, PullEverything),
        new($"&Remove{Dots(Prompts.RemoveRepository)}", "Ctrl+Backspace", ForOpen(AskToRemove)),
        null,
        new($"&View {WhereOf(_path)}", "Ctrl+Shift+G", WebPage(_path) is { } page ? () => _services.OpenPage(page) : null),
        new($"O&pen in {Terminals.NameOf(ChosenTerminal)}", "Ctrl+`", ForOpenFolder(OpenShell)),
        new("Show in E&xplorer", "Ctrl+Shift+F", ForOpenFolder(folder => Shell.Open(folder))),
        new($"&Open in {ChosenEditor?.Name ?? "editor"}", "Ctrl+Shift+A", OpenInEditor),
        null,
        new("New &worktree…", "Ctrl+Shift+W", ForBranches(() => AskToCreateWorktree(string.Empty))),
    ]);

    private Menu BranchMenu => new("Branch",
    [
        new("New &branch…", "Ctrl+Shift+N", _branches == null || _problem != null || Stopped != null ? null : () => AskToCreateBranch(string.Empty)),
        new("&Rename…", "Ctrl+Shift+R", ForCurrentBranch(AskToRename)),
        new("&Delete…", "Ctrl+Shift+D", CurrentBranch is { } branch ? DeleteAction(branch) : null),
        null,
        new("Discard all changes…", "Ctrl+Shift+Backspace", DiscardAll),
        new("&Stash all changes", "Ctrl+Shift+S", ForStash()),
        null,
        new($"&Update from {_branches?.Default?.Name ?? "default branch"}", "Ctrl+Shift+U", UpdateSource is { } source ? ForCurrentBranch(current => UpdateFrom(source, current)) : null),
        new("&Merge into current branch…", "Ctrl+Shift+M", ForCurrentBranch(_ => AskForBranch(isRebase: false))),
        new("R&ebase current branch…", "Ctrl+Shift+E", ForCurrentBranch(_ => AskForBranch(isRebase: true))),
        null,
        new($"View branch {WhereOf(_path)}", "Ctrl+Alt+B", OpenBranchPage(CurrentBranch)),
        new($"Create or view {Pages?.RequestName ?? "pull request"}", "Ctrl+R", OpenRequest),
    ]);

    private Menu HelpMenu => new("Help",
    [
        new("S&how logs in Explorer", string.Empty, () =>
        {
            _ = Directory.CreateDirectory(AppPaths.LogDirectory);
            Shell.Open(AppPaths.LogDirectory);
        }),
        null,
        new("&About Runnel", string.Empty, ShowAbout),
    ]);

    private IReadOnlyList<MenuItem?> AddItems =>
    [
        new("Clone repository…", string.Empty, AskToClone),
        new("Create new repository…", string.Empty, () => AskToCreate()),
        new("Add existing repository…", string.Empty, () => AskToAdd()),
        new("Add all repositories in a folder…", string.Empty, AskToAddAll),
    ];

    private IReadOnlyList<MenuItem?> ItemsFor(Repository repository)
    {
        var isThere = Directory.Exists(repository.Path);
        return
        [
            new(repository.IsPinned ? "Unpin" : "Pin", string.Empty, () => _services.Book.Replace(repository.Path, repository with { IsPinned = !repository.IsPinned })),
            new("Move to group", string.Empty, null, Items: GroupItems(repository)),
            null,
            new("Copy repo name", string.Empty, () => Shell.CopyText(Handle, repository.Name)),
            new("Copy repo path", string.Empty, () => Shell.CopyText(Handle, repository.Path)),
            null,
            new($"View {WhereOf(repository.Path)}", string.Empty, WebPage(repository.Path) is { } page ? () => _services.OpenPage(page) : null),
            new($"Open in {Terminals.NameOf(ChosenTerminal)}", string.Empty, isThere ? () => OpenShell(repository.Path) : null),
            new("Show in Explorer", string.Empty, isThere ? () => Shell.Open(repository.Path) : null),
            null,
            new($"Remove{Dots(Prompts.RemoveRepository)}", string.Empty, () => AskToRemove(repository.Path)),
        ];
    }

    private IReadOnlyList<MenuItem?> GroupItems(Repository repository)
    {
        var groups = _services.Book.All.Select(r => r.Group).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase);
        return
        [
            .. groups.Select(g => new MenuItem(g, string.Empty, () => MoveTo(g), IsChecked: string.Equals(g, repository.Group, StringComparison.OrdinalIgnoreCase))),
            new("New group…", string.Empty, () => AskForGroup(repository)),
            new("Remove from group", string.Empty, repository.Group == null ? null : () => MoveTo(null)),
        ];

        void MoveTo(string? group) => _services.Book.Replace(repository.Path, repository with { Group = group });
    }

    private void OpenMenu(int menu, bool isByKeyboard) => OpenPopup(() => new MenuPopup(_host, Menus, menu, isByKeyboard));

    // Returns whether the key belongs to an item. One that can't be chosen does nothing.
    private bool Shortcut(int key)
    {
        if (Menus.SelectMany(m => m.Items).FirstOrDefault(i => i is { Keys.Length: > 0 } && Keyboard.IsPressed(i.Keys, key)) is not { Run: { } run })
        {
            return false;
        }

        // Closed first, unless it is a list: that decides itself what its own shortcut does.
        var list = _popup is RepositoryPopup or BranchPopup or WorktreePopup ? _popup : null;
        if (list == null)
        {
            ClosePopup();
        }

        run();
        if (list != null && _popup == list)
        {
            ClosePopup();
        }

        return true;
    }

    private Action? ForChanges(Action action) => _path != null && _problem == null ? action : null;

    private Action? ForField(Action<InlineEdit> action) => (_fieldBefore ?? FocusedField) is { } field ? () => action(field) : null;

    private Action? ForOpen(Action<string> action) => _path is { } path ? () => action(path) : null;

    private Action? ForOpenFolder(Action<string> action) => _isMissing ? null : ForOpen(action);

    // "on GitHub", or in the browser when the place has no name.
    private static string WhereOf(string? path) => path != null && RepositoryFiles.IsRoot(path) && RepositoryFiles.ReadRemote(path) is { } remote && new HostPages(remote) is { HostName: { } name } && name != remote.Host ? $"on {name}" : "in your browser";

    private static string? WebPage(string? path) => path != null && RepositoryFiles.IsRoot(path) ? RepositoryFiles.ReadRemote(path)?.WebPage : null;
}