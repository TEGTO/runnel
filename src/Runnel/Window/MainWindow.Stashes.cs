using Runnel.Changes;
using Runnel.Git;
using Runnel.Remotes;
using Runnel.Settings;
using System.Drawing;

namespace Runnel.Window;

// Putting changes aside and bringing them back.
internal sealed partial class MainWindow
{
    private const int RestoreListWidth = 320;

    private bool _keepsStash;

    private Suggestion? StashSuggestion
    {
        get
        {
            var count = _changes.OwnStashes.Count;
            var text = count == 1 ? "You have changes in progress that you have not yet committed." : $"You have {count} stashes.";
            var button = count == 1 ? "View stash" : "View stashes";
            return count == 0 ? null : new Suggestion("View your stashed changes", null, "View", "Ctrl+H", Icons.Stash, button, ToggleStash) { Text = text, Where = "When a stash exists, access it at the bottom of the Changes tab to the left." };
        }
    }

    private void ChooseKeeps(Rectangle button) => OpenPopup(() => new SyncPopup(_host,
    [
        new(_keepsStash ? null : Icons.Tick, "Restore Changes", "Move the changes to the working directory and delete the stash.", () => _keepsStash = false),
        new(_keepsStash ? Icons.Tick : null, "Apply Changes", "Copy the changes to the working directory, keeping the stash.", () => _keepsStash = true),
    ], canvas => new Rectangle(button.X, button.Bottom, canvas.Scaled(RestoreListWidth), 0), isOverToolbar: false, chosen: _keepsStash ? 1 : 0));

    private StashActions CreateStashActions() => new()
    {
        All = () => _branches?.Stashes ?? [],
        Read = stash => _worker?.ReadStash(stash.Commit),
        Restore = Restore,
        Rename = AskToRename,
        Drop = AskToDrop,
        Keeps = () => _keepsStash,
        ChooseKeeps = ChooseKeeps,
        ShowMenu = (stash, at) => Choose(at,
        [
            new("Restore changes", string.Empty, ForBranches(() => Restore(stash, isKept: false))),
            new("Apply changes and keep the stash", string.Empty, ForBranches(() => Restore(stash, isKept: true))),
            null,
            new("Rename stash…", string.Empty, ForBranches(() => AskToRename(stash))),
            new($"Discard stash{Dots(Prompts.DropStash)}", string.Empty, ForBranches(() => AskToDrop(stash))),
        ]),
    };

    // Of these files, or of all.
    private Action? ForStash(IReadOnlyList<ChangedFile>? files = null) => _changes.Status is { Files.Count: > 0, Branch: { } branch } status ? ForBranches(() => PutAside(branch, files == null || files.Count == status.Files.Count ? null : files)) : null;

    // Without a question: nothing is lost, and it can be renamed in the list. No files are all of them.
    private void PutAside(string branch, IReadOnlyList<ChangedFile>? files) =>
        ChangeBranches("Stashing changes", "The changes were not stashed", async writer =>
        {
            await writer.Stashes.CreateAsync(branch, null, files);
            return Outcome.Done;
        }, _ => { });

    public void ToggleStash()
    {
        var isAway = _isHistory;
        ShowTab(isHistory: false);
        if (isAway && _changes.OpenedStash != null)
        {
            return;
        }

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

    public void AskToDrop(Stash stash) => Confirm(Prompts.DropStash, "Discard stash?", [new RichLines($"Are you sure you want to discard *{Plain(ChangesView.TitleOf(stash))}*? Its changes CANNOT be restored after deletion!")], "Discard", () =>
    {
        _services.Log($"Before it was discarded, the stash of {_path} was {stash.Commit}");
        ChangeBranches("Discarding stash", "The stash was not discarded", async writer =>
        {
            await writer.DropAsync(stash.Commit);
            return Outcome.Done;
        }, _ => { });
    }, icon: Icons.Trash);

    // Stars would make a part of it bold.
    private static string Plain(string text) => text.Replace("*", string.Empty, StringComparison.Ordinal);
}