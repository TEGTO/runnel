using Runnel.App;
using Runnel.Changes;
using Runnel.Diff;
using Runnel.Git;
using Runnel.Native;
using Runnel.Settings;
using System.Drawing;

namespace Runnel.Window;

// What is done with the changes: commit, amend, undo, discard, ignore, open.
internal sealed partial class MainWindow
{
    private const int MaxListed = 10;
    private const int MaxExtensions = 5;
    // Windows can't move longer ones to the Recycle Bin.
    private const int MaxRecycledPath = 259;

    private IReadOnlyList<Editor> _editors = [];
    // Of the repository something is being changed in now. One at a time.
    private string? _writingIn;
    private Task _writing = Task.CompletedTask;
    // For the toolbar, when it takes longer.
    private string? _writeTitle;
    private GitProgress _writeProgress = new("Hang on…", null);

    private Editor? ChosenEditorOfAll => Editors.Named(_settings.Editor, _editors) ?? (_editors.Count > 0 ? _editors[0] : Editors.DefaultProgram);

    // For the open repository.
    private Editor? ChosenEditor => (ListedPath is { } listed ? Editors.Named(_services.Book.Find(listed)?.Editor, _editors) : null) ?? ChosenEditorOfAll;

    private Action? OpenInEditor => _path != null && !_isMissing && ChosenEditor is { } editor ? () => OpenWith(editor, _path) : null;

    private IReadOnlyList<Suggestion> Suggestions =>
    [
        .. (StashSuggestion ?? NextSuggestion) is { } next ? [next] : Array.Empty<Suggestion>(),
        .. OpenInEditor is { } open ? [new Suggestion("Open the repository in your external editor", ("Select your editor in ", "Options", ShowOptions), "Repository", "Ctrl+Shift+A", Icons.Code, $"Open in {ChosenEditor!.Name}", open)] : Array.Empty<Suggestion>(),
        new("View the files of your repository in Explorer", null, "Repository", "Ctrl+Shift+F", Icons.Folder, "Show in Explorer", () => Shell.Open(_path!)),
        .. WebPage(_path) is { } page ? [new Suggestion($"Open the repository page {WhereOf(_path)}", null, "Repository", "Ctrl+Shift+G", Icons.Outside, $"View {WhereOf(_path)}", () => _services.OpenPage(page))] : Array.Empty<Suggestion>(),
    ];

    // In the background, because it reads a few hundred entries of the registry.
    public void LookForEditors(Func<IReadOnlyList<Editor>> find) => _ = Task.Run(() =>
    {
        var found = find();
        Post(() =>
        {
            _editors = found;
            Redraw();
        });
    });

    private void Commit(bool skipsHooks = false, bool takesHidden = false, bool takesConflicts = false, bool takesDetached = false)
    {
        if (_changes is not { Panel: { CanCommit: true } panel, Status: { } status })
        {
            return;
        }

        // Git commits a merge or the next commit of a rebase as a whole.
        if (Stopped is { Kind: not OperationKind.Stash })
        {
            ShowConflicts();
            return;
        }

        if (status is { Branch: null, Head: not null } && !takesDetached)
        {
            AskAboutDetached(() => Commit(skipsHooks, takesHidden, takesConflicts, takesDetached: true));
            return;
        }

        var chosen = _changes.Choices.Chosen(status.Files);
        var hidden = chosen.Select(c => c.File).Except(_changes.Rows.Files).Count();
        if (hidden > 0 && !takesHidden)
        {
            Confirm(Prompts.CommitHidden, "Commit filtered changes?", [new TextLines($"You have a filter applied. There {(hidden == 1 ? "is a hidden change" : $"are {hidden} hidden changes")} that will be committed. Are you sure you want to commit these changes?")], "Commit anyway", () => Commit(skipsHooks, takesHidden: true, takesConflicts, takesDetached: true));
            return;
        }

        var request = new CommitRequest(chosen, panel.Message, status.Head, panel.IsAmending, skipsHooks, takesConflicts);
        var (path, typed) = (_path!, panel.Draft);
        if (request.IsAmend)
        {
            LogBranch("amend");
        }

        _changes.IsCommitting = true;
        Write("Commit failed", writer => writer.CommitAsync(request), isHere =>
        {
            if (isHere)
            {
                if (request.IsAmend)
                {
                    Rewritten(status.Branch);
                }

                panel.StopAmend();
                _changes.Committed();
            }

            // Not what was typed for the next one while this one was running.
            if (isHere && !request.IsAmend && panel.Draft == typed)
            {
                panel.Load(Draft.Empty);
            }
            else if (!isHere && !request.IsAmend)
            {
                SaveDraft(path, Draft.Empty);
            }

            SaveDraft();
        }, () => Commit(skipsHooks, takesHidden: true, takesConflicts, takesDetached: true));
    }

    private void AskAboutDetached(Action commit)
    {
        var where = new OptionField("No branch is checked out, so nothing would point to the new commit.",
        [
            ("Create a branch first", "The changes come along, and the commit is easy to find again"),
            ("Commit without a branch", "It gets lost as soon as you switch to a branch"),
        ]);
        Ask("Commit without a branch?", [where], "Continue", _ =>
        {
            ClosePopup();
            if (where.Chosen == 0)
            {
                AskToCreateBranch(string.Empty);
            }
            else
            {
                commit();
            }
        }, width: 450);
    }

    private void Undo()
    {
        if (Stopped is { Kind: not OperationKind.Stash })
        {
            ShowConflicts();
        }
        else if (_changes.Last is { } last)
        {
            var path = _path!;
            LogBranch("undo");
            Write("Undo failed", writer => writer.UndoAsync(last), isHere =>
            {
                if (isHere)
                {
                    _changes.Panel!.BringBack(last);
                }
                else
                {
                    SaveDraft(path, Draft.Of(last));
                }
            }, Undo);
        }
    }

    // From the menu of the last commit in the history.
    public void ToggleAmend()
    {
        var panel = _changes.Panel!;
        if (panel.IsAmending)
        {
            panel.StopAmend();
            _changes.UpdatePanel();
        }
        else if (_changes.Last is { IsPushed: true })
        {
            Confirm(Prompts.ForcePush, "Amend a pushed commit?", [new TextLines("The last commit is on a remote already. Amending replaces it by a new one, so the next push has to be a force push, and everybody who has the old one gets a conflict.")], "Amend anyway", Start);
        }
        else
        {
            Start();
        }

        Redraw();

        void Start()
        {
            if (_changes.Last is { } last)
            {
                ShowTab(isHistory: false);
                panel.StartAmend(last);
                _changes.UpdatePanel();
                panel.Summary.Focus();
            }
        }
    }

    // So that what a rewrite replaced can still be found.
    private void LogBranch(string operation) => _services.Log($"Before {operation}, {BranchName} of {_path} was at {_changes.Status?.Head}");

    // Runs it beside the window. Done gets whether its repository is still the open one. Again repeats it after another Git has finished.
    private void Write(string problem, Func<RepositoryWriter, Task> work, Action<bool> done, Action again) =>
        Change(problem, (git, root) => work(new RepositoryWriter(git, root)), done, again);

    // With a title it is shown in the toolbar.
    private void Change(string problem, Func<GitRunner, string, Task> work, Action<bool> done, Action again, string? title = null)
    {
        if (_writingIn != null || _path == null || _services.Git == null)
        {
            return;
        }

        var (path, git) = (_path, _services.Git);
        (_writingIn, _writeTitle, _writeProgress) = (path, title, new GitProgress("Hang on…", null));
        _changes.IsBusy = true;
        Redraw();
        _writing = Task.Run(async () =>
        {
            Exception? error = null;
            try
            {
                await work(git, path);
            }
            catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
            {
                error = ex;
            }

            Post(() =>
            {
                var isHere = path == _path;
                _writingIn = null;
                (_changes.IsCommitting, _changes.IsBusy) = (false, false);
                if (error == null)
                {
                    done(isHere);
                }
                else
                {
                    Explain(isHere ? problem : $"{problem}: {Path.GetFileName(path)}", error, isHere ? again : null);
                }

                if (isHere)
                {
                    _worker?.Refresh();
                }

                Redraw();
            });
        });
    }

    private void Explain(string problem, Exception error, Action? again)
    {
        switch (error)
        {
            case HookException when again != null:
                Ask("A commit hook has failed", [new TextLines("A hook of this repository did not accept the commit. It said:"), Output(error.Message.Length == 0 ? "(nothing)" : error.Message)], "Commit without hooks", _ =>
                {
                    ClosePopup();
                    Commit(skipsHooks: true, takesHidden: true, takesConflicts: true);
                }, width: 640, isDangerous: true).AnswerWidth = 160;
                break;
            case ConflictException conflicts when again != null:
                Ask("Confirm committing conflicted files", [new TextLines("These files still have the marks that Git left where both sides changed the same lines:"), new TextLines(Listed(conflicts.Files), isPath: true)], "Yes, commit files", _ =>
                {
                    ClosePopup();
                    Commit(takesHidden: true, takesConflicts: true);
                }, width: 450, isDangerous: true).AnswerWidth = 140;
                break;
            case NoIdentityException when again != null:
                AskForIdentity(again);
                break;
            case LockedException when again != null:
                Ask("The repository is locked", [new TextLines("Another Git is working in this repository. Wait until it has finished and try again.\n\nIf none is running, one has crashed and left this file. Only then delete it:"), new RichLines(RichText.Name(@".git\index.lock"))], "Try again", _ =>
                {
                    ClosePopup();
                    again();
                });
                break;
            case ChangedMeanwhileException changed when again != null:
                _changes.SelectFile(changed.File.Path);
                Ask("The file has changed", [new TextLines($"{error.Message} Nothing was done. Look at the lines again.")], "OK", _ => ClosePopup()).HasCancel = false;
                break;
            default:
                var dialog = Ask(problem, [Output(error.Message)], "Close", _ => ClosePopup(), width: 640);
                (dialog.HasCancel, dialog.ClosesOutside, dialog.IsProblem) = (false, false, true);
                break;
        }
    }

    private OutputField Output(string text) => new(text, said => Shell.CopyText(Handle, said), AskMenu);

    private void AskForIdentity(Action then)
    {
        var name = new TextField("Name", string.Empty, "Your name");
        var address = new TextField("Email", string.Empty, "you@example.com");
        var place = new ChoiceField("Use them for", ["All repositories on this computer", "Only this repository"], 0);
        Ask("Who is committing?", [new TextLines("Every commit says who made it. Git doesn't know that yet."), name, address, place], "Save and commit", _ =>
        {
            var (who, where, isForAll) = (name.Value.Trim(), address.Value.Trim(), place.Chosen == 0);
            ClosePopup();
            Write("The name was not saved", writer => writer.SetIdentityAsync(who, where, isForAll), _ => then(), () => { });
        }).IsReady = () => name.Value.Trim().Length > 0 && address.Value.Trim().Length > 0;
    }

    private void AskToDiscard(IReadOnlyList<ChangedFile> chosen, bool isEverything = false)
    {
        // A folder with a repository of its own is more than a change.
        var files = chosen.Where(f => f.Kind != ChangeKind.Conflicted && !Directory.Exists(FullPath(f))).ToList();
        if (files.Count == 0 || _writingIn != null)
        {
            return;
        }

        var isAll = files.Count == _changes.Status!.Files.Count;
        var isFew = files.Count <= MaxListed;
        List<DialogField> fields =
        [
            new TextLines(isFew ? "Are you sure you want to discard all changes to:" : $"Are you sure you want to discard all changes to {files.Count} files?"),
            .. isFew ? [new TextLines(string.Join('\n', files.Select(f => f.Path.Replace('/', '\\'))), isPath: true)] : Array.Empty<DialogField>(),
            .. files.Count < chosen.Count ? [new TextLines("Files with conflicts and folders with a repository of their own are left as they are.")] : Array.Empty<DialogField>(),
            new TextLines("Changes can be restored by retrieving them from the Recycle Bin."),
        ];
        // As in Desktop Plus: always asked for everything at once.
        Confirm(isEverything ? Prompts.None : Prompts.Discard, isAll ? "Confirm discard all changes" : "Confirm discard changes", fields, isAll ? "Discard all" : "Discard changes", () => Discard(files), width: 450, answerWidth: 140, Icons.Trash);
    }

    private void Discard(IReadOnlyList<ChangedFile> files)
    {
        var there = files.Where(f => File.Exists(FullPath(f))).ToList();
        _ = Shell.Recycle(Handle, [.. there.Select(FullPath).Where(p => p.Length <= MaxRecycledPath)]);
        // Those that could not be moved keep their changes, unless the user says otherwise.
        var left = there.Where(f => File.Exists(FullPath(f))).ToList();
        Restore([.. files.Except(left)], () =>
        {
            if (left.Count > 0)
            {
                AskToDiscardForGood(left);
            }
        });
    }

    private void AskToDiscardForGood(List<ChangedFile> files)
    {
        Confirm(Prompts.DiscardForGood, "Discard without Recycle Bin?", [new TextLines("These files could not be moved to the Recycle Bin, so nothing was done to them:"), new TextLines(Listed(files), isPath: true), new RichLines("*Changes CANNOT be restored after deletion!*")], "Discard for good", () =>
        {
            var paths = files.Where(f => f.Kind is ChangeKind.New or ChangeKind.Renamed).Select(FullPath).ToList();
            Write("Not everything was discarded", async writer =>
            {
                paths.ForEach(File.Delete);
                await writer.RestoreAsync(files);
            }, _ => { }, () => Restore(files, () => { }));
        }, width: 450, answerWidth: 140, Icons.Trash);
    }

    private static string Listed(IReadOnlyList<ChangedFile> files) => Listed([.. files.Select(f => f.Path)]);

    private static string Listed(IReadOnlyList<string> files) =>
        string.Join('\n', files.Take(MaxListed).Select(f => f.Replace('/', '\\'))) + (files.Count > MaxListed ? $"\n… and {files.Count - MaxListed} more" : string.Empty);

    private void Restore(IReadOnlyList<ChangedFile> files, Action then)
    {
        if (files.Count == 0)
        {
            then();
            return;
        }

        Write("Not everything was discarded", writer => writer.RestoreAsync(files), isHere =>
        {
            if (isHere)
            {
                _changes.Choices.Set(files, isChosen: true);
                then();
            }
        }, () => Restore(files, then));
    }

    private void AskToDiscardLines(ChangedFile file, LineChoice lines)
    {
        var count = Enumerable.Range(0, lines.Diff.Lines.Count).Count(lines.Has);
        var what = count == 1 ? "this line" : $"these {count} lines";
        Confirm(Prompts.Discard, "Confirm discard changes", [new TextLines($"Are you sure you want to discard {what} of:"), new TextLines(file.Path.Replace('/', '\\'), isPath: true), new TextLines("Changes CANNOT be restored after deletion!")], "Discard changes", DiscardLines, width: 450, answerWidth: 140, Icons.Trash);

        void DiscardLines()
        {
            var head = _changes.Status?.Head;
            Write("The lines were not discarded", writer => writer.DiscardLinesAsync(file, lines, head), _ => { }, DiscardLines);
        }
    }

    private void Ignore(params IReadOnlyList<string> patterns)
    {
        var root = _path!;
        Do(() =>
        {
            IgnoreFile.Add(root, patterns);
            return Task.CompletedTask;
        }, error =>
        {
            if (error != null)
            {
                Explain("Not added to .gitignore", new GitException(error), null);
            }

            _worker?.Refresh();
        });
    }

    private void ShowFileMenu(Point at)
    {
        if (_changes.SelectedFiles is { Count: > 0 } files)
        {
            Choose(at, ItemsFor(files, _changes.SelectedFolder));
        }
    }

    private void ShowHeaderMenu(Point at) => Choose(at,
    [
        new("Discard all changes…", string.Empty, DiscardAll),
        new("Stash all changes", string.Empty, ForStash()),
        new("Stash ticked changes", string.Empty, Ticked is { Count: > 0 } ticked && ticked.Count < _changes.Status!.Files.Count ? ForStash(ticked) : null),
    ]);

    // Also those of which only some lines are ticked.
    private IReadOnlyList<ChangedFile>? Ticked => _changes.Status is { } status ? [.. _changes.Choices.Chosen(status.Files).Select(c => c.File)] : null;

    private Action? DiscardAll => _changes.Status is { Files.Count: > 0 } status && _path != null ? () => AskToDiscard(status.Files, isEverything: true) : null;

    private void ShowLinesMenu(Point at, LineChoice lines)
    {
        var file = _changes.Selected!;
        var chosen = Enumerable.Range(0, lines.Diff.Lines.Count).Where(lines.Has).Select(i => lines.Diff.Lines[i].Kind).ToList();
        // Of all that stands together, as in Desktop Plus: a line that was taken away is half of a change if another one was put there.
        var (first, last) = LineChoice.All(lines.Diff).BlockAt(Enumerable.Range(0, lines.Diff.Lines.Count).FirstOrDefault(lines.Has));
        var kinds = lines.Diff.Lines.Skip(first).Take(last - first + 1).Select(l => l.Kind).ToList();
        var kind = (kinds.Contains(DiffLineKind.Added), kinds.Contains(DiffLineKind.Deleted)) switch
        {
            (true, false) => "added",
            (false, true) => "removed",
            _ => "modified",
        };
        // There is no file to put single lines back into.
        var canDiscard = file.Kind is not (ChangeKind.Deleted or ChangeKind.Conflicted) && _writingIn == null;
        Choose(at, [new($"Discard {kind} line{(chosen.Count == 1 ? string.Empty : "s")}{Dots(Prompts.Discard)}", string.Empty, canDiscard ? () => AskToDiscardLines(file, lines) : null)]);
    }

    private IReadOnlyList<MenuItem?> ItemsFor(IReadOnlyList<ChangedFile> files, string? folder)
    {
        var only = files.Count == 1 && folder == null ? files[0] : null;
        // Git goes on showing changes of files it knows.
        var isNew = files.All(f => f.Kind == ChangeKind.New);
        List<string> paths = folder != null ? [folder] : [.. files.Select(f => f.Path.TrimEnd('/'))];
        var full = paths.ConvertAll(p => Path.GetFullPath(Path.Combine(_path!, p)));
        var first = full.Find(Path.Exists);
        return
        [
            new(DiscardText(), "Del", _writingIn == null ? () => AskToDiscard(files) : null),
            new(StashText(), string.Empty, ForStash(files)),
            null,
            .. IgnoreItems(only, folder, files, isNew),
            null,
            .. files.Count > 1 && folder == null ? TickItems(files) : [],
            .. folder == null ? [] : FolderItems(folder),
            new(paths.Count == 1 ? $"Copy {Kind()} path" : "Copy paths", string.Empty, () => Shell.CopyText(Handle, string.Join("\r\n", full))),
            new(paths.Count == 1 ? $"Copy relative {Kind()} path" : "Copy relative paths", string.Empty, () => Shell.CopyText(Handle, string.Join("\r\n", paths.Select(p => p.Replace('/', '\\'))))),
            null,
            new("Show in Explorer", string.Empty, first == null ? null : () => Shell.ShowInExplorer(first)),
            new($"Open in {ChosenEditor?.Name ?? "editor"}", string.Empty, first != null && ChosenEditor is { } editor ? () => OpenWith(editor, [.. full.Where(Path.Exists).Take(MaxListed)]) : null),
            new("Open with default program", string.Empty, only != null && first != null ? () => OpenFile(first) : null),
        ];

        string DiscardText()
        {
            if (folder != null)
            {
                return $"Discard changes in folder{Dots(Prompts.Discard)}";
            }

            return files.Count == 1 ? $"Discard changes{Dots(Prompts.Discard)}" : $"Discard {files.Count} selected changes{Dots(Prompts.Discard)}";
        }

        string StashText()
        {
            if (folder != null)
            {
                return "Stash changes in folder";
            }

            return files.Count == 1 ? "Stash changes" : $"Stash {files.Count} selected changes";
        }

        string Kind() => folder == null ? "file" : "folder";
    }

    private MenuItem?[] TickItems(IReadOnlyList<ChangedFile> files) =>
    [
        new("Include selected files", string.Empty, () => _changes.SetChosen(files, isChosen: true)),
        new("Exclude selected files", string.Empty, () => _changes.SetChosen(files, isChosen: false)),
        null,
    ];

    private MenuItem?[] FolderItems(string folder) =>
    [
        new("Expand contents", string.Empty, () => _changes.OpenContents(folder, isOpen: true)),
        new("Collapse contents", string.Empty, () => _changes.OpenContents(folder, isOpen: false)),
        null,
    ];

    private List<MenuItem?> IgnoreItems(ChangedFile? only, string? folder, IReadOnlyList<ChangedFile> files, bool isNew)
    {
        const string Where = "(add to .gitignore)";
        if (folder != null)
        {
            return [new($"Ignore folder {Where}", string.Empty, isNew ? () => Ignore(IgnoreFile.PatternForFolder(folder)) : null)];
        }

        var canIgnore = isNew && files.All(f => f.Path != IgnoreFile.Name);
        if (only == null)
        {
            return
            [
                new($"Ignore {files.Count} selected files {Where}", string.Empty, canIgnore ? () => Ignore([.. files.Select(f => IgnoreFile.PatternForFile(f.Path.TrimEnd('/')))]) : null),
                .. files.Select(f => Path.GetExtension(f.Path)).Where(e => e.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxExtensions)
                    .Select(e => new MenuItem($"Ignore all {e} files {Where}", string.Empty, canIgnore ? () => Ignore(IgnoreFile.PatternForExtension(e)) : null)),
            ];
        }

        var parents = new List<MenuItem?>();
        for (var slash = only.Path.TrimEnd('/').LastIndexOf('/'); slash > 0; slash = only.Path.LastIndexOf('/', slash - 1))
        {
            var parent = only.Path[..slash];
            parents.Add(new MenuItem($"/{parent.Replace("&", "&&", StringComparison.Ordinal)}", string.Empty, () => Ignore(IgnoreFile.PatternForFolder(parent))));
        }

        var extension = Path.GetExtension(only.Path);
        List<MenuItem?> items = [new($"Ignore file {Where}", string.Empty, canIgnore ? () => Ignore(IgnoreFile.PatternForFile(only.Path.TrimEnd('/'))) : null)];
        if (parents.Count > 0)
        {
            items.Add(new($"Ignore folder {Where}", string.Empty, null, Items: canIgnore ? parents : null));
        }

        if (extension.Length > 1)
        {
            items.Add(new($"Ignore all {extension} files {Where}", string.Empty, canIgnore ? () => Ignore(IgnoreFile.PatternForExtension(extension)) : null));
        }

        return items;
    }

    // A program or a script would run instead of being shown.
    private void OpenFile(string path)
    {
        if (Shell.IsDangerous(path))
        {
            Shell.ShowInExplorer(path);
        }
        else
        {
            _services.OpenFile(path);
        }
    }

    private string FullPath(ChangedFile file) => Path.GetFullPath(Path.Combine(_path!, file.Path));

    // What was typed for the next commit is kept with the repository.
    private void SaveDraft()
    {
        if (_path != null)
        {
            SaveDraft(_path, _changes.Panel!.Draft);
        }
    }

    private void SaveDraft(string path, Draft draft)
    {
        if (_services.Book.Find(path) is { } known && new Draft(known.Summary, known.Description, known.CoAuthors) != draft)
        {
            _services.Book.Replace(path, known with { Summary = draft.Summary, Description = draft.Description, CoAuthors = draft.CoAuthors });
        }
    }
}