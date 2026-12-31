using Runnel.Branches;
using Runnel.Git;
using Runnel.Integration.Tests.Git;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Window;
using Runnel.Worktrees;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    [Test]
    public void Worktree_Created_IsOpenedButNotListedAsARepository()
    {
        using var repository = WithBranches();
        OpenBranches(repository);

        Shortcut('W', KeyControl, KeyShift);
        ((TextField)Dialog.Fields[0]).Value = "side";
        _ = PixelAt(Client(1, 1));
        SendToField(Dialog.Edit!, KeyEnter);
        PumpUntil(() => Changes.Status?.Branch == "side");
        Shortcut('T', KeyControl);
        _ = PixelAt(Client(1, 1));
        var listed = ((RepositoryPopup)_window.Popup!).Rows.Where(r => r.Repository != null).Select(r => r.Title).ToList();

        Assert.That((_saved!.Repository, listed.Single()), Is.EqualTo((FolderBeside(repository, "side"), "repo")));
    }

    [Test]
    public void WorktreeList_EnterOnAnother_OpensIt()
    {
        using var repository = WithWorktree();
        OpenBranches(repository);

        Shortcut('W', KeyControl, (int)KeyAlt);
        _ = PixelAt(Client(1, 1));
        var rows = ((WorktreePopup)_window.Popup!).Rows.Select(r => r.Title).ToList();
        SendToField(((WorktreePopup)_window.Popup).Edit, KeyDown);
        SendToField(((WorktreePopup)_window.Popup).Edit, KeyEnter);
        PumpUntil(() => Changes.Status?.Branch == "topic");
        _ = PixelAt(Client(1, 1));

        Assert.That(rows, Is.EqualTo(["Main worktree", "repo", "Linked worktrees", "side"]));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void WorktreeButton_OnlyOneWorktree_IsThereWhenWanted(bool isWanted)
    {
        using var repository = WithBranches();
        _window.Dispose();
        _window = new MainWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place, AlwaysShowsWorktrees = isWanted }, new WindowServices(_ => { }, new RepositoryBook([], _ => { }), new GitRunner(GitExecutable.Find()!)));
        _window.Show();
        OpenBranches(repository);
        _ = PixelAt(Client(1, 1));

        // Beside the list of changes, where otherwise the branches are.
        ClickAt(300, 50);

        Assert.That(_window.Popup, isWanted ? Is.TypeOf<WorktreePopup>() : Is.TypeOf<BranchPopup>());
    }

    [Test]
    public void BranchList_BranchOfAnotherWorktree_OpensThat()
    {
        using var repository = WithWorktree();
        OpenBranches(repository);

        Choose("topic", until: false);
        PumpUntil(() => Changes.Status?.Branch == "topic");

        Assert.That((Current(repository), _saved!.Repository), Is.EqualTo(("main", FolderBeside(repository, "side"))));
    }

    [Test]
    public void CreateWorktree_BranchIsInUse_SaysWhere()
    {
        using var repository = WithWorktree();
        OpenBranches(repository);

        _window.AskToCreateWorktree("other", new Branch("topic", string.Empty, default));

        Assert.That(Dialog.IsReady(), Is.False);
    }

    [Test]
    public void DeleteWorktree_TheOpenOneWithChanges_AsksAndGoesToTheMainOne()
    {
        using var repository = WithWorktree();
        var folder = FolderBeside(repository, "side");
        File.WriteAllText(Path.Combine(folder, "new.txt"), "x");
        OpenBranches(repository);
        _window.OpenWorktree(new Worktree(folder, "topic", null));
        PumpUntil(() => Changes.Status?.Branch == "topic" && _window.NextStep != null);

        _window.AskToDelete(new Worktree(folder, "topic", null));
        PumpUntil(() => _window.Popup is Dialog);
        var fields = Dialog.Fields.Count;
        AnswerDangerous();
        PumpUntil(() => _window.Notice != null);

        Assert.That((fields, Directory.Exists(folder), Changes.Status?.Branch ?? "main", repository.Git("branch", "--list", "topic").Trim()), Is.EqualTo((4, false, "main", "topic")));
    }

    [Test]
    public void OpenWorktree_FolderIsGone_OffersToForgetIt()
    {
        using var repository = WithWorktree();
        Directory.Delete(FolderBeside(repository, "side"), recursive: true);
        OpenBranches(repository);

        Shortcut('W', KeyControl, (int)KeyAlt);
        SendToField(((WorktreePopup)_window.Popup!).Edit, KeyDown);
        SendToField(((WorktreePopup)_window.Popup).Edit, KeyEnter);
        var title = Dialog.Title;
        Press(KeyEnter);
        PumpUntil(() => _window.Notice != null);

        Assert.That((title, repository.Git("worktree", "list").Trim().Split('\n').Length), Is.EqualTo(("Remove missing worktree", 1)));
    }

    private static string FolderBeside(TestRepository repository, string name) => Path.Combine(Path.GetDirectoryName(repository.Root)!, name);

    private static TestRepository WithWorktree()
    {
        var repository = WithBranches();
        _ = repository.Git("worktree", "add", "-q", FolderBeside(repository, "side"), "topic");
        return repository;
    }
}