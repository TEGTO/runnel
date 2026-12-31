using Runnel.Changes;
using Runnel.Git;

namespace Runnel.Window;

// Putting changes aside and bringing them back.
internal sealed partial class MainWindow
{
    private Suggestion? StashSuggestion
    {
        get
        {
            var count = _changes.OwnStashes.Count;
            var text = count == 1 ? $"You have changes on *{BranchName}* that were put aside and are not committed yet." : $"You have {count} stashes on *{BranchName}*.";
            var button = count == 1 ? "View stash" : "View stashes";
            return count == 0 ? null : new Suggestion("View your stashed changes", null, "View", "Ctrl+H", Icons.Stash, button, ToggleStash) { Text = text };
        }
    }

    private StashActions CreateStashActions() => new()
    {
        All = () => _branches?.Stashes ?? [],
        Read = stash => _worker?.ReadStash(stash.Commit),
        Restore = Restore,
        Rename = AskToRename,
        Drop = AskToDrop,
        ShowMenu = (stash, at) => Choose(at,
        [
            new("Restore changes", string.Empty, ForBranches(() => Restore(stash, isKept: false))),
            new("Apply changes and keep the stash", string.Empty, ForBranches(() => Restore(stash, isKept: true))),
            null,
            new("Rename stash…", string.Empty, ForBranches(() => AskToRename(stash))),
            new("Discard stash…", string.Empty, ForBranches(() => AskToDrop(stash))),
        ]),
    };

    // Of these files, or of all.
    private Action? ForStash(IReadOnlyList<ChangedFile>? files = null) => _changes.Status is { Files.Count: > 0, Branch: { } branch } status ? ForBranches(() => AskToStash(branch, files ?? status.Files, isAll: files == null || files.Count == status.Files.Count)) : null;

    private void AskToStash(string branch, IReadOnlyList<ChangedFile> files, bool isAll)
    {
        var name = new TextField("Name (optional)", string.Empty, "Stashed changes");
        Ask("Stash changes", [new RichLines($"The changes of *{Count(files.Count, "file")}* will be put aside on *{branch}*, and can be brought back at any time."), name], "Stash changes", _ =>
        {
            var text = name.Value.Trim();
            ClosePopup();
            ChangeBranches("Stashing changes", "The changes were not stashed", async writer =>
            {
                await writer.Stashes.CreateAsync(branch, text.Length == 0 ? null : text, isAll ? null : files);
                return Outcome.Done;
            }, _ => { });
        });
    }

    public void ToggleStash()
    {
        ShowTab(isHistory: false);
        _changes.OpenStash(_changes.OpenedStash == null && _changes.OwnStashes is [var newest, ..] ? newest : null);
    }

    public void Restore(Stash stash, bool isKept)
    {
        if (Stopped != null)
        {
            ShowConflicts();
            return;
        }

        _carried = null;
        ChangeBranches("Restoring changes", "The changes were not restored", writer => isKept ? writer.Stashes.ApplyAsync(stash.Commit) : writer.RestoreAsync(stash.Commit), _ => _changes.OpenStash(null));
    }

    public void AskToRename(Stash stash)
    {
        var name = new TextField("Name", stash.Name ?? string.Empty, "Stashed changes");
        Ask("Rename stash", [name], "Rename", _ =>
        {
            var text = name.Value.Trim();
            var chosen = text.Length == 0 ? null : text;
            ClosePopup();
            var commit = string.Empty;
            ChangeBranches("Renaming stash", "The stash was not renamed", async writer =>
            {
                commit = await writer.Stashes.RenameAsync(stash, chosen);
                return Outcome.Done;
            }, _ =>
            {
                if (_changes.OpenedStash?.Commit == stash.Commit)
                {
                    _changes.OpenStash(stash with { Commit = commit, Name = chosen });
                }
            });
        });
    }

    public void AskToDrop(Stash stash) => Ask("Discard stash?", [new RichLines($"Are you sure you want to discard *{Plain(ChangesView.TitleOf(stash))}*? Its changes CANNOT be restored after deletion!")], "Discard", _ =>
    {
        ClosePopup();
        _services.Log($"Before it was discarded, the stash of {_path} was {stash.Commit}");
        ChangeBranches("Discarding stash", "The stash was not discarded", async writer =>
        {
            await writer.DropAsync(stash.Commit);
            return Outcome.Done;
        }, _ => { });
    }, isDangerous: true).AnswerIcon = Icons.Trash;

    // Stars would make a part of it bold.
    private static string Plain(string text) => text.Replace("*", string.Empty, StringComparison.Ordinal);
}