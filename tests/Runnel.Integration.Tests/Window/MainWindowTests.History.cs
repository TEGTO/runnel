using Runnel.Diff;
using Runnel.Git;
using Runnel.History;
using Runnel.Integration.Tests.Git;
using Runnel.Remotes;
using Runnel.Window;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private HistoryView History => _window.History!;

    [Test]
    public void History_Opened_ShowsTheNewestCommitWithItsFiles()
    {
        using var repository = WithCommits(3);

        OpenHistory(repository);
        Press(KeyDown);
        PumpUntil(() => History.Diff.Diff != null && History.Selected[0].Summary == "change 1" && History.Changes!.To == History.Selected[0].Hash);
        _ = PixelAt(Client(1, 1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(History.Commits.Select(c => c.Summary), Is.EqualTo(["change 2", "change 1", "change 0"]));
            Assert.That((History.SelectedFile!.Path, History.Changes!.Added, History.Changes.Deleted), Is.EqualTo(("f.txt", 1, 1)));
            Assert.That(PixelAt(Client(3, 28 + 50 + 29 + 38 + 50 + 25)), Is.EqualTo(Palette.Accent & 0xFFFFFF));
        }
    }

    [Test]
    public void History_SeveralSelected_ShowsWhatTheyChangedTogether()
    {
        using var repository = WithCommits(4);
        OpenHistory(repository);

        Press(KeyDown, KeyShift);
        Press(KeyDown, KeyShift);
        PumpUntil(() => History.Changes!.From == History.Commits[3].Hash);
        _ = PixelAt(Client(1, 1));

        Assert.That((History.Selected.Count, History.Changes!.To), Is.EqualTo((3, History.Commits[0].Hash)));
    }

    [Test]
    public void History_RangeWhileMoreIsLoaded_StaysSelected()
    {
        using var repository = WithCommits(700);
        OpenHistory(repository);
        PumpUntil(() => History.Commits.Count == 300);

        for (var i = 0; i < 160; i++)
        {
            Press(KeyDown, i < 120 ? 0 : KeyShift);
        }

        PumpUntil(() => History.Commits.Count > 300);
        Press(KeyDown, KeyShift);

        Assert.That((History.Selected.Count, History.Selected[0].Summary), Is.EqualTo((42, "change 579")));
    }

    [Test]
    public void History_RangeWasRewritten_ShowsTheFilesOfTheRest()
    {
        using var repository = WithCommits(3);
        repository.Write("last.txt", "x");
        repository.Commit();
        OpenHistory(repository);
        Press(KeyDown, KeyShift);
        Press(KeyDown, KeyShift);
        PumpUntil(() => History.Changes!.Files.Count == 2);
        _ = repository.Git("commit", "-q", "--amend", "-m", "rewritten");

        _ = SendMessageW(Handle, WmActivateApp, 1, 0);
        PumpUntil(() => History.Commits[0].Summary == "rewritten" && History.Changes!.To == History.Commits[1].Hash);

        Assert.That((History.Commits.Count, History.Selected.Count, History.Changes!.Files.Single().Path), Is.EqualTo((4, 2, "f.txt")));
    }

    [Test]
    public void History_ScrolledFarDown_LoadsMore()
    {
        using var repository = WithCommits(700);
        OpenHistory(repository);
        PumpUntil(() => History.Commits.Count == 300);

        for (var i = 0; i < 300 && History.Commits.Count < 700; i++)
        {
            Wheel(-1200, 100, 400);
            _ = PixelAt(Client(1, 1));
            Pump();
        }

        PumpUntil(() => History.Commits.Count == 700);
        Assert.That(History.Commits.Select(c => c.Hash).Distinct().Count(), Is.EqualTo(700));
    }

    [Test]
    public void History_Find_SearchesTheDiff()
    {
        using var repository = WithCommits(3);
        OpenHistory(repository);
        PumpUntil(() => History.Diff.HasText);

        Shortcut('F', KeyControl);

        Assert.That(_window.Popup, Is.TypeOf<DiffSearchPopup>());
    }

    [Test]
    public void History_Search_FindsAndEscapeShowsAllAgain()
    {
        using var repository = WithCommits(20);
        OpenHistory(repository);

        Shortcut('L', KeyControl);
        History.Search!.Text = "change 7";
        PumpUntil(() => History.Commits.Count == 1 && History.Selected.Count == 1);
        _ = PixelAt(Client(1, 1));
        var found = History.Commits[0].Summary;
        Shortcut('L', KeyControl);
        SendToField(History.Search, KeyEscape);
        PumpUntil(() => History.Commits.Count == 20);

        Assert.That((found, History.Selected.Single().Summary), Is.EqualTo(("change 7", "change 7")));
    }

    [Test]
    public void History_GraphOfAllBranches_IsRememberedAndDrawn()
    {
        using var repository = WithBranches(diverge: true);
        _ = repository.Git("merge", "-q", "-s", "ours", "topic");
        _ = repository.Git("switch", "-q", "-c", "elsewhere", "HEAD~1");
        repository.Write("c.txt", "c");
        repository.Commit();
        _ = repository.Git("switch", "-q", "main");
        OpenHistory(repository);

        ClickAt(231, 28 + 50 + 29 + 19);
        PumpUntil(() => History.Commits.Count == 4);
        ClickAt(60, 28 + 50 + 29 + 48);
        PumpUntil(() => History.Commits.Count == 5);
        _ = PixelAt(Client(1, 1));

        Assert.That((_saved!.IsGraph, _saved.ShowsAllBranches), Is.EqualTo((true, true)));
    }

    [Test]
    public void History_CommitMadeElsewhere_AppearsAndTheSelectionStays()
    {
        using var repository = WithCommits(5);
        OpenHistory(repository);
        Press(KeyDown);
        repository.Write("new.txt", "x");
        repository.Commit();

        _ = SendMessageW(Handle, WmActivateApp, 1, 0);
        PumpUntil(() => History.Commits.Count == 6);

        Assert.That(History.Selected.Single().Summary, Is.EqualTo("change 3"));
    }

    [Test]
    public void History_NoCommits_SaysSoAndTabGoesBack()
    {
        using var repository = WithFiles(1);
        Open(repository);

        Shortcut('2', KeyControl);
        _ = PixelAt(Client(1, 1));
        var isEmpty = History.Commits.Count == 0;
        Shortcut('1', KeyControl);

        Assert.That((isEmpty, _window.History), Is.EqualTo((true, (HistoryView?)null)));
    }

    [Test]
    public void History_FilesByKeyboard_ShowTheirDiffs()
    {
        using var repository = WithIdentity(3);
        repository.Commit();
        OpenHistory(repository);

        Press(KeyRight);
        Press(KeyDown);
        PumpUntil(() => History.Diff.Diff != null);
        _ = PixelAt(Client(1, 1));
        var file = History.SelectedFile!.Path;
        Press(KeyLeft);
        FocusDiff(History.Diff);
        Press(KeyEnd);

        Assert.That((file, History.Diff.Rows.Y > 0), Is.EqualTo(("file 01.txt", true)));
    }

    [Test]
    public void Tag_CreatedAndPushed_IsMarkedUntilThen()
    {
        using var repository = WithBranches();
        var remote = repository.AddRemote();
        _ = repository.Git("push", "-q", "-u", "origin", "main");
        OpenHistory(repository);

        _window.AskToTag(History.Commits[0]);
        ((TextField)Dialog.Fields[0]).Value = "v 1";
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => _window.NextStep?.Action == SyncAction.Push);
        PumpUntil(() => History.Commits[0].Tags.Count == 1);
        _ = PixelAt(Client(1, 1));
        Shortcut('P', KeyControl);
        PumpUntil(() => _window.NextStep?.Action == SyncAction.Fetch);

        Assert.That(repository.Git("-C", remote, "tag"), Is.EqualTo("v-1\n"));
    }

    [Test]
    public void Tag_DeletedHereAndOnTheRemote_IsGone()
    {
        using var repository = WithBranches();
        var remote = repository.AddRemote();
        _ = repository.Git("tag", "v1");
        _ = repository.Git("push", "-q", "-u", "origin", "main", "v1");
        OpenHistory(repository);

        _window.AskToDeleteTag("v1");
        _ = PixelAt(Client(1, 1));
        Press(KeySpace);
        AnswerDangerous();
        PumpUntil(() => repository.Git("-C", remote, "tag").Length == 0);

        PumpUntil(() => History.Commits[0].Tags.Count == 0);
        Assert.That(repository.Git("tag"), Is.Empty);
    }

    [Test]
    public void Amend_Started_SaysSoAndCanBeStopped()
    {
        using var repository = WithBranches();
        Open(repository, untilDiff: false);
        PumpUntil(() => Changes.Last != null);

        _window.ToggleAmend();
        _ = PixelAt(Client(1, 1));
        var notice = _window.Notice;
        notice!.Link!.Value.Click();

        Assert.That((notice.Text, _window.Notice, Panel.IsAmending), Is.EqualTo(("Your changes will modify the *last commit*.", (Notice?)null, false)));
    }

    private void OpenHistory(TestRepository repository)
    {
        OpenBranches(repository);
        Shortcut('2', KeyControl);
        PumpUntil(() => History.Changes is { } changes && (changes.Files.Count == 0 || History.Diff.Diff != null));
        _ = PixelAt(Client(1, 1));
    }

    private static TestRepository WithCommits(int count)
    {
        var repository = WithIdentity(0);
        repository.Import(string.Concat(Enumerable.Range(0, count).Select(i =>
            $"commit refs/heads/main\nmark :{i + 1}\ncommitter A <a@example.com> {1700000000 + i} +0000\ndata {$"change {i}".Length}\nchange {i}\n{(i == 0 ? string.Empty : $"from :{i}\n")}M 100644 inline f.txt\ndata {$"{i}\n".Length}\n{i}\n\n")));
        _ = repository.Git("reset", "-q", "--hard", "main");
        return repository;
    }
}