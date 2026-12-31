using Runnel.Branches;
using Runnel.Git;
using Runnel.History;
using Runnel.Integration.Tests.Git;
using Runnel.Remotes;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Window;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private const nint KeyMenu = 0x5D;
    private const float FirstCommit = 28 + 50 + 29 + 38;

    [Test]
    public void Reorder_DraggedBelowAnother_CanBeUndone()
    {
        using var repository = WithOwnFiles(4);
        OpenHistory(repository);
        var before = Subjects(repository);

        DragCommit(FirstCommit + 25, 100, FirstCommit + 100);
        PumpUntil(() => _window.Notice != null);
        var moved = Subjects(repository);
        _window.Notice!.Link!.Value.Click();
        PumpUntil(() => _window.Notice?.Text == "Reorder of 1 commit undone.");

        Assert.That((moved, Subjects(repository)), Is.EqualTo(("c2 c3 c1 c0", before)));
    }

    [Test]
    public void Reorder_WithTheKeyboard_MovesWhenEnterIsPressed()
    {
        using var repository = WithOwnFiles(3);
        OpenHistory(repository);

        History.StartMoving(History.Selected);
        Press(KeyDown);
        Press(KeyDown);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => _window.Notice != null);

        Assert.That(Subjects(repository), Is.EqualTo("c1 c2 c0"));
    }

    [Test]
    public void Reorder_EscapeWhileDragging_DoesNothing()
    {
        using var repository = WithOwnFiles(3);
        OpenHistory(repository);

        _ = SendMessageW(Handle, WmLeftDown, 1, Packed(100, FirstCommit + 25));
        _ = SendMessageW(Handle, WmMouseMove, 1, Packed(100, FirstCommit + 100));
        _ = PixelAt(Client(1, 1));
        var isDragging = History.IsDragging;
        Press(KeyEscape);
        _ = SendMessageW(Handle, WmLeftUp, 0, Packed(100, FirstCommit + 100));
        Pump();

        Assert.That((isDragging, History.IsDragging, Subjects(repository)), Is.EqualTo((true, false, "c2 c1 c0")));
    }

    [Test]
    public void Squash_DraggedOntoAnother_AsksForTheMessage()
    {
        using var repository = WithOwnFiles(4);
        OpenHistory(repository);

        DragCommit(FirstCommit + 25, 100, FirstCommit + 125);
        PumpUntil(() => _window.Popup is Dialog { Title: "Squash 2 commits" });
        _ = PixelAt(Client(1, 1));
        var (summary, description) = (((TextField)Dialog.Fields[0]).Value, ((TextArea)Dialog.Fields[1]).Value);
        ((TextField)Dialog.Fields[0]).Value = "both";
        SendToField(Dialog.Edit!, KeyEnter);
        PumpUntil(() => _window.Notice != null);

        Assert.That((summary, description, Subjects(repository), _window.Notice!.Text), Is.EqualTo(("c1", "c3", "c2 both c0", "Successfully squashed 2 commits")));
    }

    [Test]
    public void Squash_PushedCommits_AskFirstAndOfferAForcePush()
    {
        using var repository = WithOwnFiles(3);
        _ = repository.AddRemote();
        _ = repository.Git("push", "-q", "-u", "origin", "main");
        OpenHistory(repository);

        _window.AskToSquash([History.Commits[0]], History.Commits[1]);
        PumpUntil(() => _window.Popup is Dialog);
        SendToField(Dialog.Edit!, KeyEnter);
        PumpUntil(() => _window.Popup is Dialog { Title: "Squash will require force push" });
        AnswerDangerous();
        PumpUntil(() => _window.NextStep?.Action == SyncAction.ForcePush);

        Assert.That(Subjects(repository), Is.EqualTo("c1 c0"));
    }

    [Test]
    public void Squash_MergeInBetween_SaysWhyNot()
    {
        using var repository = WithBranches(diverge: true, isDifferentFile: true);
        _ = repository.Git("merge", "-q", "topic");
        OpenHistory(repository);

        _window.AskToSquash([History.Commits[0]], History.Commits[1]);

        Assert.That(Dialog.Title, Is.EqualTo("Unable to squash"));
    }

    [Test]
    public void Reorder_ConflictAborted_IsAsBefore()
    {
        using var repository = WithCommits(3);
        OpenHistory(repository);
        var before = repository.Git("rev-parse", "HEAD");

        _window.MoveCommits([History.Commits[0]], 2);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts before Reorder" });
        _ = PixelAt(Client(1, 1));
        Dialog.Cancel!();
        AnswerDangerous();
        PumpUntil(() => Changes.Status!.Branch == "main");

        Assert.That((repository.Git("rev-parse", "HEAD"), _window.Popup), Is.EqualTo((before, (Popup?)null)));
    }

    [Test]
    public void CherryPick_ConflictResolved_IsFinishedAndCanBeUndone()
    {
        using var repository = WithCommits(3);
        _ = repository.Git("branch", "other", "HEAD~2");
        OpenHistory(repository);

        _window.AskToCherryPick([History.Commits[0]]);
        _ = PixelAt(Client(1, 1));
        var isReady = Dialog.IsReady();
        ((BranchField)Dialog.Fields[0]).Picker.Select("other");
        SendToField(Dialog.Edit!, KeyEnter);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts before Cherry-pick" });
        _window.Resolve(new Conflict("f.txt", 1, IsManual: false, 'U', 'U'), Resolution.Theirs);
        AnswerDangerous();
        PumpUntil(() => _window.Notice is { IsWarning: false });
        var (text, subjects) = (_window.Notice!.Text, Subjects(repository));
        _window.Notice.Link!.Value.Click();
        PumpUntil(() => Changes.Status!.Branch == "main");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isReady, Is.False);
            Assert.That((text, subjects), Is.EqualTo(("Successfully copied 1 commit to *other*", "change 2 change 0")));
            Assert.That(repository.Git("log", "--format=%s", "other").Trim(), Is.EqualTo("change 0"));
        }
    }

    [Test]
    public void CherryPick_ConflictAborted_GoesBackToTheBranch()
    {
        using var repository = WithCommits(3);
        _ = repository.Git("branch", "other", "HEAD~2");
        OpenHistory(repository);

        _window.AskToCherryPick([History.Commits[0]]);
        ((BranchField)Dialog.Fields[0]).Picker.Select("other");
        SendToField(Dialog.Edit!, KeyEnter);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts before Cherry-pick" });
        Dialog.Cancel!();
        AnswerDangerous();
        PumpUntil(() => Changes.Status!.Branch == "main");

        Assert.That(repository.Git("log", "--format=%s", "other").Trim(), Is.EqualTo("change 0"));
    }

    [Test]
    public void CherryPick_DroppedOnABranchInTheList_CopiesThem()
    {
        using var repository = WithOwnFiles(3);
        _ = repository.Git("branch", "other", "HEAD~2");
        OpenHistory(repository);

        _ = SendMessageW(Handle, WmLeftDown, 1, Packed(100, FirstCommit + 25));
        _ = SendMessageW(Handle, WmMouseMove, 1, Packed(580, 50));
        _ = PixelAt(Client(1, 1));
        var rows = ((BranchPopup)_window.Popup!).Picker.Rows.Select(r => r.Title).ToList();
        var row = Packed(580, 28 + 50 + 35 + (rows.IndexOf("other") * 30) + 15);
        _ = SendMessageW(Handle, WmMouseMove, 1, row);
        _ = PixelAt(Client(1, 1));
        _ = SendMessageW(Handle, WmLeftUp, 0, row);
        PumpUntil(() => _window.Notice != null);

        Assert.That((Current(repository), Subjects(repository)), Is.EqualTo(("other", "c2 c0")));
    }

    [Test]
    public void CherryPick_ToNewBranch_StartsAtTheDefaultBranch()
    {
        using var repository = WithOwnFiles(2);
        _ = repository.Git("switch", "-q", "-c", "topic");
        repository.Write("t.txt", "t");
        repository.Commit();
        OpenHistory(repository);

        _window.AskToCherryPick([History.Commits[0]]);
        Dialog.Cancel!();
        ((TextField)Dialog.Fields[0]).Value = "brand new";
        SendToField(Dialog.Edit!, KeyEnter);
        PumpUntil(() => _window.Notice != null);

        Assert.That((Current(repository), Subjects(repository)), Is.EqualTo(("brand-new", "x c1 c0")));
    }

    [Test]
    public void Revert_WithChanges_StashesThemWhenAsked()
    {
        using var repository = WithOwnFiles(3);
        repository.Write("c0.txt", "in progress");
        OpenHistory(repository);

        _window.Revert([History.Commits[0]]);
        Press(KeyEnter);
        PumpUntil(() => _window.Notice != null);

        Assert.That((File.Exists(Path.Combine(repository.Root, "c2.txt")), File.ReadAllText(Path.Combine(repository.Root, "c0.txt")), repository.Git("stash", "list")), Is.EqualTo((false, "in progress", string.Empty)));
    }

    [Test]
    public void Reset_PushedCommit_AsksAndOffersAForcePush()
    {
        using var repository = WithOwnFiles(3);
        _ = repository.AddRemote();
        _ = repository.Git("push", "-q", "-u", "origin", "main");
        OpenHistory(repository);

        _window.AskToReset(History.Commits[1]);
        var title = Dialog.Title;
        AnswerDangerous();
        PumpUntil(() => _window.NextStep?.Action == SyncAction.ForcePush && Changes.Status!.Files.Count == 1);

        Assert.That((title, Subjects(repository), _window.History), Is.EqualTo(("Reset will require force push", "c1 c0", (HistoryView?)null)));
    }

    [Test]
    public void ResetAndPull_AfterTheRemoteWasRewritten_IsTheSameAsIt()
    {
        using var repository = WithOwnFiles(2);
        _ = repository.AddRemote();
        _ = repository.Git("push", "-q", "-u", "origin", "main");
        repository.CommitOnRemote("main", "r.txt", "r");
        repository.Write("mine.txt", "x");
        repository.Commit();
        _ = repository.Git("fetch", "-q");
        OpenBranches(repository);
        PumpUntil(() => _window.NextStep?.Others.Contains(SyncAction.ResetAndPull) == true);

        ClickAt(250 + (2 * 230) + 210, 50);
        ((SyncPopup)_window.Popup!).Choices.Single(c => c.Title == "Reset and pull").Run();
        AnswerDangerous();
        PumpUntil(() => _window.Notice != null);

        Assert.That(repository.Git("rev-parse", "HEAD"), Is.EqualTo(repository.Git("rev-parse", "origin/main")));
    }

    [Test]
    public void CherryPick_AnotherRepositoryWasOpenInBetween_AbortStillGoesBack()
    {
        using var repository = WithCommits(3);
        using var other = WithBranches();
        _ = repository.Git("branch", "other", "HEAD~2");
        repository.Write("f.txt", "in progress");
        OpenHistory(repository);
        _window.AskToCherryPick([History.Commits[0]]);
        ((BranchField)Dialog.Fields[0]).Picker.Select("other");
        SendToField(Dialog.Edit!, KeyEnter);
        PumpUntil(() => _window.Popup is Dialog { Title: "Stash changes and continue?" });
        Press(KeyEnter);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts before Cherry-pick" });

        _window.OpenFolder(other.Root);
        PumpUntil(() => _window.NextStep != null);
        _window.OpenFolder(repository.Root);
        PumpUntil(() => _window.Notice != null);
        _window.Notice!.Link!.Value.Click();
        Dialog.Cancel!();
        AnswerDangerous();
        PumpUntil(() => Changes.Status!.Branch == "main" && Changes.Status.Files.Count == 1);

        Assert.That((File.ReadAllText(Path.Combine(repository.Root, "f.txt")), repository.Git("stash", "list")), Is.EqualTo(("in progress", string.Empty)));
    }

    [Test]
    public void CherryPick_RestartedInBetween_AbortStillGoesBack()
    {
        using var repository = WithCommits(3);
        _ = repository.Git("branch", "other", "HEAD~2");
        repository.Write("f.txt", "in progress");
        OpenHistory(repository);
        _window.AskToCherryPick([History.Commits[0]]);
        ((BranchField)Dialog.Fields[0]).Picker.Select("other");
        SendToField(Dialog.Edit!, KeyEnter);
        PumpUntil(() => _window.Popup is Dialog { Title: "Stash changes and continue?" });
        Press(KeyEnter);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts before Cherry-pick" });

        _book = new RepositoryBook(RepositoryBook.Deserialize(RepositoryBook.Serialize(_book.All)), _ => { });
        UseWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place });
        _window.OpenFolder(repository.Root);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts before Cherry-pick" });
        Dialog.Cancel!();
        AnswerDangerous();
        PumpUntil(() => Changes.Status is { Branch: "main", Files.Count: 1 } && !_window.IsWriting);

        Assert.That((File.ReadAllText(Path.Combine(repository.Root, "f.txt")), repository.Git("stash", "list"), _book.All.Single().Halfway), Is.EqualTo(("in progress", string.Empty, (Halfway?)null)));
    }

    [Test]
    public void Conflicts_EnterOnUndo_TakesTheChoiceBack()
    {
        using var repository = WithCommits(3);
        OpenHistory(repository);
        _window.MoveCommits([History.Commits[0]], 2);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts before Reorder" });
        _window.Resolve(new Conflict("f.txt", 1, IsManual: false, 'U', 'U'), Resolution.Theirs);
        var wasReady = Dialog.IsReady();

        Press(KeyEnter);

        Assert.That((wasReady, Dialog.IsReady(), _window.IsWriting), Is.EqualTo((true, false, false)));
    }

    [Test]
    public void Reorder_Conflict_NamesTheSidesAsTheyAreMeant()
    {
        using var repository = WithCommits(3);
        OpenHistory(repository);

        _window.MoveCommits([History.Commits[0]], 2);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts before Reorder" });

        Assert.That(((Runnel.Conflicts.ConflictList)Dialog.Fields[0]).State.Operation, Is.EqualTo(new Operation(OperationKind.Rebase, "main", "reorder commit")));
    }

    [Test]
    public void MenuKey_InTheHistory_OpensTheMenuOfTheCommit()
    {
        using var repository = WithOwnFiles(3);
        OpenHistory(repository);

        Press(KeyDown);
        _ = PixelAt(Client(1, 1));
        Post(KeyDown, KeyDown, KeyEnter);
        Press(KeyMenu);
        PumpUntil(() => _window.Popup is Dialog || History.Moved.Count > 0 || Changes.Status!.Files.Count > 0);

        Assert.That((History.Moved.Count, History.Moved[0].Summary), Is.EqualTo((1, "c1")));
    }

    [Test]
    public void Tab_InTheHistory_ReachesTheNotice()
    {
        using var repository = WithOwnFiles(3);
        OpenHistory(repository);
        var before = Subjects(repository);
        _window.MoveCommits([History.Commits[0]], 2);
        PumpUntil(() => _window.Notice != null);
        _ = PixelAt(Client(1, 1));

        Press(KeyTab);
        SendToField(History.Search!, KeyTab);
        Press(KeyEnter);
        PumpUntil(() => _window.Notice?.Text == "Reorder of 1 commit undone.");

        Assert.That(Subjects(repository), Is.EqualTo(before));
    }

    [Test]
    public void CherryPick_AnotherRepositoryOpenedWhileItRuns_AbortStillGoesBack()
    {
        using var repository = WithCommits(3);
        using var other = WithBranches();
        _ = repository.Git("branch", "other", "HEAD~2");
        repository.Write(".git/hooks/post-checkout", "#!/bin/sh\nsleep 2\n");
        OpenHistory(repository);
        _window.AskToCherryPick([History.Commits[0]]);
        ((BranchField)Dialog.Fields[0]).Picker.Select("other");
        SendToField(Dialog.Edit!, KeyEnter);

        _window.OpenFolder(other.Root);
        PumpUntil(() => File.Exists(Path.Combine(repository.Root, ".git", "CHERRY_PICK_HEAD")) && !File.Exists(Path.Combine(repository.Root, ".git", "index.lock")) && !_window.IsWriting);
        _window.OpenFolder(repository.Root);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts before Cherry-pick" });
        Dialog.Cancel!();
        AnswerDangerous();
        PumpUntil(() => Changes.Status!.Branch == "main");

        Assert.That(_window.Popup, Is.Null);
    }

    [Test]
    public void Drag_OverTheListAndTheBranches_SaysWhatLettingGoDoes()
    {
        using var repository = WithOwnFiles(4);
        OpenHistory(repository);
        _ = SendMessageW(Handle, WmLeftDown, 1, Packed(100, FirstCommit + 25));

        var hints = new List<string?>();
        foreach (var y in new[] { 125, 150, 25 })
        {
            _ = SendMessageW(Handle, WmMouseMove, 1, Packed(100, FirstCommit + y));
            hints.Add(History.DragHint);
        }

        _ = SendMessageW(Handle, WmMouseMove, 1, Packed(580, 50));
        _ = SendMessageW(Handle, WmMouseMove, 1, Packed(580, 28 + 50 + 20));
        _ = PixelAt(Client(1, 1));
        var popup = (BranchPopup)_window.Popup!;
        var target = popup.Target;
        Press(KeyEscape);

        Assert.That((string.Join(',', hints), target, _window.Popup, History.IsDragging), Is.EqualTo(("Squash 2 commits,Move commit here,", "a new branch", (Popup?)null, false)));
    }

    [Test]
    public void Drag_RestsAtTheBottom_GoesOnScrolling()
    {
        using var repository = WithCommits(60);
        OpenHistory(repository);
        _ = PixelAt(Client(1, 1));
        var bottom = Enumerable.Range(0, 2000).Last(y => History.IsOverList(Client(100, y)));
        var before = History.Rows.Y;

        PumpUntil(() =>
        {
            // Another program that comes to the front ends it.
            if (!History.IsDragging)
            {
                _ = SendMessageW(Handle, WmLeftDown, 1, Packed(100, FirstCommit + 25));
                _ = SendMessageW(Handle, WmMouseMove, 1, Packed(100, bottom - 10));
            }

            return History.Rows.Y > before + 100;
        });
        Press(KeyEscape);

        Assert.That(History.IsDragging, Is.False);
    }

    private void DragCommit(float from, float x, float to)
    {
        _ = SendMessageW(Handle, WmLeftDown, 1, Packed(x, from));
        _ = SendMessageW(Handle, WmMouseMove, 1, Packed(x, (from + to) / 2));
        _ = SendMessageW(Handle, WmMouseMove, 1, Packed(x, to));
        _ = PixelAt(Client(1, 1));
        _ = SendMessageW(Handle, WmLeftUp, 0, Packed(x, to));
    }

    private nint Packed(float x, float y)
    {
        var at = Client(x, y);
        return (at.Y << 16) | at.X;
    }

    private static string Subjects(TestRepository repository) => repository.Git("log", "--format=%s").Trim().Replace('\n', ' ');

    private static TestRepository WithOwnFiles(int count)
    {
        var repository = WithIdentity(0);
        for (var i = 0; i < count; i++)
        {
            repository.Write($"c{i}.txt", $"{i}");
            _ = repository.Git("add", "-A");
            _ = repository.Git("commit", "-q", "-m", $"c{i}");
        }

        return repository;
    }
}