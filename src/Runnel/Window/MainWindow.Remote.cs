using Runnel.App;
using Runnel.Changes;
using Runnel.Git;
using Runnel.Native;
using Runnel.Remotes;
using Runnel.Repositories;
using Runnel.Settings;
using System.Drawing;

namespace Runnel.Window;

// Fetch, pull, push, clone, and what Git asks meanwhile.
internal sealed partial class MainWindow
{
    // One for each repository. It goes on while another one is open.
    private readonly Dictionary<string, Sync> _syncs = new(StringComparer.OrdinalIgnoreCase);
    // Where the remote was when a branch was rewritten here, by path and branch. As long as it still is there, a forced push loses nothing else.
    private readonly Dictionary<(string Path, string Branch), string> _rewritten = [];
    private readonly Queue<(string Text, TaskCompletionSource<string?> Answer)> _questions = [];
    private static readonly string[] Secrets = ["password", "passphrase", "PIN for"];
    private CancellationTokenSource? _listening;
    // What a question of Git lies over.
    private readonly Stack<Popup> _below = [];

    // MustFinish: closing Runnel would stop it halfway.
    private sealed class Sync(string name, bool mustFinish) : IDisposable
    {
        private readonly CancellationTokenSource _cancel = new();

        public string Name => name;

        public bool MustFinish => mustFinish;

        // Part of Pull all.
        public bool IsForAll { get; init; }

        public GitProgress Progress { get; set; } = new("Hang on…", null);

        public CancellationToken Token => _cancel.Token;

        public void Stop() => _cancel.Cancel();

        public void Dispose() => _cancel.Dispose();
    }

    private Branch? CurrentBranch => _branches?.Find(_changes.Status?.Branch);

    private HostPages? Pages => HostPages.For(_branches?.RemoteUrl);

    // For tests too: what the last button of the toolbar offers.
    public SyncStep? NextStep => _path != null && _branches is { } branches && _changes.Status is { } status
        ? SyncStep.For(status, branches, _rewritten.GetValueOrDefault((_path, status.Branch ?? string.Empty)), DateTimeOffset.Now, NewTags.Count, FailedAt)
        : null;

    private SyncButton? SyncButton
    {
        get
        {
            if (_problem != null || NextStep is not { } step)
            {
                return null;
            }

            if (_syncs.TryGetValue(_path!, out var sync))
            {
                return new SyncButton(Icons.Sync, sync.Name, sync.Progress.Text, 0, 0, null, HasMore: false, sync.Progress.Share ?? 0);
            }

            if (_writingIn == _path && _writeTitle != null)
            {
                return new SyncButton(Icons.Sync, _writeTitle, _writeProgress.Text, 0, 0, null, HasMore: false, _writeProgress.Share ?? 0);
            }

            Action? run = step.Action is { } action ? () => Run(action) : null;
            return new SyncButton(IconOf(step.Action), step.Title, step.Description, _changes.Status!.Ahead + NewTags.Count, _changes.Status.Behind, run, step.Others.Count > 0);
        }
    }

    // What to do when everything is committed.
    private Suggestion? NextSuggestion
    {
        get
        {
            if (NextStep is { Action: SyncAction.PublishRepository } && !_syncs.ContainsKey(_path!))
            {
                return new Suggestion("Publish your repository", null, string.Empty, "Ctrl+P", Icons.Publish, "Publish repository", AskToPublish)
                {
                    Text = "This repository is currently only available on your local machine. By publishing it you can share it, and collaborate with others.",
                    Where = "Always available in the toolbar for local repositories or ",
                };
            }

            if (_syncs.ContainsKey(_path!) || CurrentBranch is not { } branch || NextStep is not { Action: { } action } step || Stopped != null)
            {
                return null;
            }

            var (ahead, behind) = (_changes.Status!.Ahead, _changes.Status.Behind);
            var tags = NewTags.Count;
            var (what, waiting) = (ahead, tags) switch
            {
                (_, 0) => ("commits", Count(ahead, "local commit")),
                (0, _) => ("tags", Count(tags, "local tag")),
                _ => ("commits and tags", $"{Count(ahead, "local commit")} and {Count(tags, "tag")}"),
            };
            return action switch
            {
                SyncAction.PublishBranch => Next("Publish your branch", $"The current branch ({RichText.Name(branch.Name)}) hasn't been published to the remote yet. By publishing it you can share it, and collaborate with others.", "Ctrl+P", "Publish branch"),
                SyncAction.Push => Next($"Push {what} to the {branch.Remote} remote", $"You have {waiting} waiting to be pushed to the remote.", "Ctrl+P", step.Title),
                SyncAction.Pull => Next($"Pull {Count(behind, "commit")} from the {branch.Remote} remote", $"The current branch ({RichText.Name(branch.Name)}) has {(behind == 1 ? "a commit on the remote that does" : "commits on the remote that do")} not exist on your machine.", "Ctrl+Shift+P", step.Title),
                SyncAction.Fetch when OpenRequest is { } open => new Suggestion($"Create a {Pages!.RequestName} from your current branch", null, "Branch", "Ctrl+R", Icons.Merge, $"Create {Pages.RequestName}", open)
                {
                    Text = $"The current branch ({RichText.Name(branch.Name)}) is already published to {Pages.HostName}. Create a {Pages.RequestName} to propose and collaborate on your changes.",
                },
                _ => null,
            };

            Suggestion Next(string title, string text, string keys, string button) => new(title, null, string.Empty, keys, action == SyncAction.PublishBranch ? Icons.Branch : IconOf(action), button, () => Run(action))
            {
                Text = text,
                Where = action switch
                {
                    SyncAction.Pull => "Always available in the toolbar when there are remote changes or ",
                    SyncAction.Push => "Always available in the toolbar when there are local commits waiting to be pushed or ",
                    _ => "Always available in the toolbar or ",
                },
            };
        }
    }

    private static PointF[][] IconOf(SyncAction? action) => action switch
    {
        SyncAction.Fetch => Icons.Sync,
        SyncAction.Pull => Icons.ArrowDown,
        SyncAction.Push => Icons.ArrowUp,
        SyncAction.ForcePush => Icons.Forced,
        SyncAction.ResetAndPull => Icons.Reset,
        _ => Icons.Publish,
    };

    // For a menu: only when there is something to do it with.
    private Action? ForRemote(SyncAction action)
    {
        if (action == SyncAction.Push && NextStep is { Action: SyncAction.PublishRepository } && !_syncs.ContainsKey(_path!))
        {
            return AskToPublish;
        }

        var needsBranch = action != SyncAction.Fetch;
        var isPossible = _path != null && _problem == null && !_syncs.ContainsKey(_path) && _branches?.Remote != null && (!needsBranch || (CurrentBranch != null && Stopped == null));
        var hasUpstream = CurrentBranch is { } branch && _branches?.UpstreamOf(branch) != null;
        return isPossible && (hasUpstream || action != SyncAction.Pull) ? () => Run(action) : null;
    }

    private void Run(SyncAction action)
    {
        switch (action)
        {
            case SyncAction.PublishRepository:
                AskToPublish();
                break;
            case SyncAction.Fetch:
                Fetch();
                break;
            case SyncAction.Pull:
                Pull();
                break;
            case SyncAction.ForcePush:
                AskToForcePush();
                break;
            case SyncAction.ResetAndPull:
                AskToResetAndPull();
                break;
            default:
                Push();
                break;
        }
    }

    private void OpenSyncList()
    {
        if (_popup is SyncPopup)
        {
            ClosePopup();
            return;
        }

        if (NextStep is not { Others.Count: > 0 } step)
        {
            return;
        }

        var remote = _branches!.Remote!;
        var choices = step.Others.Select(o => new SyncChoice(IconOf(o), o switch
        {
            SyncAction.ForcePush => $"Force push {remote}",
            SyncAction.ResetAndPull => "Reset and pull",
            _ => $"{o} {remote}",
        }, o switch
        {
            SyncAction.Fetch => $"Fetch the latest changes from {remote}",
            SyncAction.Pull => $"Combine the commits on {remote} with yours",
            SyncAction.ResetAndPull => $"Discard your local commits and pull from {remote}",
            _ => $"Overwrite any changes on {remote} with your local changes",
        }, () => Run(o))
        { Warning = o == SyncAction.ResetAndPull ? "This will permanently discard your local commits on this branch." : null }).ToList();
        OpenPopup(() => new SyncPopup(_host, choices, canvas => new Rectangle(canvas.Scaled(ToolbarPlaces.Sync), Toolbar.Bottom(canvas), canvas.Scaled(ToolbarPlaces.Width), 0)));
    }

    private void Fetch(Action? then = null)
    {
        if (_branches?.Remote is { } remote)
        {
            StartSync($"Fetching {remote}", "Fetch failed", client => client.FetchAsync(remote), then);
        }
    }

    // Only the first half can be cancelled. The second one changes files, and stopping it halfway would leave a mess.
    private void Pull()
    {
        if (Stopped != null)
        {
            ShowConflicts();
        }
        else if (CurrentBranch is { Upstream: { } upstream } branch)
        {
            Fetch(() =>
            {
                LogBranch("pull");
                ChangeBranches($"Pulling {branch.Remote}", "Pull failed", writer => writer.PullAsync(branch.Name, upstream), outcome =>
                {
                    if (outcome == Outcome.UpToDate)
                    {
                        Tell($"*{branch.Name}* is up to date with *{upstream}*");
                    }
                });
            });
        }
    }

    private void Push(Action? then = null)
    {
        if (_branches is not { Remote: { } remote } branches || CurrentBranch is not { } branch)
        {
            return;
        }

        var isThere = branches.UpstreamOf(branch) != null;
        var (path, tags) = (_path!, NewTags);
        var request = new PushRequest(branch.Remote ?? remote, branch.Name, branch.RemoteName ?? branch.Name, IsNew: !isThere) { Tags = tags };
        StartSync(isThere ? $"Pushing to {request.Remote}" : "Publishing branch", "Push failed", async client =>
        {
            await client.PushAsync(request);
            // Also when another repository is open by then.
            Post(() => SaveTags(path, all => all.Except(tags)));
        }, then, isPush: true);
    }

    private void AskToForcePush()
    {
        if (CurrentBranch is not { } branch || _branches!.UpstreamOf(branch) is not { } upstream)
        {
            return;
        }

        var path = _path!;
        Confirm(Prompts.ForcePush, "Are you sure you want to force push?", [new RichLines($"A force push will rewrite history on {RichText.Name(upstream.Name)}. Any collaborators working on this branch will need to reset their own local branch to match the history of the remote.")], "I'm sure", () =>
        {
            _services.Log($"Before force push, {upstream.Name} of {path} was at {upstream.Tip}");
            StartSync($"Force pushing {upstream.Remote}", "Force push failed", client => client.PushAsync(new PushRequest(upstream.Remote!, branch.Name, upstream.RemoteName!, Expected: upstream.Tip)),
                () => _rewritten.Remove((path, branch.Name)), isPush: true);
        }, width: 600);
    }

    private void AskToPublish()
    {
        var address = new TextField("Address", string.Empty, "https://example.com/owner/name.git");
        Ask("Publish repository", [new TextLines("Create an empty repository where this one should go, for example on GitHub or GitLab, and enter its address."), address], "Publish repository", _ =>
        {
            var (to, branch) = (address.Value.Trim(), _changes.Status is { Head: not null } status ? status.Branch : null);
            ClosePopup();
            StartSync("Publishing repository", "Publish failed", async client =>
            {
                await client.AddAsync("origin", to);
                if (branch != null)
                {
                    await client.PushAsync(new PushRequest("origin", branch, branch, IsNew: true));
                }
            }, isPush: true);
        }).IsReady = () => address.Value.Trim().Length > 0;
    }

    // Beside the window, and beside a commit. Then is only run when it worked and its repository is still the open one.
    private void StartSync(string title, string problem, Func<RemoteClient, Task> work, Action? then = null, bool isPush = false)
    {
        if (_path is not { } path || _services.Git is not { } git || _syncs.ContainsKey(path))
        {
            return;
        }

        ListenForQuestions();
        var sync = new Sync(title, isPush);
        var before = _quiet.GetValueOrDefault(path) ?? Task.CompletedTask;
        _syncs[path] = sync;
        Redraw();
        var client = new RemoteClient(git, path, Report, sync.Token);
        _ = Task.Run(async () =>
        {
            Exception? error = null;
            try
            {
                await before.WaitAsync(sync.Token);
                await work(client);
            }
            catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                error = ex;
            }

            Post(() => Finish(error));
        });

        void Report(GitProgress progress) => Post(() =>
        {
            sync.Progress = progress;
            Redraw();
        });

        void Finish(Exception? error)
        {
            _ = _syncs.Remove(path);
            sync.Dispose();
            ForgetQuestions();
            var isHere = string.Equals(path, _path, StringComparison.OrdinalIgnoreCase);
            if (error is RejectedException && isHere)
            {
                Ask("Newer commits on remote", [new TextLines("Runnel is unable to push commits to this branch because there are commits on the remote that are not present on your local branch. Fetch these new commits before pushing in order to reconcile them with your local commits.")], "Fetch", _ =>
                {
                    ClosePopup();
                    Fetch();
                }, width: 600);
            }
            else if (error is not (null or OperationCanceledException))
            {
                Explain(isHere ? problem : $"{problem}: {Path.GetFileName(path)}", error, null);
            }
            else if (error == null && isHere)
            {
                then?.Invoke();
            }

            if (error == null)
            {
                _ = _tried.Remove(path);
            }

            if (isHere)
            {
                _worker?.Refresh();
            }

            Redraw();
        }
    }

    // The branch, or the repository when it is not on the remote.
    private Action? OpenBranchPage(Branch? branch) => Pages is { } pages && branch is { RemoteName: { } name } && (branch.IsRemote || _branches!.UpstreamOf(branch) != null) ? () => _services.OpenPage(pages.Branch(name)) : null;

    private Action? OpenRequest => Pages is { } pages && CurrentBranch is { } branch && branch.Name != _branches!.Default?.Name && Stopped == null ? () => ShowRequest(pages, branch) : null;

    private void ShowRequest(HostPages pages, Branch branch)
    {
        if (_branches!.UpstreamOf(branch) is not { } upstream)
        {
            Ask("Publish branch?", [new RichLines($"{RichText.Name(branch.Name)} has to be on the remote before there can be a {pages.RequestName} for it.")], "Publish branch", _ =>
            {
                ClosePopup();
                Push(() => _services.OpenPage(pages.NewRequest(branch.Name)));
            });
            return;
        }

        string? number = null;
        StartSync($"Looking for a {pages.RequestName}", string.Empty, async client =>
        {
            try
            {
                number = await client.FindRequestAsync(upstream.Remote!, upstream.Tip);
            }
            catch (GitException)
            {
                // The page for a new one says so too when there is one already.
            }
        }, () => _services.OpenPage(number == null ? pages.NewRequest(upstream.RemoteName!) : pages.Request(number)));
    }

    private void AskToClone()
    {
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(_path ?? string.Empty)) is { Length: > 0 } beside ? beside : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Git");
        var address = new TextField("Repository URL", string.Empty, "https://example.com/owner/name.git");
        var suggested = parent;
        var folder = new TextField("Local path", parent, "repository path", () =>
        {
            // The name of the repository stays behind whatever was chosen.
            parent = Shell.AskForFolder(Handle, "Clone into") ?? parent;
            return suggested = Suggestion();
        });
        Dialog? asking = null;
        var dialog = Ask("Clone a repository", [address, folder], "Clone", _ =>
        {
            var (from, to) = (address.Value.Trim(), Path.TrimEndingDirectorySeparator(PathIn(folder)));
            asking!.Wait();
            var isFree = false;
            // Before the dialog is gone, so that nothing has to be typed again.
            Do(() =>
            {
                isFree = !Directory.Exists(to) || !Directory.EnumerateFileSystemEntries(to).Any();
                return Task.CompletedTask;
            }, error =>
            {
                if (_popup == asking && isFree)
                {
                    Clone(from, to);
                }
                else if (_popup == asking)
                {
                    asking.Fail(error ?? "This folder contains files. Git can only clone to empty folders.");
                }
            });
        }, width: 500);
        asking = dialog;
        dialog.IsReady = () => _services.Git != null && address.Value.Trim().Length > 0 && Path.IsPathFullyQualified(PathIn(folder)) && Path.GetDirectoryName(PathIn(folder)) != null;
        dialog.Changed = () =>
        {
            if (folder.Value == suggested && Suggestion() is var next && next != suggested)
            {
                suggested = next;
                folder.Value = next;
            }
        };

        string Suggestion() => Path.Combine(parent, NewRepository.NameFor(NameIn(address.Value)));
    }

    private static string NameIn(string address)
    {
        var name = address.Trim().TrimEnd('/', '\\');
        name = name[(name.LastIndexOfAny(['/', '\\', ':']) + 1)..];
        return name.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    public void Clone(string address, string folder)
    {
        ListenForQuestions();
        var sync = new Sync("Clone", mustFinish: false);
        var dialog = Ask($"Cloning {Path.GetFileName(folder)}", [new RichLines(RichText.Name(folder)), new ProgressField(() => sync.Progress)], "Cancel", _ => ClosePopup());
        (dialog.HasCancel, dialog.IsWaiting) = (false, true);
        var isOver = false;
        dialog.Closed = () =>
        {
            if (!isOver)
            {
                sync.Stop();
            }
        };
        var git = _services.Git!;
        _ = Task.Run(async () =>
        {
            Exception? error = null;
            try
            {
                await RemoteClient.CloneAsync(git, address, folder, progress => Post(() =>
                {
                    sync.Progress = progress;
                    Redraw();
                }), sync.Token);
            }
            catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                error = ex;
            }

            Post(() =>
            {
                isOver = true;
                sync.Dispose();
                ForgetQuestions();
                if (_popup == dialog)
                {
                    ClosePopup();
                }

                if (error == null)
                {
                    Open(folder, Read(folder));
                }
                else if (error is not OperationCanceledException)
                {
                    Explain("Clone failed", error, null);
                }
            });
        });
    }

    // Not before something is done that may need an answer.
    private void ListenForQuestions()
    {
        if (_listening == null && _services.QuestionAddress is { } address)
        {
            _listening = new CancellationTokenSource();
            var cancel = _listening.Token;
            _ = Task.Run(() => Questions.ListenAsync(address, AskAsync, cancel), CancellationToken.None);
        }
    }

    private Task<string?> AskAsync(string question)
    {
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            _questions.Enqueue((question, answer));
            ShowQuestion();
        });
        return answer.Task;
    }

    // After a dialog the user is typing in, but over one that only waits.
    private void ShowQuestion()
    {
        if (_questions.Count == 0 || _popup is Dialog { IsWaiting: false })
        {
            return;
        }

        var (text, answer) = _questions.Dequeue();
        if (_popup is Dialog waiting)
        {
            _below.Push(waiting);
            _popup = null;
        }

        text = text.Trim().TrimEnd(':');
        var isYesOrNo = text.Contains("(yes/no", StringComparison.Ordinal);
        var isSecret = Secrets.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
        var typed = new TextField(isSecret ? "Password" : "Answer", string.Empty, isSecret: isSecret);
        var dialog = Ask("Git needs an answer", isYesOrNo ? [new TextLines(text)] : [new TextLines(text), typed], isYesOrNo ? "Yes" : "OK", pressed =>
        {
            _ = answer.TrySetResult(isYesOrNo ? "yes" : typed.Value);
            ClosePopup();
        }, width: 450);
        dialog.CancelText = isYesOrNo ? "No" : "Cancel";
        dialog.Closed = () => answer.TrySetResult(null);
        (_question, _questionOf) = (dialog, answer);
    }

    private Dialog? _question;
    private TaskCompletionSource<string?>? _questionOf;

    // When nothing is running any more, nobody waits for the answers.
    private void ForgetQuestions()
    {
        if (_syncs.Count > 0 || _popup is Dialog { IsWaiting: true } || _below.Any(p => p is Dialog))
        {
            return;
        }

        CloseQuestion();
    }

    private void CloseQuestion()
    {
        while (_questions.TryDequeue(out var question))
        {
            _ = question.Answer.TrySetResult(null);
        }

        if (_question != null && _popup == _question && _questionOf?.Task.IsCompleted == false)
        {
            ClosePopup();
        }
    }
}