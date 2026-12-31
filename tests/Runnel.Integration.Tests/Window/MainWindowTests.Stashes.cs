using Runnel.Integration.Tests.Git;
using Runnel.Window;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    [Test]
    public void Stash_ByShortcut_AsksNothingAndIsListed()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        repository.Write("new.txt", "new\n");
        Open(repository);
        PumpUntil(() => _window.NextStep != null);

        Shortcut('S', KeyControl, KeyShift);
        PumpUntil(() => Changes.OwnStashes.Count == 1 && Changes.Status!.Files.Count == 0);
        Shortcut('H', KeyControl);
        PumpUntil(() => Changes.Stashed.Diff.Diff != null);
        _ = PixelAt(Client(1, 1));
        Press(KeyDown);
        PumpUntil(() => Changes.Stashed.Diff.Diff != null);
        _ = PixelAt(Client(1, 1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((Changes.OpenedStash!.Name, Changes.Stashed.Changes!.Files.Count, Changes.Stashed.Selected!.Path), Is.EqualTo(((string?)null, 2, "new.txt")));
            Assert.That(Changes.Stashed.Diff.Diff!.Lines, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public void Stash_RowClickedTwice_OpensAndCloses()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        _ = repository.Git("stash");
        OpenBranches(repository);
        _ = PixelAt(Client(1, 1));
        var y = StashRowAt();

        ClickAt(100, y);
        var isOpen = Changes.OpenedStash != null;
        _ = PixelAt(Client(1, 1));
        ClickAt(100, y);

        Assert.That((isOpen, Changes.OpenedStash == null), Is.EqualTo((true, true)));
    }

    [Test]
    public void Stash_Renamed_StaysOpen()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        _ = repository.Git("stash");
        OpenBranches(repository);
        Shortcut('H', KeyControl);

        _window.AskToRename(Changes.OpenedStash!);
        ((TextField)Dialog.Fields[0]).Value = "better";
        SendToField(Dialog.Edit!, KeyEnter);
        PumpUntil(() => Changes.OpenedStash?.Name == "better");

        Assert.That(repository.Git("stash", "list"), Does.Contain("!!Name<better>").And.Contain("stash@{0}").And.Not.Contain("stash@{1}"));
    }

    [Test]
    public void Stash_AppliedThenDiscarded_KeepsTheChanges()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        _ = repository.Git("stash");
        OpenBranches(repository);

        _window.Restore(Changes.OwnStashes[0], isKept: true);
        PumpUntil(() => Changes.Status!.Files.Count == 1);
        var isKept = Changes.OwnStashes.Count == 1;
        _window.AskToDrop(Changes.OwnStashes[0]);
        AnswerDangerous();
        PumpUntil(() => Changes.OwnStashes.Count == 0);

        Assert.That((isKept, File.ReadAllText(Path.Combine(repository.Root, "a.txt"))), Is.EqualTo((true, "in progress\n")));
    }

    [Test]
    public void Stash_ButtonPressed_RestoresAtOnce()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        _ = repository.Git("stash");
        OpenBranches(repository);
        Shortcut('H', KeyControl);
        PumpUntil(() => Changes.OpenedStash != null);

        ClickAt(250 + 10 + 69 + 10 + 40, 28 + 50 + 10 + 24 + 10 + 12);
        PumpUntil(() => Changes.OwnStashes.Count == 0 && Changes.Status!.Files.Count == 1);

        Assert.That(File.ReadAllText(Path.Combine(repository.Root, "a.txt")), Is.EqualTo("in progress\n"));
    }

    [Test]
    public void Stash_OpenWhileFilesAreListed_KeysDontReachTheFiles()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        _ = repository.Git("stash");
        repository.Write("a.txt", "something else\n");
        OpenBranches(repository);
        Shortcut('H', KeyControl);

        Press(KeyDelete);
        var popup = _window.Popup;
        Press(KeyEscape);

        Assert.That((popup, Changes.OpenedStash == null), Is.EqualTo(((Popup?)null, true)));
    }

    [Test]
    public void Stash_OfAnotherBranch_IsNotShown()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        _ = repository.Git("stash");
        _ = repository.Git("switch", "-q", "topic");
        OpenBranches(repository);
        _ = PixelAt(Client(1, 1));

        ClickAt(100, StashRowAt());

        Assert.That((Changes.OwnStashes.Count, Changes.OpenedStash?.Branch), Is.EqualTo((0, (string?)null)));
    }

    [Test]
    public void Switch_BranchHasAFileWithTheNameOfANewOne_KeepsTheStashAndSaysSo([Values] bool hasConflict)
    {
        using var repository = WithBranches();
        _ = repository.Git("switch", "-q", "topic");
        repository.Write("new.txt", "theirs\n");
        repository.Commit();
        _ = repository.Git("switch", "-q", "main");
        repository.Write(hasConflict ? "a.txt" : "other.txt", "in progress\n");
        repository.Write("new.txt", "mine\n");
        OpenBranches(repository);

        Shortcut('B', KeyControl);
        ((Runnel.Branches.BranchPopup)_window.Popup!).Edit.Text = "topic";
        SendToField(((Runnel.Branches.BranchPopup)_window.Popup).Edit, KeyEnter);
        PumpUntil(() => _window.Popup is Dialog);
        Press(KeyDown);
        Press(KeyEnter);
        if (hasConflict)
        {
            PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts with your changes" });
            _window.Resolve(new Runnel.Git.Conflict("a.txt", 1, IsManual: false, 'U', 'U'), Runnel.Git.Resolution.Theirs);
            AnswerDangerous();
        }

        PumpUntil(() => _window.Notice is { IsWarning: true } && Changes.Status!.Branch == "topic" && _window.Popup == null);

        Assert.That((_window.Notice!.Text, repository.Git("show", "stash@{0}^3:new.txt")), Is.EqualTo(("Your new file *new.txt* could not be put here. It is still in the stash.", "mine\n")));
    }

    [Test]
    public void Done_AnotherStashWasRestoredInATerminal_DropsNeither()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "first\n");
        OpenBranches(repository);
        Choose("topic", until: false);
        PumpUntil(() => _window.Popup is Dialog);
        Press(KeyDown);
        Press(KeyEnter);
        PumpUntil(() => _window.Popup is Dialog { Title: "Resolve conflicts with your changes" });
        _ = repository.Git("reset", "-q", "--hard");
        repository.Write("a.txt", "second\n");
        _ = repository.Git("stash");
        repository.Write("a.txt", "third\n");
        repository.Commit();
        Assert.That(() => repository.Git("stash", "pop"), Throws.InvalidOperationException);

        _window.Resolve(new Runnel.Git.Conflict("a.txt", 1, IsManual: false, 'U', 'U'), Runnel.Git.Resolution.Theirs);
        AnswerDangerous();
        PumpUntil(() => _window.Notice?.Text.StartsWith("The stash is still there", StringComparison.Ordinal) == true);

        Assert.That((File.ReadAllText(Path.Combine(repository.Root, "a.txt")), repository.Git("stash", "list").Trim().Split('\n').Length), Is.EqualTo(("second\n", 2)));
    }

    [Test]
    public void Open_AnotherRepositoryWithADialogOpen_ClosesIt()
    {
        using var repository = WithBranches();
        using var other = WithBranches();
        repository.Write("a.txt", "in progress\n");
        OpenBranches(repository);
        Shortcut('N', KeyControl, KeyShift);
        var isOpen = _window.Popup is Dialog;

        _window.OpenFolder(other.Root);

        Assert.That((isOpen, _window.Popup), Is.EqualTo((true, (Popup?)null)));
    }

    // The last one.
    private float StashRowAt() => (Changes.StashArea.Bottom / Scale) - 14;
}