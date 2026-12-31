using Runnel.Branches;
using Runnel.Git;
using Runnel.People;
using System.Drawing;

namespace Runnel.Window;

// Reset, revert, cherry-pick, squash and reorder. Each of them can be undone right after it.
internal sealed partial class MainWindow
{
    // Name is what it is called while it has stopped with conflicts. IsRewritten: commits were replaced, so a push has to be forced.
    private sealed record Rewriting(string Name, OperationKind Kind, Rewrite Rewrite, string Success, string Undone, bool IsRewritten);

    // The one that has stopped, to finish it later. Null for one that was started elsewhere.
    private Rewriting? _pending;

    private bool CanRewrite => CanChangeBranches && CurrentBranch != null;

    // Only where the rows are the commits of the branch, one after the other.
    private bool CanMoveCommits => CanRewrite && _popup == null && !_history.IsSearching && !_history.ShowsAllBranches;

    // What is drawn beside the mouse while commits are dragged.
    private string? DraggedText => _history.IsDragging ? Count(_history.Moved.Count, "commit") : null;

    private string NameOf(Operation operation) => _pending is { } pending && pending.Kind == operation.Kind ? pending.Name : operation.Name;

    // The commits of the current branch that come after this one, or null when that can't be told from what is loaded.
    private List<Commit>? CommitsAfter(Commit commit)
    {
        var after = new List<Commit>();
        var known = _history.Commits.ToDictionary(c => c.Hash);
        for (var hash = _changes.Status?.Head; hash != null && known.TryGetValue(hash, out var next); hash = next.Parents.Count > 0 ? next.Parents[0] : null)
        {
            if (hash == commit.Hash)
            {
                return after;
            }

            after.Add(next);
        }

        return null;
    }

    private void AskAboutForcePush(string name, IEnumerable<Commit>? touched, string answer, Action go)
    {
        if (_branches!.UpstreamOf(CurrentBranch!) == null || touched?.All(_history.IsUnpushed) == true)
        {
            go();
            return;
        }

        Ask($"{name} will require force push", [new TextLines($"Are you sure you want to {char.ToLowerInvariant(name[0])}{name[1..]}?"), new TextLines("Some of these commits are on the remote already. Afterwards you have to force push the branch, which changes its history for everybody who works on it.")], answer, _ =>
        {
            ClosePopup();
            go();
        }, width: 450, isDangerous: true).AnswerWidth = 140;
    }

    // Git doesn't start with changes in files that it may have to write.
    private void AskAboutChanges(string name, Action<bool> go)
    {
        if (!_changes.Status!.Files.Any(f => f.IsTracked))
        {
            go(false);
            return;
        }

        Ask("Stash changes and continue?", [new TextLines($"Unable to {name} when changes are present on your branch. You can stash your changes now and recover them afterwards.")], "Stash changes and continue", _ =>
        {
            ClosePopup();
            go(true);
        }, width: 450).AnswerWidth = 190;
    }

    // From and to are "main" and the like. Start has everything but the rewrite itself.
    private void Run(string title, Rewriting start, Func<HistoryWriter, Task<Rewrite>> work, Action? then = null)
    {
        LogBranch(start.Name);
        var done = start;
        ChangeBranches(title, $"The {start.Name} failed", async writer =>
        {
            done = start with { Rewrite = await work(writer.History) };
            return done.Rewrite.Outcome;
        }, outcome =>
        {
            _pending = outcome == Outcome.Stopped ? done : null;
            if (outcome == Outcome.Done)
            {
                Settle(done);
                then?.Invoke();
            }
        }, () => (null, done));
    }

    private void Settle(Rewriting done)
    {
        if (done.IsRewritten)
        {
            Rewritten(done.Rewrite.Branch);
        }

        Tell(done.Success, undo: () =>
        {
            Forget();
            LogBranch($"undoing the {done.Name}");
            ChangeBranches("Undoing", $"The {done.Name} was not undone", async writer =>
            {
                await writer.History.UndoAsync(done.Rewrite);
                return Outcome.Done;
            }, _ => Tell(done.Undone));
        });
    }

    public void AskToReset(Commit commit)
    {
        var current = CurrentBranch!.Name;
        AskAboutForcePush("Reset", CommitsAfter(commit), "Reset", () => Run("Resetting", new Rewriting("reset", default, null!, $"Reset *{current}* to *{commit.ShortHash}*. The changes since then are not committed any more.", "Reset undone.", IsRewritten: true),
            history => history.ResetAsync(commit.Hash, current), () =>
            {
                ShowTab(isHistory: false);
                // The changes that came back are of interest now.
                _changes.OpenStash(null);
            }));
    }

    private void AskToResetAndPull()
    {
        if (CurrentBranch is not { } branch || _branches!.UpstreamOf(branch) is not { } upstream)
        {
            return;
        }

        Ask("Reset and pull?", [new RichLines($"This discards *{Count(_changes.Status!.Ahead, "local commit")}* on *{branch.Name}*, which will then be the same as *{upstream.Name}*. Changes that are not committed stay.")], "Reset and pull", _ =>
        {
            ClosePopup();
            Fetch(() => Run("Resetting", new Rewriting("reset", default, null!, $"*{branch.Name}* is the same as *{upstream.Name}* now", "Reset undone.", IsRewritten: false), history => history.ResetFilesAsync(upstream.Name, branch.Name)));
        }, width: 450, isDangerous: true);
    }

    // The newest first.
    public void Revert(IReadOnlyList<Commit> commits) => AskAboutChanges("revert", stashes =>
        Run("Reverting", new Rewriting("revert", OperationKind.Revert, null!, $"Successfully reverted *{Count(commits.Count, "commit")}*", "Revert undone.", IsRewritten: false),
            history => history.RevertAsync([.. commits.Select(c => c.Hash)], CurrentBranch!.Name, stashes)));

    public void AskToCherryPick(IReadOnlyList<Commit> commits)
    {
        var (branches, current) = (_branches!, CurrentBranch!);
        BranchField field = null!;
        field = new BranchField(branches, current.Name, _settings.SortsBranchesByName, Redraw);
        var dialog = Ask($"Cherry-pick {Count(commits.Count, "commit")}", [field, new RichLines(() => field.Picker.Selected switch
        {
            null => string.Empty,
            var branch when branches.WorktreeOf(branch) is { } other => $"*{branch.Name}* is checked out in the worktree *{Plain(other.Name)}*",
            var branch when branch.Name == current.Name && !_history.ShowsAllBranches => $"*{branch.Name}* has {(commits.Count == 1 ? "this commit" : "these commits")} already",
            var branch => $"This will copy *{Count(commits.Count, "commit")}* to *{branch.Name}* and switch to it",
        }, isCentered: true, minLines: 2)], "Cherry-pick", _ =>
        {
            var target = field.Picker.Selected!;
            ClosePopup();
            CherryPick(commits, target);
        }, width: 450);
        dialog.IsReady = () => field.Picker.Selected is { } branch && branches.WorktreeOf(branch) == null && (branch.Name != current.Name || _history.ShowsAllBranches);
        dialog.Changed = field.Picker.TextChanged;
        dialog.CancelText = "New branch…";
        dialog.Cancel = () => AskToCherryPickToNew(commits, field.Picker.Filter.Text);
    }

    private void AskToCherryPickToNew(IReadOnlyList<Commit> commits, string typed)
    {
        var branches = _branches!;
        var main = branches.Default is { } local ? branches.UpstreamOf(local) ?? local : CurrentBranch!;
        var name = new TextField("Name", typed);
        var correction = new TextLines(() => RefName.For(name.Value) is { Length: > 0 } allowed && allowed != name.Value.Trim() ? $"Will be created as {allowed}" : string.Empty, isWarning: true);
        var isTaken = new TextLines(() => IsTaken() ? $"A branch named {RefName.For(name.Value)} already exists." : string.Empty, isWarning: true);
        Ask("Cherry-pick to new branch", [name, correction, isTaken, new RichLines($"The new branch will start at *{main.Name}* and get *{Count(commits.Count, "commit")}*.")], "Create branch", _ =>
        {
            var chosen = RefName.For(name.Value);
            ClosePopup();
            CherryPick(commits, new Branch(chosen, main.Tip, main.At), main.Tip);
        }).IsReady = () => RefName.For(name.Value).Length > 0 && !IsTaken();

        bool IsTaken() => branches.Find(RefName.For(name.Value)) != null;
    }

    // StartOf is where a new branch begins.
    private void CherryPick(IReadOnlyList<Commit> commits, Branch target, string? startOf = null) => AskAboutChanges("cherry-pick", stashes =>
    {
        var (name, count, current) = (target.IsRemote ? target.RemoteName : target.Name, Count(commits.Count, "commit"), CurrentBranch!.Name);
        _services.Log($"Before cherry-pick, {name} of {_path} was at {target.Tip}");
        Run("Cherry-picking", new Rewriting("cherry-pick", OperationKind.CherryPick, null!, $"Successfully copied *{count}* to *{name}*", $"Cherry-pick undone. Successfully removed the *{(commits.Count == 1 ? "copied commit" : $"{commits.Count} copied commits")}* from *{name}*.", IsRewritten: false),
            history => history.CherryPickAsync([.. commits.Reverse().Select(c => c.Hash)], target, current, startOf, stashes));
    });

    public void AskToSquash(IReadOnlyList<Commit> commits, Commit target)
    {
        var rows = _history.Commits.Select(c => c.Hash).ToList();
        var joined = commits.Select(c => c.Hash).ToHashSet();
        var plan = RebasePlan.Squash(rows[..(rows.FindLastIndex(h => h == target.Hash || joined.Contains(h)) + 1)], joined, target.Hash);
        if (!CanReplay("squash", plan))
        {
            return;
        }

        var others = rows.Where(h => h != target.Hash && joined.Contains(h)).Reverse().ToList();
        var (path, git) = (_path!, _services.Git!);
        IReadOnlyList<string> messages = [];
        Do(async () => messages = await new HistoryReader(git, path).ReadMessagesAsync([target.Hash, .. others]), error =>
        {
            if (path != _path || !CanRewrite)
            {
                return;
            }

            if (error != null)
            {
                Explain("Squash failed", new GitException(error), null);
                return;
            }

            // Only at its end do the hosts see who else has made a commit.
            var parts = messages.Select(Trailers.Split).ToList();
            var first = parts[0].Text.Split('\n', 2);
            var summary = new TextField("Summary", first[0]);
            var description = new TextArea("Description", Trailers.Append(string.Join("\n\n", parts.Skip(1).Select(p => p.Text).Prepend(first.ElementAtOrDefault(1) ?? string.Empty).Select(m => m.Trim()).Where(m => m.Length > 0)), Trailers.Distinct(parts.SelectMany(p => p.CoAuthors))).Trim());
            var count = others.Count + 1;
            var dialog = Ask($"Squash {count} commits", [summary, description], $"Squash {count} commits", _ =>
            {
                var message = $"{summary.Value.Trim()}\n\n{description.Value.Trim()}".Trim();
                ClosePopup();
                Replay("squash", "Squashing", plan, message, $"Successfully squashed *{count} commits*", $"Squash of *{count} commits* undone.");
            }, width: 500);
            dialog.IsReady = () => summary.Value.Trim().Length > 0;
            dialog.AnswerWidth = 140;
        });
    }

    public void MoveCommits(IReadOnlyList<Commit> commits, int place)
    {
        var rows = _history.Commits.Select(c => c.Hash).ToList();
        var moved = commits.Select(c => c.Hash).ToHashSet();
        var plan = RebasePlan.Move(rows[..Math.Max(place, rows.FindLastIndex(moved.Contains) + 1)], moved, place);
        if (CanReplay("reorder", plan))
        {
            Replay("reorder", "Reordering", plan, null, $"Successfully reordered *{Count(commits.Count, "commit")}*", $"Reorder of *{Count(commits.Count, "commit")}* undone.");
        }
    }

    private IEnumerable<Commit> TouchedBy(RebasePlan plan) => _history.Commits.Take(plan.Rows.Count);

    // Says why not.
    private bool CanReplay(string name, RebasePlan plan)
    {
        if (TouchedBy(plan).Any(c => c.IsMerge))
        {
            Ask($"Unable to {name}", [new TextLines($"{(name == "squash" ? "Squashing" : "Reordering")} replays all commits up to the last one required for the {name}. A merge commit cannot exist among those commits.")], "OK", _ => ClosePopup()).HasCancel = false;
            return false;
        }

        return CanRewrite && !plan.IsEmpty;
    }

    private void Replay(string name, string title, RebasePlan plan, string? message, string done, string undone) =>
        AskAboutForcePush($"{char.ToUpperInvariant(name[0])}{name[1..]}", TouchedBy(plan), $"Begin {name}", () => AskAboutChanges(name, stashes =>
            Run(title, new Rewriting(name, OperationKind.Rebase, null!, done, undone, IsRewritten: true), history => history.ReplayAsync(plan, message, CurrentBranch!.Name, stashes))));

    // Over the button of the branch its list opens, so that they can be let go over another one.
    private void Dragged(Point at)
    {
        if (_popup != null || !CanRewrite || !_branchButton.Contains(at))
        {
            return;
        }

        var commits = _history.Moved;
        var actions = new BranchActions(branch =>
        {
            ClosePopup();
            if (branch.Name != CurrentBranch?.Name && _branches!.WorktreeOf(branch) == null)
            {
                CherryPick(commits, branch);
            }
        }, typed => AskToCherryPickToNew(commits, typed), null, (_, _) => { });
        OpenPopup(() => new BranchPopup(_host, _branches!, BranchName, _settings.SortsBranchesByName, actions, _ => false, ToolbarPlaces.Branch));
    }

    private void Dropped(Point at)
    {
        if (_popup is BranchPopup)
        {
            _ = HotAt(at)?.Press?.Invoke(at);
            Redraw();
        }
    }
}