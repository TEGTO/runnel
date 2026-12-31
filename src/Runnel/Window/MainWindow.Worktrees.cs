using Runnel.App;
using Runnel.Branches;
using Runnel.Git;
using Runnel.Native;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Worktrees;
using System.Drawing;

namespace Runnel.Window;

// The folders of the open repository.
internal sealed partial class MainWindow
{
    private IReadOnlyList<Worktree> Worktrees => _branches?.Worktrees ?? [];

    private bool HasWorktrees => Worktrees.Count > 1;

    // There is nothing to choose from with only one, unless the user wants to see it.
    private bool ShowsWorktrees => _path != null && !_isMissing && (HasWorktrees || _settings.AlwaysShowsWorktrees || _popup is WorktreePopup);

    private string? MainPath => HasWorktrees && Worktrees.FirstOrDefault(w => w.IsMain) is { } main ? main.Path : _path;

    // As it is in the list of repositories.
    private string? ListedPath => _path != null && _services.Book.Find(_path) is { IsWorktree: true } ? MainPath : _path;

    // Where the buttons of the toolbar begin and how wide they are, at 96 dpi.
    private (int Worktree, int Branch, int Sync, int Width) ToolbarPlaces
    {
        get
        {
            var (window, left) = ((int)(ClientSize.Width / _dpiScale), SidebarWidth(ClientSize.Width));
            var width = ShowsWorktrees ? Math.Min(Toolbar.ButtonWidth, (window - left) / 3) : Toolbar.ButtonWidth;
            var branch = ShowsWorktrees ? left + width : left;
            return (left, branch, branch + width, width);
        }
    }

    private void OpenWorktreeList()
    {
        if (_popup is WorktreePopup)
        {
            ClosePopup();
            return;
        }

        var actions = new WorktreeActions(worktree =>
        {
            ClosePopup();
            OpenWorktree(worktree);
        }, typed => AskToCreateWorktree(typed), (worktree, at) => ChooseForWorktree(at, worktree));
        OpenPopup(() => new WorktreePopup(_host, Worktrees, _path!, actions, Shortcut, ToolbarPlaces.Worktree));
    }

    private void ChooseForWorktree(Point at, Worktree worktree)
    {
        var isThere = !worktree.IsMissing;
        AskMenu(at,
        [
            new("Open worktree", string.Empty, isThere && !worktree.IsAt(_path) ? () => OpenWorktree(worktree) : null),
            null,
            new("Copy worktree name", string.Empty, () => Shell.CopyText(Handle, worktree.Name)),
            new("Copy worktree path", string.Empty, () => Shell.CopyText(Handle, worktree.Path)),
            null,
            new($"Open in {ChosenEditor?.Name ?? "editor"}", string.Empty, isThere && ChosenEditor is { } editor ? () => OpenWith(editor, worktree.Path) : null),
            new($"Open in {Terminals.NameOf(ChosenTerminal)}", string.Empty, isThere ? () => OpenShell(worktree.Path) : null),
            new("Show in Explorer", string.Empty, isThere ? () => Shell.Open(worktree.Path) : null),
            null,
            // The current one can only go when there is another one to go to.
            new($"Delete worktree{Dots(Prompts.DeleteWorktree)}", string.Empty, worktree.IsMain || (worktree.IsAt(_path) && !Worktrees.Any(w => w.IsMain)) || _writingIn != null ? null : () => AskToDelete(worktree)),
        ]);
    }

    public void OpenWorktree(Worktree worktree)
    {
        if (worktree.IsAt(_path))
        {
            return;
        }

        if (worktree.IsMissing)
        {
            AskToDelete(worktree);
            return;
        }

        // It keeps what was typed there, but the list of repositories shows only its repository.
        if (!worktree.IsMain && _services.Book.Find(worktree.Path) == null)
        {
            _services.Book.Add([new Repository(worktree.Path) { IsWorktree = true }]);
        }

        var known = _branches;
        Open(worktree.Path, Read(worktree.Path));
        // Nearly the same there, and without it the button would be gone until they are read.
        _branches ??= known == null ? null : known with { Operation = null, Root = worktree.Path };
    }

    public void AskToCreateWorktree(string typed, Branch? branch = null)
    {
        if (!CanChangeBranches || MainPath is not { } main)
        {
            return;
        }

        CloseList();

        var branches = _branches!;
        var start = branch is { IsRemote: true } ? branch.RemoteName! : branch?.Name ?? string.Empty;
        var name = new TextField("Worktree name", (typed.Length > 0 ? typed : start).Trim().Replace('/', '-'));
        var folder = new TextField("Local path", Path.GetDirectoryName(main) ?? main, browse: () => Shell.AskForFolder(Handle, "Where should the worktree be?"));
        var branchName = new TextField("Branch name", start, "The same as the worktree");
        var place = new RichLines(() => name.Value.Trim().Length == 0 ? string.Empty : $"Worktree will be created at {RichText.Name(Target())}.");
        var about = new RichLines(() => (Wanted(), Existing()) switch
        {
            ({ Length: 0 }, _) => string.Empty,
            _ when Problem().Length > 0 => string.Empty,
            (var wanted, null) => $"Will create the branch {RichText.Name(wanted)} from the current commit.",
            (_, { IsRemote: true } found) => $"Will check out remote branch {RichText.Name(found.Name)}.",
            (_, var found) => $"Will check out existing branch {RichText.Name(found.Name)}.",
        }) { IsRemark = true };
        Ask("Add worktree", [name, folder, branchName, about, place, new TextLines(Problem) { IsProblem = true }], "Create worktree", _ =>
        {
            var (path, wanted, existing) = (Target(), Wanted(), Existing());
            ClosePopup();
            ChangeBranches("Creating worktree", "The worktree was not created", async writer =>
            {
                await writer.Worktrees.AddAsync(path, wanted, existing);
                return Outcome.Done;
            }, _ => OpenWorktree(new Worktree(path, wanted, null)));
        }, width: 500).IsReady = () => name.Value.Trim().Length > 0 && Path.IsPathFullyQualified(PathIn(folder)) && Wanted().Length > 0 && Problem().Length == 0;

        string Target() => Path.GetFullPath(Path.Combine(PathIn(folder), name.Value.Trim()));

        string Wanted() => RefName.For(branchName.Value.Trim().Length > 0 ? branchName.Value : name.Value);

        Branch? Existing() => branches.Find(Wanted()) ?? branches.OfRemote.FirstOrDefault(b => b.RemoteName == Wanted());

        string Problem()
        {
            if (name.Value.AsSpan().Trim().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return "The name has letters that a folder can't have.";
            }

            if (branches.Worktrees.FirstOrDefault(w => w.Branch == Wanted()) is { } user)
            {
                return $"{RichText.Name(user.Branch!)} is already checked out in {RichText.Name(user.Path)}.";
            }

            return name.Value.Trim().Length > 0 && Path.Exists(Target()) ? "There is already something at this place." : string.Empty;
        }
    }

    public void AskToDelete(Worktree worktree)
    {
        if (worktree.IsMissing)
        {
            Ask("Remove missing worktree", [new RichLines($"The folder for the worktree {RichText.Name(worktree.Name)} no longer exists. Remove it from this repository?")], "Remove", _ =>
            {
                ClosePopup();
                Delete(worktree, isForced: false);
            });
            return;
        }

        var (path, git) = (_path, _services.Git!);
        IReadOnlyList<ChangedFile> files = [];
        Do(async () => files = (await new RepositoryReader(git, worktree.Path).ReadStatusAsync(CancellationToken.None)).Files, error =>
        {
            if (path != _path)
            {
                return;
            }

            if (error != null)
            {
                Explain("The worktree was not deleted", new GitException(error), null);
                return;
            }

            List<DialogField> fields = [new RichLines($"Are you sure you want to delete the worktree {RichText.Name(worktree.Name)}? This deletes the folder with everything in it, also what Git ignores:"), new RichLines(RichText.Name(worktree.Path))];
            if (files.Count > 0)
            {
                fields.AddRange([new TextLines("These changes are not committed and will be lost:", isWarning: true), new TextLines(Listed(files), isPath: true)]);
            }

            // Always when something would be lost.
            Confirm(files.Count > 0 ? Prompts.None : Prompts.DeleteWorktree, "Delete worktree", fields, "Delete", () => Delete(worktree, isForced: files.Count > 0), width: 500, icon: Icons.Trash);
        });
    }

    private void Delete(Worktree worktree, bool isForced)
    {
        var worker = worktree.IsAt(_path) ? _worker : null;
        if (worker != null)
        {
            OpenWorktree(Worktrees.First(w => w.IsMain));
        }

        ChangeBranches("Deleting worktree", "The worktree was not deleted", async writer =>
        {
            // Windows doesn't delete a folder that a program still runs in.
            await (worker?.Stopped ?? Task.CompletedTask);
            await writer.Worktrees.RemoveAsync(worktree.Path, isForced);
            return Outcome.Done;
        }, _ => Deleted());

        void Deleted()
        {
            _services.Book.Remove(worktree.Path);
            _ = _known.Remove(worktree.Path);
            _ = _knownBranches.Remove(worktree.Path);
            Tell($"Deleted the worktree *{Plain(worktree.Name)}*{(worktree.Branch == null ? string.Empty : $". Its branch *{worktree.Branch}* is still there.")}");
        }
    }
}