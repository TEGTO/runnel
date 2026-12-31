using Runnel.Integration.Tests.Git;
using Runnel.Window;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    [Test]
    public void Stash_WithAName_IsListedAndShown()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        repository.Write("new.txt", "new\n");
        Open(repository);
        PumpUntil(() => _window.NextStep != null);

        Shortcut('S', KeyControl, KeyShift);
        ((TextField)Dialog.Fields[1]).Value = "half done";
        SendToField(Dialog.Edit!, KeyEnter);
        PumpUntil(() => Changes.OwnStashes.Count == 1 && Changes.Status!.Files.Count == 0);
        Shortcut('H', KeyControl);
        PumpUntil(() => Changes.Stashed.Diff.Diff != null);
        _ = PixelAt(Client(1, 1));
        Press(KeyDown);
        PumpUntil(() => Changes.Stashed.Diff.Diff != null);
        _ = PixelAt(Client(1, 1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((Changes.OpenedStash!.Name, Changes.Stashed.Changes!.Files.Count, Changes.Stashed.Selected!.Path), Is.EqualTo(("half done", 2, "new.txt")));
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
    public void Stash_OfAnotherBranch_IsShownWhenAsked()
    {
        using var repository = WithBranches();
        repository.Write("a.txt", "in progress\n");
        _ = repository.Git("stash");
        _ = repository.Git("switch", "-q", "topic");
        OpenBranches(repository);
        _ = PixelAt(Client(1, 1));

        ClickAt(100, StashRowAt());
        _ = PixelAt(Client(1, 1));
        ClickAt(100, StashRowAt());

        Assert.That((Changes.OwnStashes.Count, Changes.OpenedStash?.Branch), Is.EqualTo((0, "main")));
    }

    // The last one.
    private float StashRowAt() => (Changes.StashArea.Bottom / Scale) - 14;
}