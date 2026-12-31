using Runnel.Conflicts;
using Runnel.Git;
using Runnel.Native;
using System.Drawing;
using Windows.Win32;

namespace Runnel.Window;

// Operations that have stopped halfway, and the line below the toolbar that tells about them and other news.
internal sealed partial class MainWindow
{
    private const uint NoticeTime = 5000;
    // Long enough to think about it.
    private const uint UndoTime = 15000;
    private const nuint NoticeTimer = 2;

    private readonly Dictionary<string, Resolution> _resolved = new(StringComparer.Ordinal);
    // Repositories whose window was opened by itself already.
    private readonly HashSet<string> _shownConflicts = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<Conflict> _conflicts = [];
    private Carried? _carried;
    // What has stopped here was on screen, so once it is gone it is over, also when it was ended somewhere else.
    private bool _isStopSeen;
    private Notice? _news;

    // For tests: what is said below the toolbar.
    public Notice? Notice
    {
        get
        {
            if (_path == null || _problem != null)
            {
                return _pulled ?? UpdateNotice;
            }

            if (Stopped is { } operation && _writingIn != _path)
            {
                return new Notice(TextFor(operation), IsWarning: true, (_conflicts.Count > 0 ? "View conflicts" : "Continue or abort", ShowConflicts));
            }

            if (_changes.Panel!.IsAmending && _news == null)
            {
                return new Notice("Your changes will modify the *last commit*.", IsWarning: true, ("Stop amending", ToggleAmend));
            }

            return _news ?? _pulled ?? UpdateNotice;
        }
    }

    // Git keeps no note of changes that didn't fit, but their conflicts are there.
    private Operation? Stopped => _branches?.Operation ?? (_conflicts.Count > 0 ? new Operation(OperationKind.Stash, _changes.Status?.Branch, "your changes") : null);

    private string TextFor(Operation operation)
    {
        var what = operation.Kind switch
        {
            OperationKind.Merge => $"merging into *{operation.Ours}*",
            OperationKind.Rebase when _pending is { Kind: OperationKind.Rebase } pending => $"{pending.Name}ing",
            OperationKind.Rebase => $"rebasing *{operation.Theirs}*",
            OperationKind.CherryPick => $"cherry-picking onto *{operation.Ours}*",
            OperationKind.Revert => $"reverting on *{operation.Ours}*",
            _ => $"with your changes on *{operation.Ours}*",
        };
        return _conflicts.Count > 0 ? $"Resolve conflicts to continue {what}." : $"Git has not finished {what}.";
    }

    // For a few seconds.
    private void Tell(string text, bool isWarning = false, Action? undo = null)
    {
        _news = new Notice(text, isWarning, undo == null ? null : ("Undo", undo), Forget);
        _ = PInvoke.KillTimer(Handle, NoticeTimer);
        unsafe
        {
            // What went wrong stays until it was read.
            var time = undo == null ? NoticeTime : UndoTime;
            _ = isWarning ? 0 : PInvoke.SetTimer(Handle, NoticeTimer, time, null);
        }

        Redraw();
    }

    private void Forget()
    {
        _ = PInvoke.KillTimer(Handle, NoticeTimer);
        _news = null;
        Redraw();
    }

    private void BranchesWereRead(BranchesRead read)
    {
        // What was read in the middle of a rebase or a switch is wrong already.
        if (_writingIn == _path)
        {
            return;
        }

        // Git empties its note when a fetch fails, but the last good one still was when it was.
        (_branches, _conflicts) = (read.Branches with { FetchedAt = read.Branches.FetchedAt ?? _branches?.FetchedAt }, read.Conflicts);
        UsePictures();
        foreach (var path in _resolved.Keys.Where(k => _conflicts.All(c => c.Path != k)).ToList())
        {
            _ = _resolved.Remove(path);
        }

        Opened<Branches.BranchPopup>()?.Picker.Refresh(read.Branches);
        ReadHistory();
        PlanFetch();
        if (Stopped == null)
        {
            _ = _shownConflicts.Remove(_path!);
            _pending = !_isStopSeen && _changes.Status?.Head == _pending?.Rewrite.Before ? _pending : null;
            (_carried, _isStopSeen) = (_isStopSeen ? null : _carried, false);
        }
        else
        {
            _isStopSeen = true;
            // Another one, begun in a terminal.
            var ours = Stopped.Kind == OperationKind.Rebase ? Stopped.Theirs : Stopped.Ours;
            _pending = Stopped.Kind == _pending?.Kind && ours == _pending.Rewrite.Branch ? _pending : null;
            if (_conflicts.Count > 0 && _popup == null && _shownConflicts.Add(_path!))
            {
                ShowConflicts();
            }
        }

        SaveHalfway(_path!, _carried, _pending);
        Redraw();
    }

    // The names of its two sides. Git calls the commit that is moved the changes of the branch, and the branch a commit without a name.
    private Operation Named(Operation operation)
    {
        if (operation.Kind == OperationKind.Rebase && _pending is { Kind: OperationKind.Rebase } pending)
        {
            return operation with { Ours = pending.Rewrite.Branch, Theirs = $"{pending.Name} commit" };
        }

        // Not onto a branch, so maybe within itself, and then its name alone would fit to both sides.
        return operation.Kind == OperationKind.Rebase && _branches?.Find(operation.Ours ?? string.Empty) == null ? operation with { Theirs = $"the moved commit of {operation.Theirs}" } : operation;
    }

    private void TellLeftOut(IReadOnlyList<string> files) =>
        Tell(files.Count == 1 ? $"Your new file *{Plain(files[0])}* could not be put here. It is still in the stash." : $"Your new file *{Plain(files[0])}* and {files.Count - 1} more could not be put here. They are still in the stash.", isWarning: true);

    private void ShowConflicts()
    {
        if (Stopped is not { } operation)
        {
            return;
        }

        var name = NameOf(operation);
        var isStash = operation.Kind == OperationKind.Stash;
        var list = new ConflictList(State, new ConflictActions(ChosenEditor?.Name, Open, (file, at) => ChooseFor(file, at, operation), file =>
        {
            _ = _resolved.Remove(file.Path);
            Redraw();
        }));
        var dialog = Ask(isStash ? "Resolve conflicts with your changes" : $"Resolve conflicts before {char.ToUpperInvariant(name[0])}{name[1..]}",
            [list, new TextLines(() => State().Open == 0 ? string.Empty : "Open the files in your tool of choice, or close to resolve them later.")],
            isStash ? "Done" : $"Continue {name}", _ => Continue(operation), width: 500);
        dialog.IsReady = () => State().Open == 0;
        dialog.AnswerWidth = 140;
        dialog.CancelText = $"Abort {name}";
        dialog.Cancel = () => AskToAbort(operation);
        if (isStash && _carried == null)
        {
            // Where the changes came from is not known, so there is nothing to go back to.
            (dialog.CancelText, dialog.Cancel) = ("Close", null);
        }

        ConflictState State() => new(_conflicts, _resolved, Named(operation));

        void Open(Conflict file)
        {
            if (ChosenEditor is { } editor)
            {
                OpenWith(editor, Path.GetFullPath(Path.Combine(_path!, file.Path)));
            }
        }
    }

    private void ChooseFor(Conflict file, Point at, Operation operation) => Choose(at,
    [
        new("Open with default program", string.Empty, () => OpenFile(Path.GetFullPath(Path.Combine(_path!, file.Path)))),
        new("Show in Explorer", string.Empty, () => Shell.ShowInExplorer(Path.GetFullPath(Path.Combine(_path!, file.Path)))),
        null,
        new(ConflictState.UseText(file.Ours, Named(operation).Ours), string.Empty, () => Resolve(file, Resolution.Ours)),
        new(ConflictState.UseText(file.Theirs, Named(operation).Theirs), string.Empty, () => Resolve(file, Resolution.Theirs)),
        .. file.IsManual ? [new("Use the file as it is now", string.Empty, () => Resolve(file, Resolution.AsItIs))] : Array.Empty<MenuItem?>(),
    ]);

    // Only noted; Continue does it.
    public void Resolve(Conflict file, Resolution resolution)
    {
        _resolved[file.Path] = resolution;
        Redraw();
    }

    private void Continue(Operation operation)
    {
        var resolved = _conflicts.ToDictionary(c => c.Path, c => _resolved.GetValueOrDefault(c.Path, Resolution.AsItIs));
        var (carried, name) = (_carried, NameOf(operation));
        var finished = _pending is { } pending && pending.Kind == operation.Kind ? pending : null;
        var isOther = false;
        ClosePopup();
        ChangeBranches($"Continuing {name}", $"The {name} did not go on", async writer =>
        {
            // Another stash may have been restored in a terminal meanwhile.
            isOther = carried != null && !await writer.HasConflictsOfAsync(carried.Commit);
            var outcome = await writer.ContinueAsync(operation, resolved);
            if (outcome != Outcome.Stopped && finished != null)
            {
                finished = finished with { Rewrite = await writer.History.FinishAsync(finished.Rewrite) };
            }

            if (operation.Kind == OperationKind.Stash && carried is { LeftOut.Count: 0 } && !isOther)
            {
                // All of it is in the folder now.
                await writer.DropAsync(carried.Commit);
            }

            return outcome;
        }, outcome =>
        {
            _carried = null;
            _resolved.Clear();
            // The next commit of a rebase may have conflicts of its own.
            _ = _shownConflicts.Remove(_path!);
            if (outcome != Outcome.Stopped && finished != null)
            {
                _pending = null;
                Settle(finished);
            }
            else if (operation.Kind == OperationKind.Stash && carried is { LeftOut.Count: > 0 } && !isOther)
            {
                TellLeftOut(carried.LeftOut);
            }
            else if (operation.Kind == OperationKind.Stash && (carried == null || isOther))
            {
                Tell("The stash is still there. Discard it when you don't need it any more.");
            }
            else if (outcome != Outcome.Stopped && operation.Kind is OperationKind.Merge or OperationKind.Rebase)
            {
                if (operation.Kind == OperationKind.Rebase)
                {
                    Rewritten(operation.Theirs);
                }

                Tell(operation.Kind == OperationKind.Merge ? $"Successfully merged *{operation.Theirs}* into *{operation.Ours}*" : $"Successfully rebased *{operation.Theirs}* onto *{operation.Ours}*");
            }
        });
    }

    private void AskToAbort(Operation operation)
    {
        var name = NameOf(operation);
        var dialog = Ask($"Confirm abort {name}", [new TextLines($"Are you sure you want to abort this {name}?"), new TextLines("This will take you back to the original branch state and the conflicts you have already resolved will be discarded.")], $"Abort {name}", _ =>
        {
            ClosePopup();
            Abort(operation, losesEdits: false);
        }, isDangerous: true);
        (dialog.Cancel, dialog.IsCancelOnly) = (ShowConflicts, true);
        dialog.AnswerWidth = 140;
    }

    private void Abort(Operation operation, bool losesEdits)
    {
        var (name, carried) = (NameOf(operation), _carried);
        var pending = _pending is { } known && known.Kind == operation.Kind ? known : null;
        IReadOnlyList<string> edited = [];
        ChangeBranches($"Aborting {name}", $"The {name} was not aborted", async writer =>
        {
            edited = losesEdits ? [] : await writer.EditedSinceAsync(operation, carried);
            if (edited.Count > 0)
            {
                return Outcome.Stopped;
            }

            await writer.AbortAsync(operation, carried);
            if (pending != null)
            {
                await writer.History.AbortedAsync(pending.Rewrite);
            }

            return Outcome.Done;
        }, outcome =>
        {
            if (outcome == Outcome.Stopped)
            {
                AskToLose(edited, name, () => Abort(operation, losesEdits: true));
                return;
            }

            (_carried, _pending) = (null, null);
            _resolved.Clear();
            // What was said when it stopped is not true any more.
            Forget();
        });
    }

    private void AskToLose(IReadOnlyList<string> files, string name, Action go)
    {
        var dialog = Ask("Lose your latest changes?", [new TextLines($"These files have no conflicts, but were changed after the {name} had stopped. Aborting it throws these changes away, and they can't be recovered:"), new TextLines(Listed(files), isPath: true)], "Abort anyway", _ =>
        {
            ClosePopup();
            go();
        }, width: 450, isDangerous: true);
        dialog.AnswerWidth = 140;
    }
}