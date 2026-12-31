using Runnel.Git;
using Runnel.History;
using Runnel.Native;
using System.Drawing;
using Windows.Win32;

namespace Runnel.Window;

// The history, and what is done with a commit.
internal sealed partial class MainWindow
{
    private const int MaxTagName = 245;
    private const nuint CopiedTimer = 7;
    private const uint CopiedTime = 2000;

    private readonly HistoryView _history;
    private bool _isHistory;

    // For tests: what is on screen.
    public HistoryView? History => _isHistory ? _history : null;

    private bool IsShowingHistory => _isHistory && IsShowingRepository;

    private HistoryView CreateHistory() => new(new HistoryActions
    {
        Read = request => _worker?.ReadHistory(request),
        ReadChanges = (oldest, newest) => _worker?.ReadChanges(oldest, newest),
        ReadDiff = ReadDiff,
        Redraw = Redraw,
        Diff = CreateDiffActions(),
        ChooseTab = ShowTab,
        ShowMenu = at => Choose(at, ItemsFor(_history.Selected)),
        ShowFileMenu = (file, at) => Choose(at, ItemsFor(file)),
        Open = file => OpenInChosenEditor(FullPath(file)),
        Explore = Explore,
        Branch = () => CurrentBranch?.Name,
        FilesWidth = () => _files ?? _settings.FilesWidth,
        ResizeFiles = ResizeFiles,
        NewTags = () => NewTags,
        CanMove = () => CanMoveCommits,
        Move = MoveCommits,
        Squash = AskToSquash,
        Dragged = Dragged,
        Dropped = (_, at) => Dropped(at),
        Copy = CopyHash,
        SaveMode = (isGraph, isAll) => SaveSettings(_settings with { IsGraph = isGraph, ShowsAllBranches = isAll }),
    });

    private void CopyHash(string hash, Rectangle button)
    {
        Shell.CopyText(Handle, hash);
        (_history.Copied, _tip) = (hash, new ToolTip("Copied!", button));
        unsafe
        {
            _ = PInvoke.SetTimer(Handle, CopiedTimer, CopiedTime, null);
        }

        Redraw();
    }

    private void ForgetCopied()
    {
        _ = PInvoke.KillTimer(Handle, CopiedTimer);
        _history.Copied = null;
        HideTip();
        Redraw();
    }

    private void ReadDiff(ChangedFile file, CommitChanges changes, bool isForced)
    {
        var (from, to) = changes.SidesOf(file);
        _worker?.ReadDiff(file, from, to, _settings.Diff.HidesWhitespace, isForced);
    }

    private void ShowTab(bool isHistory)
    {
        if (!IsShowingRepository)
        {
            return;
        }

        if (isHistory != _isHistory)
        {
            _isHistory = isHistory;
            _focusedStop = -1;
            // Before the fields: Windows takes a moment to hide them, and Git can start in the meantime.
            ReadHistory();
            _changes.HideFields();
            _history.Search!.Hide();
        }

        FocusList();
    }

    // Also when nothing is committed yet: then there is nothing to read.
    private void ReadHistory()
    {
        if (_isHistory && _branches is { } branches && _changes.Status is { } status)
        {
            _history.HasRemote = branches.Remote != null;
            if (status.Head == null)
            {
                _history.ShowNothing();
            }
            else
            {
                _history.Refresh(HashCode.Combine(branches.Fingerprint, status.Head));
            }
        }
    }

    private bool IsOnBranch(Commit commit) => !_history.ShowsAllBranches || CommitsAfter(commit) != null;

    private IReadOnlyList<MenuItem?> ItemsFor(IReadOnlyList<Commit> commits)
    {
        if (commits.Count != 1)
        {
            return
            [
                new($"Cherry-pick {commits.Count} commits…", string.Empty, CanRewrite ? () => AskToCherryPick(commits) : null),
                new($"Squash {commits.Count} commits…", string.Empty, CanMoveCommits ? () => AskToSquash(commits, commits[^1]) : null),
                new($"Reorder {commits.Count} commits…", string.Empty, CanMoveCommits ? () => _history.StartMoving(commits) : null),
                new($"Revert changes in {commits.Count} commits", string.Empty, CanRewrite && IsOnBranch(commits[^1]) ? () => Revert(commits) : null),
                null,
                new("Copy SHAs", string.Empty, () => Shell.CopyText(Handle, string.Join("\r\n", commits.Select(c => c.Hash)))),
            ];
        }

        var commit = commits[0];
        var isLast = commit.Hash == _changes.Status?.Head;
        var isPushed = !_history.IsUnpushed(commit) && _branches?.Remote != null;
        Action? undo = _changes.Last is { IsPushed: false, IsMerge: false } && Stopped == null ? UndoFromHistory : null;
        MenuItem?[] forLast =
        [
            new(_changes.Panel!.IsAmending ? "Stop amending" : "Amend commit…", string.Empty, Stopped == null ? ToggleAmend : null),
            new("Undo commit…", string.Empty, undo),
        ];
        return
        [
            .. isLast ? forLast : [],
            new("Reset to commit…", string.Empty, !isLast && CanRewrite && IsOnBranch(commit) ? () => AskToReset(commit) : null),
            new("Reorder commit", string.Empty, CanMoveCommits ? () => _history.StartMoving(commits) : null),
            new("Revert changes in commit", string.Empty, CanRewrite && IsOnBranch(commit) ? () => Revert(commits) : null),
            null,
            new("Create branch from commit", string.Empty, ForBranches(() => AskToCreateBranch(string.Empty, commit))),
            new("Create tag…", string.Empty, _writingIn == null ? () => AskToTag(commit) : null),
            .. commit.Tags.Select(t => new MenuItem($"Delete tag {t}…", string.Empty, _writingIn == null ? () => AskToDeleteTag(t) : null)),
            new("Cherry-pick commit…", string.Empty, CanRewrite ? () => AskToCherryPick(commits) : null),
            null,
            new("Copy SHA", string.Empty, () => Shell.CopyText(Handle, commit.Hash)),
            new(commit.Tags.Count > 1 ? "Copy tags" : "Copy tag", string.Empty, commit.Tags.Count > 0 ? () => Shell.CopyText(Handle, string.Join(' ', commit.Tags)) : null),
            new($"View on {Pages?.HostName ?? "the host"}", string.Empty, isPushed && Pages is { } pages ? () => _services.OpenPage(pages.Commit(commit.Hash)) : null),
        ];
    }

    private MenuItem?[] ItemsFor(ChangedFile file)
    {
        var full = FullPath(file);
        var isThere = File.Exists(full);
        return
        [
            new("Copy file path", string.Empty, () => Shell.CopyText(Handle, full)),
            new("Copy relative file path", string.Empty, () => Shell.CopyText(Handle, file.Path.Replace('/', '\\'))),
            null,
            new("Show in Explorer", string.Empty, isThere ? () => Shell.ShowInExplorer(full) : null),
            new($"Open in {ChosenEditor?.Name ?? "editor"}", string.Empty, isThere && ChosenEditor is { } editor ? () => OpenWith(editor, full) : null),
            new("Open with default program", string.Empty, isThere ? () => OpenFile(full) : null),
        ];
    }

    private void UndoFromHistory()
    {
        ShowTab(isHistory: false);
        Undo();
    }

    public void AskToTag(Commit commit)
    {
        var name = new TextField("Name", string.Empty);
        var message = new TextField("Message (optional)", string.Empty);
        var correction = Corrected(name, RefName.For, "created as");
        var isTaken = new TextLines(() => IsTaken() ? $"A tag named {RichText.Name(RefName.For(name.Value))} already exists." : string.Empty) { IsProblem = true };
        Ask("Create a tag", [name, correction, isTaken, message, new RichLines($"On {RichText.Name(commit.ShortHash)} {commit.Summary.Replace("*", string.Empty, StringComparison.Ordinal)}")], "Create tag", _ =>
        {
            var (chosen, text, path) = (RefName.For(name.Value), message.Value.Trim(), _path!);
            ClosePopup();
            ChangeBranches("Creating tag", "The tag was not created", async writer =>
            {
                await writer.CreateTagAsync(chosen, commit.Hash, text);
                return Outcome.Done;
            }, _ => SaveTags(path, tags => tags.Append(chosen)));
        }).IsReady = () => RefName.For(name.Value) is { Length: > 0 and <= MaxTagName } && !IsTaken();

        bool IsTaken() => _branches?.Tags.Contains(RefName.For(name.Value)) == true;
    }

    public void AskToDeleteTag(string tag)
    {
        var path = _path!;
        var isOnlyHere = NewTags.Contains(tag);
        var remote = isOnlyHere ? null : _branches?.Remote;
        var onRemote = new TickField($"Also delete it on {remote}");
        Ask("Delete tag", [new RichLines($"Are you sure you want to delete the tag {RichText.Name(tag)}?"), .. remote == null ? Array.Empty<DialogField>() : [onRemote]], "Delete", _ =>
        {
            ClosePopup();
            ChangeBranches("Deleting tag", "The tag was not deleted", async writer =>
            {
                await writer.DeleteTagAsync(tag);
                return Outcome.Done;
            }, _ =>
            {
                SaveTags(path, tags => tags.Where(t => t != tag));
                if (onRemote.IsOn)
                {
                    StartSync("Deleting tag", "The tag was not deleted on the remote", client => client.DeleteTagAsync(remote!, tag), isPush: true);
                }
            });
        }, isDangerous: true).AnswerIcon = Icons.Trash;
    }

    // Tags that were made here and go with the next push. Which other ones the remote has is not known without asking it.
    private IReadOnlyList<string> NewTags => _path == null || _branches == null ? [] : [.. (_services.Book.Find(_path)?.NewTags ?? []).Where(_branches.Tags.Contains)];

    private void SaveTags(string path, Func<IEnumerable<string>, IEnumerable<string>> change)
    {
        if (_services.Book.Find(path) is { } known)
        {
            _services.Book.Replace(path, known with { NewTags = [.. change(known.NewTags).Distinct()] });
        }
    }

    private bool HistoryKey(int key)
    {
        if (MoveBetweenStops(key))
        {
            return true;
        }

        if (FocusedField is { } field)
        {
            switch (key)
            {
                case Keyboard.Escape:
                    field.Clear();
                    FocusList();
                    return true;
                case Keyboard.Down or Keyboard.Enter:
                    FocusList();
                    return true;
                default:
                    return false;
            }
        }

        if (IsOnStop)
        {
            return false;
        }

        _focusedStop = -1;
        var isUsed = _history.Key(key);
        if (isUsed)
        {
            Redraw();
        }

        return isUsed;
    }
}