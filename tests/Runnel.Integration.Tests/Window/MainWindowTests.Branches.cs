using Runnel.App;
using Runnel.Branches;
using Runnel.Conflicts;
using Runnel.Git;
using Runnel.Integration.Tests.Git;
using Runnel.Remotes;
using Runnel.Settings;
using Runnel.Tests.Shared;
using Runnel.Window;
using System.Net;
using System.Net.Sockets;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private Dialog Dialog => (Dialog)_window.Popup!;

    [Test]
    public void BranchList_DialogOpenedFromIt_LiesOverItAndGivesItBack()
    {
        using var repository = WithBranches();
        OpenBranches(repository);
        Shortcut('B', KeyControl);
        _ = PixelAt(Client(1, 1));
        var list = _window.Popup;

        Shortcut('R', KeyControl, KeyShift);
        _ = PixelAt(Client(1, 1));
        var dialog = _window.Popup;
        SendToField(((Dialog)dialog!).Edits.First(), KeyEscape);
        _ = PixelAt(Client(1, 1));

        Assert.That((dialog is Dialog, _window.Popup, ((BranchPopup)list!).Edit.HasFocus), Is.EqualTo((true, list, true)));
    }

    [Test]
    public void BranchList_BranchDeletedFromItsMenu_StaysOpenWithoutIt()
    {
        using var repository = WithBranches();
        OpenBranches(repository);
        Shortcut('B', KeyControl);
        var popup = (BranchPopup)_window.Popup!;
        popup.Edit.Text = "topic";
        _ = PixelAt(Client(1, 1));

        Post(KeyUp, KeyEnter);
        SendToField(popup.Edit, KeyMenu);
        PumpUntil(() => _window.Popup is Dialog);
        _ = PixelAt(Client(1, 1));
        AnswerDangerous();
        PumpUntil(() => popup.Picker.Selected == null);

        Assert.That(_window.Popup, Is.SameAs(popup));
    }

    [Test]
    public void BranchList_Tab_ReachesTheButtonsAndTypingReturns()
    {
        using var repository = WithBranches();
        OpenBranches(repository);
        Shortcut('B', KeyControl);
        var popup = (BranchPopup)_window.Popup!;
        _ = PixelAt(Client(1, 1));

        SendToField(popup.Edit, KeyTab);
        popup.Edit.Text = "topic";
        SendToField(popup.Edit, KeyDown);
        SendToField(popup.Edit, KeyTab);
        SendToField(popup.Edit, KeyEnter);

        Assert.That((_window.Popup as Dialog)?.Title, Is.EqualTo("Create a branch"));
    }

    [Test]
    public void BranchList_MenuKey_OpensTheMenuOfTheSelectedOne()
    {
        using var repository = WithBranches();
        OpenBranches(repository);
        Shortcut('B', KeyControl);
        var popup = (BranchPopup)_window.Popup!;
        popup.Edit.Text = "topic";
        _ = PixelAt(Client(1, 1));

        Post(KeyDown, KeyEnter);
        SendToField(popup.Edit, KeyMenu);
        PumpUntil(() => _window.Popup is Dialog);

        Assert.That(Dialog.Title, Does.Contain("branch"));
    }

    [Test]
    public void Toolbar_ByKeyboard_OpensItsLists()
    {
        using var repository = WithBranches();
        OpenBranches(repository);
        FocusLastStop();

        Press(KeyTab, KeyShift);
        Press(KeyEnter);

        Assert.That(_window.Popup, Is.TypeOf<BranchPopup>());
    }

    [Test]
    public void BranchList_FilterAndEnter_SwitchesToTheBranch()
    {
        using var repository = WithBranches();
        OpenBranches(repository);

        Choose("topic");

        Assert.That((_window.Popup, Current(repository)), Is.EqualTo(((Popup?)null, "topic")));
    }

    [Test]
    public void BranchList_NothingFound_CreatesABranchWithThatName()
    {
        using var repository = WithBranches();
        OpenBranches(repository);

        Shortcut('B', KeyControl);
        ((BranchPopup)_window.Popup!).Edit.Text = "brand new";
        _ = PixelAt(Client(1, 1));
        SendToField(((BranchPopup)_window.Popup).Edit, KeyEnter);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => Changes.Status!.Branch == "brand-new");

        Assert.That(repository.Git("rev-parse", "brand-new"), Is.EqualTo(repository.Git("rev-parse", "main")));
    }

    [Test]
    public void CreateBranch_FromTheDefaultBranch_LeavesTheOtherCommitsOut()
    {
        using var repository = WithBranches();
        _ = repository.Git("switch", "-q", "topic");
        OpenBranches(repository);

        Shortcut('N', KeyControl, KeyShift);
        ((TextField)Dialog.Fields[0]).Value = "other";
        Press(KeyEnter);
        PumpUntil(() => Changes.Status!.Branch == "other");

        Assert.That(repository.Git("rev-parse", "other"), Is.EqualTo(repository.Git("rev-parse", "main")));
    }

    [TestCase(false, "in progress\n", 0)]
    [TestCase(true, "topic\n", 1)]
    public void Switch_WithChangesAndAChoiceInTheOptions_AsksNothing(bool leaves, string expected, int stashes)
    {
        using var repository = WithBranches();
        repository.Write(leaves ? "a.txt" : "new.txt", "in progress\n");
        UseWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place, OnSwitch = leaves ? ChangesOnSwitch.Leave : ChangesOnSwitch.Bring });
        OpenBranches(repository);

        Choose("topic");

        var text = File.ReadAllText(Path.Combine(repository.Root, leaves ? "a.txt" : "new.txt"));
        Assert.That((_window.Popup, text, repository.Git("stash", "list").Split('\n', StringSplitOptions.RemoveEmptyEntries).Length), Is.EqualTo(((Popup?)null, expected, stashes)));
    }

    [Test]
    public void Switch_LeavingChanges_OffersThemWhenComingBack()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        OpenBranches(repository);

        Choose("topic", until: false);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => Changes.Status!.Branch == "topic");
        var there = File.ReadAllText(Path.Combine(repository.Root, "a.txt"));
        Choose("main");
        PumpUntil(() => Changes.OwnStashes.Count == 1);
        Shortcut('H', KeyControl);
        PumpUntil(() => Changes.Stashed.Changes != null);
        _ = PixelAt(Client(1, 1));
        _window.Restore(Changes.OpenedStash!, isKept: false);
        PumpUntil(() => Changes.Status!.Files.Count == 1 && Changes.OpenedStash == null);

        Assert.That((there, File.ReadAllText(Path.Combine(repository.Root, "a.txt"))), Is.EqualTo(("topic\n", "in progress\n")));
    }

    [Test]
    public void Switch_BringingChangesThatDoNotFit_AsksAndAbortGoesBack()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        OpenBranches(repository);

        Choose("topic", until: false);
        Press(KeyDown);
        Press(KeyEnter);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts with your changes" });
        _ = PixelAt(Client(1, 1));
        var branch = Current(repository);
        Dialog.Cancel!();
        _ = PixelAt(Client(1, 1));
        AnswerDangerous();
        PumpUntil(() => Changes.Status!.Branch == "main" && Changes.Status.Files.Count == 1);

        Assert.That((branch, File.ReadAllText(Path.Combine(repository.Root, "a.txt"))), Is.EqualTo(("topic", "in progress\n")));
    }

    [Test]
    public void Abort_FilesWereEditedMeanwhile_AsksBeforeTheyAreLost()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        repository.Write("new.txt", "new\n");
        OpenBranches(repository);
        Choose("topic", until: false);
        Press(KeyDown);
        Press(KeyEnter);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts with your changes" });
        repository.Write("new.txt", "much more\n");

        Dialog.Cancel!();
        AnswerDangerous();
        PumpUntil(() => _window.Popup is Dialog { Title: "Lose your latest changes?" });
        var (branch, text) = (Current(repository), File.ReadAllText(Path.Combine(repository.Root, "new.txt")));
        AnswerDangerous();
        PumpUntil(() => Changes.Status!.Branch == "main" && Changes.Status.Files.Count == 2);

        Assert.That((branch, text), Is.EqualTo(("topic", "much more\n")));
    }

    [Test]
    public void Toolbar_HasTheKeyboard_KeysOfTheListDoNothing()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        repository.Write("b.txt", "new\n");
        OpenBranches(repository);
        PumpUntil(() => Changes.Selected != null);
        var before = Changes.Selected!.Path;
        FocusLastStop();

        Press(KeyDelete);
        Press(KeyDown);
        Press(KeyEnd);

        Assert.That((_window.Popup, Changes.Selected!.Path), Is.EqualTo(((Popup?)null, before)));
    }

    [Test]
    public void Merge_WithConflicts_IsResolvedInItsWindow()
    {
        using var repository = WithBranches(diverge: true);
        OpenBranches(repository);

        ChooseToCombine('M', "topic");
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts before Merge" });
        _ = PixelAt(Client(1, 1));
        var isReady = Dialog.IsReady();
        _window.Resolve(new Conflict("a.txt", 1, IsManual: false, 'U', 'U'), Resolution.Theirs);
        _ = PixelAt(Client(1, 1));
        Press(KeyTab);
        Press(KeyEnter);
        PumpUntil(() => Changes.Status!.Files.Count == 0 && _window.Notice is { IsWarning: false });
        _ = PixelAt(Client(1, 1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isReady, Is.False);
            Assert.That((repository.Git("show", "HEAD:a.txt"), repository.Git("log", "-1", "--format=%P").Split(' ').Length), Is.EqualTo(("topic\n", 2)));
            Assert.That(_window.Notice!.Text, Is.EqualTo("Successfully merged *topic* into *main*"));
        }
    }

    [Test]
    public void ConflictWindow_ClosedAndCommitPressed_OpensAgainInsteadOfCommitting()
    {
        using var repository = WithConflict();
        var before = repository.Git("rev-parse", "HEAD");
        Open(repository, untilDiff: false);
        PumpUntil(() => _window.Popup is Dialog);
        Press(KeyEscape);
        var notice = _window.Notice;
        Panel.Summary.Text = "all of it";

        Press(KeyEnter, KeyControl);

        Assert.That((Dialog.Title, notice!.Text, repository.Git("rev-parse", "HEAD")), Is.EqualTo(("Resolve conflicts before Merge", "Resolve conflicts to continue merging into *main*.", before)));
    }

    [Test]
    public void ConflictWindow_ManyFiles_CanBeUsedByKeyboard()
    {
        using var repository = WithIdentity(0);
        var files = Enumerable.Range(0, 8).Select(i => $"file {i}.txt").ToList();
        files.ForEach(f => repository.Write(f, "base\n"));
        repository.Commit();
        _ = repository.Git("switch", "-q", "-c", "side");
        files.ForEach(f => repository.Write(f, "side\n"));
        repository.Commit();
        _ = repository.Git("switch", "-q", "main");
        files.ForEach(f => repository.Write(f, "main\n"));
        repository.Commit();
        _ = Assert.Throws<InvalidOperationException>(() => repository.Git("merge", "side"));
        Open(repository, untilDiff: false);
        PumpUntil(() => _window.Popup is Dialog);
        _window.Resolve(new Conflict("file 7.txt", 1, IsManual: false, 'U', 'U'), Resolution.Ours);
        var list = (ConflictList)Dialog.Fields[0];

        for (var i = 0; i < 9; i++)
        {
            Press(KeyDown);
            _ = PixelAt(Client(1, 1));
        }

        Press(KeySpace);
        _ = PixelAt(Client(1, 1));
        list.Scroll(-10);
        _ = PixelAt(Client(1, 1));
        files.ForEach(f => repository.Write(f, "both\n"));
        var wasReady = Dialog.IsReady();
        _ = SendMessageW(Handle, WmActivateApp, 1, 0);
        PumpUntil(() => Dialog.IsReady());

        Assert.That((wasReady, Dialog.Fields[0]), Is.EqualTo((false, list)));
    }

    [Test]
    public void AbortQuestion_Escape_GoesBackToTheConflicts()
    {
        using var repository = WithConflict();
        Open(repository, untilDiff: false);
        PumpUntil(() => _window.Popup is Dialog);

        Dialog.Cancel!();
        var question = Dialog.Title;
        Press(KeyEscape);

        Assert.That((question, Dialog.Title), Is.EqualTo(("Confirm abort merge", "Resolve conflicts before Merge")));
    }

    [Test]
    public void Rebase_WithChanges_StashesThemWhenAsked()
    {
        using var repository = WithBranches(isDifferentFile: true, diverge: true);
        repository.Write("b.txt", "in progress\n");
        OpenBranches(repository);

        ChooseToCombine('E', "topic");
        PumpUntil(() => _window.Popup is Dialog { Title: "Stash changes and continue?" });
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => _window.Notice != null);

        Assert.That((File.ReadAllText(Path.Combine(repository.Root, "b.txt")), repository.Git("rev-parse", "HEAD~1")), Is.EqualTo(("in progress\n", repository.Git("rev-parse", "topic"))));
    }

    [Test]
    public void Clone_FolderIsInUse_KeepsWhatWasTyped()
    {
        using var folder = new TempFolder();
        _ = folder.Write("mine.txt", [1]);
        Shortcut('O', KeyControl, KeyShift);
        var dialog = Dialog;
        ((TextField)dialog.Fields[0]).Value = "https://example.invalid/x.git";
        Pump();
        ((TextField)dialog.Fields[1]).Value = folder.Path;

        Press(KeyEnter);
        PumpUntil(() => dialog.Error != null);

        Assert.That((_window.Popup, ((TextField)dialog.Fields[0]).Value), Is.EqualTo((dialog, "https://example.invalid/x.git")));
    }

    [Test]
    public void Rebase_BranchThatWasPushed_OffersAForcedPush()
    {
        using var repository = WithBranches(isDifferentFile: true, diverge: true);
        var remote = repository.AddRemote();
        _ = repository.Git("push", "-q", "-u", "origin", "topic", "main");
        _ = repository.Git("switch", "-q", "topic");
        OpenBranches(repository);

        ChooseToCombine('E', "main");
        PumpUntil(() => _window.NextStep?.Action == SyncAction.ForcePush && _window.Popup == null);
        _ = PixelAt(Client(1, 1));
        ClickAt(920, 50);
        var others = ((SyncPopup)_window.Popup!).Choices.Select(c => c.Title).ToList();
        _ = PixelAt(Client(1, 1));
        Press(KeyEscape);
        Shortcut('P', KeyControl);
        _ = PixelAt(Client(1, 1));
        AnswerDangerous();
        PumpUntil(() => _window.NextStep?.Action == SyncAction.Fetch);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(others, Is.EqualTo(["Fetch origin", "Pull origin", "Reset and pull"]));
            Assert.That(repository.Git("-C", remote, "rev-parse", "topic"), Is.EqualTo(repository.Git("rev-parse", "topic")));
        }
    }

    [Test]
    public void DeleteBranch_CurrentOneWithCommitsOfItsOwn_WarnsAndGoesToTheDefault()
    {
        using var repository = WithBranches();
        _ = repository.Git("switch", "-q", "topic");
        OpenBranches(repository);

        Shortcut('D', KeyControl, KeyShift);
        PumpUntil(() => _window.Popup is Dialog);
        _ = PixelAt(Client(1, 1));
        var fields = Dialog.Fields.Count;
        AnswerDangerous();
        PumpUntil(() => Changes.Status!.Branch == "main");
        PumpUntil(() => !repository.Git("branch").Contains("topic", StringComparison.Ordinal));

        Assert.That(fields, Is.EqualTo(3));
    }

    [Test]
    public void RenameBranch_AlsoOnTheRemote_HasTheNewNameInBothPlaces()
    {
        using var repository = WithBranches();
        var remote = repository.AddRemote();
        _ = repository.Git("push", "-q", "-u", "origin", "topic");
        _ = repository.Git("switch", "-q", "topic");
        OpenBranches(repository);

        Shortcut('R', KeyControl, KeyShift);
        ((TextField)Dialog.Fields[0]).Value = "better name";
        _ = PixelAt(Client(1, 1));
        SendToField(Dialog.Edit!, KeyTab);
        Press(KeySpace);
        Press(KeyEnter);
        PumpUntil(() => repository.Git("-C", remote, "branch").Trim() == "better-name");

        PumpUntil(() => Changes.Status!.Upstream == "origin/better-name");
        Assert.That(Current(repository), Is.EqualTo("better-name"));
    }

    [Test]
    public void PublishPushAndPull_WithTheShortcuts_BringBothSidesTogether()
    {
        using var repository = WithBranches();
        _ = repository.AddRemote();
        OpenBranches(repository);

        Shortcut('P', KeyControl);
        PumpUntil(() => _window.NextStep?.Action == SyncAction.Fetch);
        repository.CommitOnRemote("main", "theirs.txt", "x");
        repository.Write("mine.txt", "x");
        repository.Commit();
        _ = SendMessageW(Handle, WmActivateApp, 1, 0);
        PumpUntil(() => _window.NextStep?.Action == SyncAction.Push);
        _ = PixelAt(Client(1, 1));
        Shortcut('P', KeyControl);
        PumpUntil(() => _window.Popup is Dialog { Title: "Newer commits on remote" });
        Press(KeyEnter);
        PumpUntil(() => _window.NextStep?.Action == SyncAction.Pull);
        Shortcut('P', KeyControl, KeyShift);
        PumpUntil(() => _window.NextStep?.Action == SyncAction.Push);

        Assert.That(File.Exists(Path.Combine(repository.Root, "theirs.txt")), Is.True);
    }

    [Test]
    public void PublishRepository_AddressGiven_PushesTheBranchThere()
    {
        using var repository = WithBranches();
        using var folder = new TempFolder();
        _ = repository.Git("init", "-q", "--bare", folder.Path);
        OpenBranches(repository);
        var before = _window.NextStep!.Action;

        ClickAt(790, 50);
        ((TextField)Dialog.Fields[1]).Value = folder.Path;
        Press(KeyEnter);
        PumpUntil(() => _window.NextStep?.Action == SyncAction.Fetch);
        Unlock(folder.Path);

        Assert.That(before, Is.EqualTo(SyncAction.PublishRepository));
    }

    [Test]
    public void Fetch_HostDoesNotAnswer_CanBeCancelled()
    {
        using var repository = WithBranches();
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        _ = repository.Git("remote", "add", "origin", $"http://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/x.git");
        OpenBranches(repository);

        Shortcut('T', KeyControl, KeyShift);
        _ = PixelAt(Client(1, 1));
        var isCommitPossible = !Changes.IsBusy;
        PumpUntil(silent.Pending);
        ClickAt(920, 50);
        ClickAt(790, 50);
        PumpUntil(() => _window.Popup == null);

        Assert.That((isCommitPossible, _window.Popup), Is.EqualTo((true, (Popup?)null)));
    }

    [Test]
    public void Clone_FromTheDialog_OpensTheRepository()
    {
        using var repository = WithBranches();
        using var folder = new TempFolder();
        Shortcut('O', KeyControl, KeyShift);
        ((TextField)Dialog.Fields[0]).Value = repository.Root;
        Pump();
        var suggested = ((TextField)Dialog.Fields[1]).Value;
        ((TextField)Dialog.Fields[1]).Value = Path.Combine(folder.Path, "copy");

        Press(KeyEnter);
        _ = PixelAt(Client(1, 1));
        PumpUntil(() => Changes.Status != null);
        PumpUntil(() => _window.NextStep != null);
        Unlock(folder.Path);

        Assert.That((Path.GetFileName(suggested), _book.All.Single().Path, _window.NextStep!.Title), Is.EqualTo(("repo", Path.Combine(folder.Path, "copy"), "Fetch origin")));
    }

    [Test]
    public void Question_WhileCloning_LiesOverItAndGoesBack()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        using var folder = new TempFolder();
        var address = $"runnel-test-{Guid.NewGuid():N}";
        using var window = new MainWindow(new Runnel.Settings.AppSettings { FetchMinutes = 0, Window = Place }, new WindowServices(_ => { }, _book, new GitRunner(GitExecutable.Find()!)) { QuestionAddress = address });
        window.Show();
        window.Clone($"http://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/x.git", Path.Combine(folder.Path, "copy"));
        var cloning = window.Popup;

        var secret = Task.Run(() => Questions.Pass(address, "Password for 'https://me@example.com': "));
        PumpUntil(() => window.Popup is Dialog { Title: "Git needs an answer" });
        ((TextField)((Dialog)window.Popup!).Fields[1]).Value = "x";
        Send(window, KeyEnter, 0);
        PumpUntil(() => secret.IsCompleted);
        var isBack = window.Popup == cloning;
        var trust = Task.Run(() => Questions.Pass(address, "Are you sure you want to continue connecting (yes/no/[fingerprint])? "));
        PumpUntil(() => window.Popup is Dialog { Title: "Git needs an answer" });
        Send(window, KeyEscape, 0);
        PumpUntil(() => trust.IsCompleted);
        Send(window, KeyEscape, 0);

        Assert.That((secret.Result, isBack, trust.Result, window.Popup), Is.EqualTo((0, true, 1, (Popup?)null)));
        PumpUntil(() => !Directory.Exists(Path.Combine(folder.Path, "copy")));
    }

    [Test]
    public void Request_BranchThatHasOne_OpensItsPage()
    {
        using var repository = WithBranches();
        var remote = repository.AddRemote();
        _ = repository.Git("push", "-q", "-u", "origin", "topic");
        _ = repository.Git("-C", remote, "update-ref", "refs/merge-requests/42/head", "topic");
        _ = repository.Git("switch", "-q", "topic");
        _ = repository.Git("config", $"url.{remote.Replace('\\', '/')}.insteadOf", "https://gitlab.example.com/me/it.git");
        _ = repository.Git("remote", "set-url", "origin", "https://gitlab.example.com/me/it.git");
        var pages = new List<string>();
        using var window = new MainWindow(new Runnel.Settings.AppSettings { FetchMinutes = 0, Window = Place }, new WindowServices(_ => { }, _book, new GitRunner(GitExecutable.Find()!)) { OpenPage = pages.Add });
        window.Show();
        window.Open(repository.Root, Started(repository));
        PumpUntil(() => window.NextStep != null);

        HoldAll([KeyControl], () => _ = SendMessageW(HandleOf(window), WmKeyDown, 'R', 0));
        PumpUntil(() => pages.Count == 1);
        HoldAll([KeyControl, (int)KeyAlt], () => _ = SendMessageW(HandleOf(window), WmKeyDown, 'B', 0));

        Assert.That(pages, Is.EqualTo(["https://gitlab.example.com/me/it/-/merge_requests/42", "https://gitlab.example.com/me/it/-/tree/topic"]));
    }

    [Test]
    public void Commit_DetachedHead_SuggestsABranchFirst()
    {
        using var repository = WithBranches();
        _ = repository.Git("config", "user.name", "Test");
        _ = repository.Git("config", "user.email", "test@example.com");
        _ = repository.Git("switch", "-q", "--detach");
        repository.Write("a.txt", "loose\n");
        OpenBranches(repository);
        Panel.Summary.Text = "loose";

        Press(KeyEnter, KeyControl);
        _ = PixelAt(Client(1, 1));
        Press(KeyDown);
        Press(KeyEnter);
        PumpUntil(() => Changes.Status!.Files.Count == 0);
        Choose("main", until: false);
        PumpUntil(() => _window.Popup is Dialog { Title: "Leave commits behind?" });
        _ = PixelAt(Client(1, 1));
        AnswerDangerous();

        PumpUntil(() => Changes.Status!.Branch == "main");
    }

    // Backwards from the list: that is the last button of the toolbar.
    private void FocusLastStop()
    {
        _ = PixelAt(Client(1, 1));
        Press(KeyTab, KeyShift);
        _ = PixelAt(Client(1, 1));
    }

    private void Choose(string branch, bool until = true)
    {
        Shortcut('B', KeyControl);
        var popup = (BranchPopup)_window.Popup!;
        popup.Edit.Text = branch;
        _ = PixelAt(Client(1, 1));
        SendToField(popup.Edit, KeyEnter);
        if (until)
        {
            PumpUntil(() => Changes.Status!.Branch == branch);
        }
    }

    private void ChooseToCombine(char key, string branch)
    {
        Shortcut(key, KeyControl, KeyShift);
        _ = PixelAt(Client(1, 1));
        ((BranchField)Dialog.Fields[0]).Picker.Select(branch);
        PumpUntil(() => Dialog.IsReady());
        _ = PixelAt(Client(1, 1));
        SendToField(Dialog.Edit!, KeyEnter);
    }

    // Its first button is Cancel, so that Enter does no harm.
    private void AnswerDangerous()
    {
        Press(KeyEnd);
        for (var i = 0; i < 4 && _window.Popup is Dialog dialog; i++)
        {
            Press(KeyTab);
            _ = PixelAt(Client(1, 1));
            if (dialog.IsAnswerFocused)
            {
                Press(KeyEnter);
                return;
            }
        }
    }

    private void OpenBranches(TestRepository repository)
    {
        Open(repository, untilDiff: false);
        PumpUntil(() => _window.NextStep != null && Changes.Last != null);
        _ = PixelAt(Client(1, 1));
    }

    private static TestRepository WithBranches(bool diverge = false, bool isDifferentFile = false)
    {
        var repository = WithIdentity(0);
        repository.Write("a.txt", "main\n");
        repository.Commit();
        _ = repository.Git("switch", "-q", "-c", "topic");
        repository.Write("a.txt", "topic\n");
        repository.Commit();
        _ = repository.Git("switch", "-q", "main");
        if (diverge)
        {
            repository.Write(isDifferentFile ? "b.txt" : "a.txt", "changed\n");
            repository.Commit();
        }

        return repository;
    }

    private static string Current(TestRepository repository) => repository.Git("branch", "--show-current").Trim();

    private static void Unlock(string folder)
    {
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }
    }

    private void Shortcut(char key, params int[] held) => HoldAll(held, () => Press(key));

    private static void HoldAll(int[] keys, Action action)
    {
        var (state, real) = (new byte[256], Keyboard.IsDown);
        Array.ForEach(keys, k => state[k] = 0x80);
        // For the text fields of Windows.
        _ = SetKeyboardState(state);
        Keyboard.IsDown = keys.Contains;
        try
        {
            action();
        }
        finally
        {
            _ = SetKeyboardState(new byte[256]);
            Keyboard.IsDown = real;
        }
    }
}