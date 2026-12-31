using Runnel.Branches;
using Runnel.Git;
using Runnel.Native;
using Runnel.Settings;
using System.Drawing;

namespace Runnel.Window;

// Creating, switching, renaming, deleting, merging and rebasing branches.
internal sealed partial class MainWindow
{
    // Of the open repository. Null until they were read for the first time.
    private BranchList? _branches;
    // By path, like the states of the changes.
    private readonly Dictionary<string, BranchList> _knownBranches = new(StringComparer.OrdinalIgnoreCase);

    // What the default branch looks like on the remote, or here when it is only here.
    private Branch? UpdateSource => _branches?.Default is { } main && main.Name != _changes.Status?.Branch ? _branches.UpstreamOf(main) ?? main : null;

    // Null while a branch can't be changed: nothing is committed yet, something is under way, or an operation has stopped halfway.
    private Action? ForBranches(Action action) => CanChangeBranches ? action : null;

    private bool CanChangeBranches => _path != null && _problem == null && _branches != null && _changes.Status?.Head != null && Stopped == null && _writingIn == null;

    private Action? ForCurrentBranch(Action<Branch> action) => CurrentBranch is { } branch ? ForBranches(() => action(branch)) : null;

    private void OpenBranchList()
    {
        if (_popup is BranchPopup)
        {
            ClosePopup();
            return;
        }

        if (_branches is not { } branches)
        {
            return;
        }

        var actions = new BranchActions(branch =>
        {
            ClosePopup();
            Switch(branch);
        }, typed => AskToCreateBranch(typed), ForCurrentBranch(_ => AskForBranch(isRebase: false)), (branch, at) => ChooseForBranch(at, branch));
        OpenPopup(() => new BranchPopup(_host, branches, _changes.Status?.Branch, _settings.SortsBranchesByName, actions, Shortcut, ToolbarPlaces.Branch));
    }

    private void ChooseForBranch(Point at, Branch branch) => AskMenu(at,
    [
        new("Rename…", string.Empty, branch.IsRemote ? null : ForBranches(() => AskToRename(branch))),
        new("Copy branch name", string.Empty, () => Shell.CopyText(Handle, branch.Name)),
        new($"View branch on {Pages?.HostName ?? "the remote"}", string.Empty, OpenBranchPage(branch)),
        null,
        new("Checkout in new worktree…", string.Empty, IsCurrent(branch) || _branches?.WorktreeOf(branch) != null ? null : ForBranches(() => AskToCreateWorktree(string.Empty, branch))),
        new("Merge into current branch…", string.Empty, IsCurrent(branch) ? null : ForCurrentBranch(_ => AskForBranch(isRebase: false, branch.Name))),
        new("Rebase current branch onto it…", string.Empty, IsCurrent(branch) ? null : ForCurrentBranch(_ => AskForBranch(isRebase: true, branch.Name))),
        null,
        new("Delete…", string.Empty, DeleteAction(branch)),
    ]);

    private bool IsCurrent(Branch branch) => !branch.IsRemote && branch.Name == _changes.Status?.Branch;

    // The current one can only go when there is another one to go to.
    private Action? DeleteAction(Branch branch) => branch.Name == _branches?.Default?.Name || (IsCurrent(branch) && _branches?.Default == null) ? null : ForBranches(() => AskToDelete(branch));

    private void Switch(Branch branch)
    {
        if (!CanChangeBranches || IsCurrent(branch))
        {
            return;
        }

        if (_branches!.WorktreeOf(branch) is { } other)
        {
            OpenWorktree(other);
            return;
        }

        var (status, current) = (_changes.Status!, _changes.Status!.Branch);
        if (current == null)
        {
            LeaveDetached(branch, status.Head!);
        }
        else if (status.Files.Count == 0)
        {
            SwitchTo(branch, current, leaves: false);
        }
        else if (_settings.OnSwitch != ChangesOnSwitch.Ask)
        {
            SwitchTo(branch, current, leaves: _settings.OnSwitch == ChangesOnSwitch.Leave);
        }
        else
        {
            var name = branch.RemoteName is { } own && branch.IsRemote ? own : branch.Name;
            var what = new OptionField("You have changes on this branch. What would you like to do with them?",
            [
                ($"Leave my changes on {current}", "Your in-progress work will be stashed on this branch for you to return to later"),
                ($"Bring my changes to {name}", "Your in-progress work will follow you to the new branch"),
            ]);
            Ask("Switch branch", [what], "Switch branch", _ =>
            {
                ClosePopup();
                SwitchTo(branch, current, leaves: what.Chosen == 0);
            }, width: 450);
        }
    }

    // Commits that were made without a branch are hard to find again.
    private void LeaveDetached(Branch branch, string head)
    {
        var (path, count) = (_path!, 0);
        Do(async () => count = await new BranchWriter(_services.Git!, path, _ => { }).CountOnlyInAsync(new Branch("HEAD", head, default), isGoneFromRemote: false), error =>
        {
            if (path != _path || error != null || count == 0)
            {
                SwitchTo(branch, null, leaves: false);
                return;
            }

            LogBranch("switch");
            Ask("Leave commits behind?", [new RichLines($"{(count == 1 ? "*1 commit* belongs" : $"*{count} commits* belong")} to no branch. Create a branch first to keep {(count == 1 ? "it" : "them")}.")], "Leave behind", _ =>
            {
                ClosePopup();
                SwitchTo(branch, null, leaves: false);
            }, isDangerous: true);
        });
    }

    private void SwitchTo(Branch branch, string? current, bool leaves)
    {
        Carried? carried = null;
        IReadOnlyList<string> twins = [];
        ChangeBranches("Switching branch", "The branch was not switched", async writer =>
        {
            if (leaves)
            {
                _ = await writer.SwitchWithoutChangesAsync(branch, current!);
            }
            else
            {
                carried = await writer.SwitchWithChangesAsync(branch, current);
            }

            twins = await writer.FindTwinsAsync();
            return carried == null ? Outcome.Done : Outcome.Stopped;
        }, _ =>
        {
            _carried = carried;
            if (twins.Count > 0)
            {
                Tell($"Windows can't hold files whose names differ only in case: *{twins[0]}*{(twins.Count == 1 ? string.Empty : $" and {twins.Count - 1} more")}", isWarning: true);
            }
        }, () => (carried, null));
    }

    // Typed is what is in the filter already.
    private void AskToCreateBranch(string typed, Commit? commit = null)
    {
        if (_path == null || _problem != null || _branches is not { } branches || _changes.Status is not { } status || _writingIn != null || Stopped != null)
        {
            return;
        }

        CloseList();
        var name = new TextField("Name", typed);
        var correction = Corrected(name, RefName.For, "created as");
        var isTaken = new TextLines(() => Taken()) { IsProblem = true };
        var current = status.Branch ?? $"{status.Head?[..7]}";
        var from = commit == null && branches.Default is { } main && status.Head != null && main.Name != status.Branch
            ? new OptionField("Create branch based on…",
            [
                (main.Name, "The default branch in your repository. Pick this to start on something new that's not dependent on your current branch."),
                (current, "The currently checked out branch. Pick this if you need to build on work done on this branch."),
            ])
            : null;
        var about = status.Head == null
            ? "Your current branch is unborn (does not contain any commits). Creating a new branch will rename the current branch."
            : $"Your new branch will be based on your currently checked out branch ({RichText.Name(current)}).";
        about = commit == null ? about : $"Your new branch will be based on the commit '{commit.Summary.Replace("*", string.Empty, StringComparison.Ordinal)}' (*{commit.ShortHash}*).";
        DialogField basis = from == null ? new RichLines(about) : from;
        Ask("Create a branch", [name, correction, isTaken, basis], "Create branch", _ =>
        {
            var chosen = RefName.For(name.Value);
            ClosePopup();
            var start = from is { Chosen: 0 } ? branches.Default : null;
            start = commit == null ? start : new Branch(commit.Hash, commit.Hash, commit.At);
            ChangeBranches("Creating branch", "The branch was not created", async writer =>
            {
                await (start == null ? writer.CreateHereAsync(chosen) : writer.CreateAsync(chosen, start.Name));
                return Outcome.Done;
            }, _ =>
            {
                if (start != null)
                {
                    Switch(new Branch(chosen, start.Tip, start.At));
                }
            });
        }).IsReady = () => RefName.For(name.Value).Length > 0 && !IsTaken();

        bool IsTaken() => branches.Find(RefName.For(name.Value)) != null;

        string Taken()
        {
            var wanted = RefName.For(name.Value);
            if (IsTaken())
            {
                return $"A branch named {RichText.Name(wanted)} already exists.";
            }

            return branches.OfRemote.Any(b => b.RemoteName == wanted) ? $"A branch named {RichText.Name(wanted)} already exists on the remote." : string.Empty;
        }
    }

    private void AskToRename(Branch branch)
    {
        var upstream = _branches!.UpstreamOf(branch);
        var name = new TextField("Name", branch.Name);
        var correction = Corrected(name, RefName.For, "renamed to");
        var onRemote = new TickField($"Also rename it on {upstream?.Remote}");
        var isTaken = new TextLines(() => RefName.For(name.Value) is var wanted && wanted != branch.Name && _branches?.Find(wanted) != null ? $"A branch named {RichText.Name(wanted)} already exists." : string.Empty) { IsProblem = true };
        Ask("Rename branch", [name, correction, isTaken, .. upstream == null ? Array.Empty<DialogField>() : [onRemote]], "Rename branch", _ =>
        {
            var chosen = RefName.For(name.Value);
            ClosePopup();
            ChangeBranches("Renaming branch", "The branch was not renamed", async writer =>
            {
                await writer.RenameAsync(branch.Name, chosen);
                return Outcome.Done;
            }, _ =>
            {
                if (onRemote.IsOn)
                {
                    StartSync("Renaming branch", "The branch was not renamed on the remote", client => client.RenameAsync(upstream!, chosen, chosen), isPush: true);
                }
            });
        }).IsReady = () => RefName.For(name.Value) is { Length: > 0 } wanted && wanted != branch.Name && _branches?.Find(wanted) == null;
    }

    private void AskToDelete(Branch branch)
    {
        var (path, git) = (_path!, _services.Git!);
        var upstream = branch.IsRemote ? branch : _branches!.UpstreamOf(branch);
        var (onlyHere, onlyInBoth) = (0, 0);
        Do(async () =>
        {
            var writer = new BranchWriter(git, path, _ => { });
            onlyHere = await writer.CountOnlyInAsync(branch, isGoneFromRemote: false);
            onlyInBoth = upstream == null ? onlyHere : await writer.CountOnlyInAsync(branch with { Upstream = upstream.Name }, isGoneFromRemote: true);
        }, error =>
        {
            if (path != _path)
            {
                return;
            }

            if (error != null)
            {
                Explain("The branch was not deleted", new GitException(error), null);
                return;
            }

            Show();
        });

        void Show()
        {
            var onRemote = new TickField("Yes, delete this branch on the remote");
            var lost = new TextLines(() => (onRemote.IsOn ? onlyInBoth : onlyHere) switch
            {
                0 => string.Empty,
                1 => "1 commit is found nowhere else and will be lost.",
                var count => $"{count} commits are found nowhere else and will be lost.",
            }, isWarning: true);
            List<DialogField> fields = [new RichLines($"Delete branch {RichText.Name(branch.Name)}?"), new TextLines("This action cannot be undone."), lost];
            if (upstream != null && !branch.IsRemote)
            {
                fields.AddRange([new RichLines("*The branch also exists on the remote, do you wish to delete it there as well?*"), onRemote]);
            }

            Ask("Delete branch", fields, "Delete", _ =>
            {
                ClosePopup();
                _services.Log($"Before it was deleted, {branch.Name} of {path} was at {branch.Tip}");
                if (branch.IsRemote)
                {
                    DeleteOnRemote();
                    return;
                }

                var next = IsCurrent(branch) ? _branches!.Default : null;
                ChangeBranches("Deleting branch", "The branch was not deleted", async writer =>
                {
                    if (next != null)
                    {
                        await writer.SwitchAsync(next);
                    }

                    await writer.DeleteAsync(branch.Name);
                    return Outcome.Done;
                }, _ =>
                {
                    if (onRemote.IsOn)
                    {
                        DeleteOnRemote();
                    }
                });
            }, width: 510, isDangerous: true).AnswerIcon = Icons.Trash;
        }

        void DeleteOnRemote() => StartSync("Deleting branch", "The branch was not deleted on the remote", client => client.DeleteAsync(upstream!.Remote!, upstream.RemoteName!), isPush: true);
    }

    // For a merge into the current branch, or to rebase it.
    private void AskForBranch(bool isRebase, string? selected = null)
    {
        CloseList();
        var (path, git, branches, current) = (_path!, _services.Git!, _branches!, CurrentBranch!);
        var (preview, isLoading) = ((Preview?)null, false);
        CancellationTokenSource? reading = null;
        BranchField field = null!;
        field = new BranchField(branches, current.Name, _settings.SortsBranchesByName, Look);
        var dialog = Ask(isRebase ? $"Rebase {current.Name}" : $"Merge into {current.Name}", [field, new RichLines(Text, isCentered: true, minLines: 2)], isRebase ? "Rebase" : "Create a merge commit", _ =>
        {
            var chosen = field.Picker.Selected!;
            ClosePopup();
            if (isRebase)
            {
                AskAboutChanges("rebase", _ => Rebase(chosen, current));
            }
            else
            {
                Merge(chosen, current);
            }
        }, width: 450);
        dialog.HasCancel = false;
        dialog.AnswerWidth = 410;
        dialog.IsReady = () => preview is { Behind: > 0, Conflicts: not null };
        dialog.Closed = () =>
        {
            reading?.Cancel();
            reading?.Dispose();
        };
        dialog.Changed = field.Picker.TextChanged;
        field.Picker.Select(selected);

        void Look()
        {
            reading?.Cancel();
            reading?.Dispose();
            reading = null;
            preview = null;
            isLoading = field.Picker.Selected is { } branch && branch.Name != current.Name;
            if (isLoading)
            {
                reading = new CancellationTokenSource();
                var (name, cancel) = (field.Picker.Selected!.Name, reading.Token);
                Do(async () =>
                {
                    try
                    {
                        var found = await new BranchWriter(git, path, _ => { }).PreviewAsync(name, needsConflicts: !isRebase, cancel);
                        Post(() =>
                        {
                            if (!cancel.IsCancellationRequested)
                            {
                                (preview, isLoading) = (found, false);
                                Redraw();
                            }
                        });
                    }
                    catch (OperationCanceledException)
                    {
                        // Another branch is selected by now.
                    }
                }, _ => { });
            }

            Redraw();
        }

        string Text()
        {
            if (field.Picker.Selected is not { } branch || branch.Name == current.Name)
            {
                return string.Empty;
            }

            var isPushed = isRebase && current.Upstream != null && preview is { } p && p.Ahead > (_changes.Status?.Ahead ?? 0);
            return preview switch
            {
                null => isLoading ? "Looking at the commits…" : string.Empty,
                { Conflicts: null } => "Unable to merge unrelated histories in this repository",
                { Behind: 0 } => $"*{current.Name}* is already up to date with *{branch.Name}*",
                { Conflicts: > 0 } => $"There will be *{Count(preview.Conflicts.Value, "conflicted file")}* when merging *{branch.Name}* into *{current.Name}*",
                { Ahead: 0 } when isRebase => $"This will bring *{Count(preview.Behind, "commit")}* from *{branch.Name}* to *{current.Name}*",
                _ when isRebase => $"This will update *{current.Name}* by applying its *{Count(preview.Ahead, "commit")}* on top of *{branch.Name}*{(isPushed ? ". It will need a force push afterwards." : string.Empty)}",
                _ => $"This will merge *{Count(preview.Behind, "commit")}* from *{branch.Name}* into *{current.Name}*",
            };
        }
    }

    private static string Count(int number, string what) => number == 1 ? $"1 {what}" : $"{number} {what}s";

    private void UpdateFrom(Branch source, Branch current)
    {
        if (_settings.UpdatesByRebase && current.Upstream != null)
        {
            // It says that a force push will be needed.
            AskForBranch(isRebase: true, source.Name);
        }
        else if (_settings.UpdatesByRebase)
        {
            AskAboutChanges("rebase", _ => Rebase(source, current));
        }
        else
        {
            Merge(source, current);
        }
    }

    private void Merge(Branch branch, Branch current)
    {
        ChangeBranches("Merging", "Merge failed", writer => writer.MergeAsync(branch.Name), outcome =>
        {
            if (outcome != Outcome.Stopped)
            {
                Tell(outcome == Outcome.UpToDate ? $"*{current.Name}* is already up to date with *{branch.Name}*" : $"Successfully merged *{branch.Name}* into *{current.Name}*");
            }
        });
    }

    private void Rebase(Branch branch, Branch current)
    {
        LogBranch("rebase");
        ChangeBranches("Rebasing", "Rebase failed", writer => writer.RebaseAsync(branch.Name), outcome =>
        {
            if (outcome != Outcome.Stopped)
            {
                Rewritten(current.Name);
                Tell(outcome == Outcome.UpToDate ? $"*{current.Name}* is already up to date with *{branch.Name}*" : $"Successfully rebased *{current.Name}* onto *{branch.Name}*");
            }
        });
    }

    private void Rewritten(string? branch)
    {
        if (_branches?.Find(branch) is { } known && _branches.UpstreamOf(known) is { } upstream)
        {
            _rewritten[(_path!, known.Name)] = upstream.Tip;
        }
    }

    // Done is only called when its repository is still the open one.
    private void ChangeBranches(string title, string problem, Func<BranchWriter, Task<Outcome>> work, Action<Outcome> done, Func<(Carried?, Rewriting?)>? halfway = null)
    {
        var path = _path!;
        var (outcome, hasKeptChanges, leftOut) = (Outcome.Done, false, (IReadOnlyList<string>)[]);
        Change(problem, async (git, root) =>
        {
            var writer = new BranchWriter(git, root, progress => Post(() =>
            {
                _writeProgress = progress;
                Redraw();
            }));
            outcome = await work(writer);
            (hasKeptChanges, leftOut) = (writer.HasKeptChanges, writer.LeftOut);
        }, isHere =>
        {
            if (!isHere && outcome == Outcome.Stopped && halfway != null)
            {
                var (carried, pending) = halfway();
                SaveHalfway(path, carried, pending);
            }

            if (isHere)
            {
                done(outcome);
                SaveHalfway(path, _carried, _pending);
                if (leftOut.Count > 0)
                {
                    TellLeftOut(leftOut);
                }
                else if (hasKeptChanges)
                {
                    Tell("Your changes didn't fit everywhere. A copy of them is still in the stash.", isWarning: true);
                }
            }
        }, () => ChangeBranches(title, problem, work, done, halfway), title);
    }
}