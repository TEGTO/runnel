using Runnel.App;
using Runnel.Native;
using Runnel.Repositories;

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
        new("Clo&ne repository…", "Ctrl+Shift+O", null),
        null,
        new("&Options…", "Ctrl+,", ShowOptions),
        new("Repository options…", "Ctrl+Shift+,", null),
        null,
        new("E&xit", "Alt+F4", Close),
    ]);

    private static Menu EditMenu => new("Edit",
    [
        new("&Undo", "Ctrl+Z", null),
        new("&Redo", "Ctrl+Y", null),
        null,
        new("Cu&t", "Ctrl+X", null),
        new("&Copy", "Ctrl+C", null),
        new("&Paste", "Ctrl+V", null),
        new("Select &all", "Ctrl+A", null),
        null,
        new("&Find", "Ctrl+F", null),
    ]);

    private Menu ViewMenu => new("View",
    [
        new("&Changes", "Ctrl+1", null),
        new("&History", "Ctrl+2", null),
        new("Repository &list", "Ctrl+T", OpenRepositoryList),
        new("&Branches list", "Ctrl+B", null),
        new("&Worktrees list", "Ctrl+Alt+W", null),
        null,
        new("Go to &Summary", "Ctrl+G", null),
        new("Show stashed changes", "Ctrl+H", null),
        new("Filter changes", "Ctrl+L", null),
        new("Toggle &full screen", "F11", null),
    ]);

    private Menu RepositoryMenu => new("Repository",
    [
        new("&Push", "Ctrl+P", null),
        new("Pu&ll", "Ctrl+Shift+P", null),
        new("&Fetch", "Ctrl+Shift+T", null),
        new("&Remove…", "Ctrl+Backspace", ForOpen(AskToRemove)),
        null,
        new("&View in your browser", "Ctrl+Shift+G", WebPage(_path) is { } page ? () => Shell.Open(page) : null),
        new("O&pen in PowerShell", "Ctrl+`", ForOpenFolder(OpenShell)),
        new("Show in E&xplorer", "Ctrl+Shift+F", ForOpenFolder(folder => Shell.Open(folder))),
        new("&Open in editor", "Ctrl+Shift+A", null),
        null,
        new("New &worktree…", "Ctrl+Shift+W", null),
    ]);

    private static Menu BranchMenu => new("Branch",
    [
        new("New &branch…", "Ctrl+Shift+N", null),
        new("&Rename…", "Ctrl+Shift+R", null),
        new("&Delete…", "Ctrl+Shift+D", null),
        null,
        new("Discard all changes…", "Ctrl+Shift+Backspace", null),
        new("&Stash all changes", "Ctrl+Shift+S", null),
        null,
        new("&Update from default branch", "Ctrl+Shift+U", null),
        new("&Merge into current branch…", "Ctrl+Shift+M", null),
        new("R&ebase current branch…", "Ctrl+Shift+E", null),
        null,
        new("View branch in your browser", "Ctrl+Alt+B", null),
        new("Create &pull request", "Ctrl+R", null),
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
        new("Clone repository…", string.Empty, null),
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
            new("View in your browser", string.Empty, WebPage(repository.Path) is { } page ? () => Shell.Open(page) : null),
            new("Open in PowerShell", string.Empty, isThere ? () => OpenShell(repository.Path) : null),
            new("Show in Explorer", string.Empty, isThere ? () => Shell.Open(repository.Path) : null),
            null,
            new("Remove…", string.Empty, () => AskToRemove(repository.Path)),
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

        // The list itself decides what its own shortcut does while it is open.
        if (_popup is not RepositoryPopup)
        {
            ClosePopup();
        }

        run();
        return true;
    }

    private Action? ForOpen(Action<string> action) => _path is { } path ? () => action(path) : null;

    private Action? ForOpenFolder(Action<string> action) => _isMissing ? null : ForOpen(action);

    private static string? WebPage(string? path) => path != null && RepositoryFiles.IsRoot(path) ? RepositoryFiles.ReadRemote(path)?.WebPage : null;

    private static void OpenShell(string folder) => Shell.Open("powershell.exe", folder);
}