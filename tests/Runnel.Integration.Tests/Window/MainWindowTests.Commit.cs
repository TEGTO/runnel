using Runnel.Changes;
using Runnel.Diff;
using Runnel.Git;
using Runnel.Integration.Tests.Git;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Tests.Shared;
using Runnel.Window;
using System.Runtime.InteropServices;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private const int KeyControl = 0x11;
    private const int KeyShift = 0x10;
    private const nint KeyDelete = 0x2E;
    private const float FirstDiffRow = 28 + 50 + 30;

    private CommitPanel Panel => Changes.Panel!;

    [Test]
    public void CtrlEnter_SomeFilesTicked_CommitsThoseAndEmptiesTheMessage()
    {
        using var repository = WithIdentity(3);
        Open(repository);
        ClickAt(15, FirstFile + 10);
        (Panel.Summary.Text, Panel.Description.Text) = ("Two files", "with\nmore to say");

        Press(KeyEnter, KeyControl);
        PumpUntil(() => Changes.Status!.Files.Count == 1 && Changes.Last != null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(repository.Git("log", "-1", "--format=%B").Trim(), Is.EqualTo("Two files\n\nwith\nmore to say"));
            Assert.That(Changes.Status!.Files[0].Path, Is.EqualTo("file 00.txt"));
            Assert.That(Changes.Choices.Of(Changes.Status.Files[0]), Is.EqualTo(TickState.Off));
            Assert.That((Panel.Summary.Text, Panel.Description.Text, Changes.IsBusy), Is.EqualTo((string.Empty, string.Empty, false)));
        }
    }

    [Test]
    public void CommitButton_OneFileAndNoSummary_UsesTheSuggestedOne()
    {
        using var repository = WithIdentity(1);
        Open(repository);

        ClickAt(100, Bottom - 22);
        PumpUntil(() => Changes.Status!.Files.Count == 0 && Changes.Last != null);

        Assert.That(repository.Git("log", "-1", "--format=%s").Trim(), Is.EqualTo("Create file 00.txt"));
    }

    [Test]
    public void CommitButton_NoSummaryForSeveralFiles_DoesNothing()
    {
        using var repository = WithIdentity(2);
        Open(repository);

        ClickAt(100, Bottom - 22);

        Assert.That((Panel.CanCommit, Changes.IsBusy), Is.EqualTo((false, false)));
    }

    [Test]
    public void Undo_LastCommit_BringsItsChangesAndItsMessageBack()
    {
        using var repository = WithIdentity(2);
        repository.Commit();
        repository.Write("file 00.txt", "changed");
        Open(repository);
        PumpUntil(() => Changes.Last != null);
        _ = repository.Git("commit", "-q", "-a", "-m", "Taken back", "-m", "Its text");
        _ = SendMessageW(Handle, WmActivateApp, 1, 0);
        PumpUntil(() => Changes.Last?.Summary == "Taken back");
        Panel.Summary.Text = "typed since";

        ClickAt(222, Bottom - 22);
        PumpUntil(() => Changes.Status!.Files.Count == 1 && Changes.Last?.Summary == "x");

        Assert.That((Panel.Summary.Text, Panel.Description.Text), Is.EqualTo(("Taken back", "Its text\n\ntyped since")));
    }

    [Test]
    public void Amend_LastCommit_ReplacesItAndGivesTheDraftBack()
    {
        using var repository = WithIdentity(1);
        repository.Commit();
        repository.Write("new.txt", "x");
        Open(repository);
        PumpUntil(() => Changes.Last != null);
        Panel.Summary.Text = "for the next one";

        _window.ToggleAmend();
        var loaded = Panel.Summary.Text;
        Panel.Summary.Text = "better";
        Press(KeyEnter, KeyControl);
        PumpUntil(() => Changes.Status!.Files.Count == 0 && Changes.Last?.Summary == "better");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((loaded, Panel.IsAmending, Panel.Summary.Text), Is.EqualTo(("x", false, "for the next one")));
            Assert.That(repository.Git("rev-list", "--count", "HEAD").Trim(), Is.EqualTo("1"));
            Assert.That(repository.Git("ls-tree", "--name-only", "HEAD").Trim(), Is.EqualTo("file 00.txt\nnew.txt"));
        }
    }

    [Test]
    public void Amend_PushedCommit_AsksFirst()
    {
        using var repository = WithIdentity(1);
        repository.Commit();
        _ = repository.Git("init", "-q", "--bare", ".git/remote.git");
        _ = repository.Git("remote", "add", "origin", ".git/remote.git");
        _ = repository.Git("push", "-q", "-u", "origin", "main");
        Open(repository, untilDiff: false);
        PumpUntil(() => Changes.Last != null);

        _window.ToggleAmend();
        var before = (_window.Popup is Dialog, Panel.IsAmending);
        Press(KeyTab, KeyShift);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);

        Assert.That((before, Panel.IsAmending, Panel.Summary.Text), Is.EqualTo(((true, false), true, "x")));
    }

    [Test]
    public void Commit_HookFails_ShowsItsOutputAndCanGoOnWithoutIt()
    {
        using var repository = WithIdentity(1);
        repository.Write(".git/hooks/pre-commit", "#!/bin/sh\nprintf '\\033[31mno good\\033[0m\\n'\nexit 1\n");
        Open(repository);
        Panel.Summary.Text = "kept";

        Press(KeyEnter, KeyControl);
        PumpUntil(() => _window.Popup is Dialog);
        _ = PixelAt(Client(1, 1));
        var before = (Panel.Summary.Text, Changes.Status!.Files.Count);
        Press(KeyTab);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => Changes.Status!.Files.Count == 0);

        Assert.That((before, repository.Git("log", "-1", "--format=%s").Trim()), Is.EqualTo((("kept", 1), "kept")));
    }

    [Test]
    public void Commit_HookSaysALongLine_WrapsIt()
    {
        using var repository = WithIdentity(1);
        repository.Write(".git/hooks/pre-commit", $"#!/bin/sh\necho '{string.Join(' ', Enumerable.Repeat("words", 60))} {new string('x', 200)}'\nexit 1\n");
        Open(repository);
        Panel.Summary.Text = "kept";

        Press(KeyEnter, KeyControl);
        PumpUntil(() => _window.Popup is Dialog);
        _ = PixelAt(Client(1, 1));
        var lines = Dialog.Fields.OfType<OutputField>().Single().Lines;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Count.GreaterThan(5).And.All.Length.LessThan(120));
            Assert.That(lines[0], Does.EndWith("words "));
            Assert.That(string.Concat(lines), Does.Contain("words words").And.Contain(new string('x', 200)));
        }
    }

    [Test]
    public void Commit_FilterHidesTickedFiles_AsksFirst()
    {
        using var repository = WithIdentity(3);
        Open(repository);
        (Panel.Summary.Text, Changes.Filter!.Text) = ("all of them", "01");
        Pump();

        Press(KeyEnter, KeyControl);
        var isAsked = _window.Popup is Dialog;
        Press(KeyEnter);
        var isCancelled = _window.Popup == null && !Changes.IsBusy;
        Press(KeyEnter, KeyControl);
        Press(KeyTab, KeyShift);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => Changes.Status!.Files.Count == 0);

        Assert.That((isAsked, isCancelled), Is.EqualTo((true, true)));
    }

    [Test]
    public void Commit_FilesWithConflictMarks_AsksUntilTheyAreGone()
    {
        using var repository = WithIdentity(0);
        repository.Write("a.txt", "base\n");
        repository.Commit();
        repository.Write("a.txt", "mine\n");
        _ = repository.Git("stash");
        repository.Write("a.txt", "other\n");
        repository.Commit();
        _ = Assert.Throws<InvalidOperationException>(() => repository.Git("stash", "pop"));
        Open(repository, untilDiff: false);
        PumpUntil(() => _window.Popup is Dialog);
        Press(KeyEscape);
        Panel.Summary.Text = "both";

        Press(KeyEnter, KeyControl);
        PumpUntil(() => _window.Popup is Dialog);
        Press(KeyEnter);
        repository.Write("a.txt", "both\n");
        Press(KeyEnter, KeyControl);
        PumpUntil(() => Changes.Status!.Files.Count == 0);

        Assert.That(repository.Git("show", "HEAD:a.txt"), Is.EqualTo("both\n"));
    }

    [Test]
    public void Commit_NobodyIsSet_AsksWhoAndCommitsThen()
    {
        using var repository = WithFiles(1);
        using var folder = new TempFolder();
        var names = new[] { "GIT_CONFIG_GLOBAL", "GIT_AUTHOR_NAME", "GIT_AUTHOR_EMAIL", "GIT_COMMITTER_NAME", "GIT_COMMITTER_EMAIL" };
        var before = names.Select(Environment.GetEnvironmentVariable).ToList();
        try
        {
            Array.ForEach(names, n => Environment.SetEnvironmentVariable(n, null));
            Environment.SetEnvironmentVariable(names[0], Path.Combine(folder.Path, "gitconfig"));
            using var window = new MainWindow(new Runnel.Settings.AppSettings { FetchMinutes = 0, Window = Place }, new WindowServices(_ => { }, _book, new GitRunner(GitExecutable.Find()!)));
            window.Open(repository.Root, Started(repository));
            PumpUntil(() => window.Changes.Panel!.CanCommit);
            Send(window, KeyEnter, KeyControl);
            PumpUntil(() => window.Popup is Dialog);
            var dialog = (Dialog)window.Popup!;
            (((TextField)dialog.Fields[1]).Value, ((TextField)dialog.Fields[2]).Value) = ("Somebody", "somebody@example.com");
            _ = SendMessageW(HandleOf(window), WmPaint, 0, 0);
            Send(window, KeyEnter, 0);
            PumpUntil(() => window.Changes.Status!.Files.Count == 0);
        }
        finally
        {
            for (var i = 0; i < names.Length; i++)
            {
                Environment.SetEnvironmentVariable(names[i], before[i]);
            }
        }

        Assert.That(repository.Git("log", "-1", "--format=%an %ae").Trim(), Is.EqualTo("Somebody somebody@example.com"));
    }

    [Test]
    public void Commit_RepositoryIsLocked_CanBeTriedAgain()
    {
        using var repository = WithIdentity(1);
        Open(repository);
        repository.Write(".git/index.lock", string.Empty);

        Press(KeyEnter, KeyControl);
        PumpUntil(() => _window.Popup is Dialog);
        var isLeft = File.Exists(Path.Combine(repository.Root, ".git/index.lock"));
        File.Delete(Path.Combine(repository.Root, ".git/index.lock"));
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => Changes.Status!.Files.Count == 0);

        Assert.That(isLeft, Is.True);
    }

    [Test]
    public void LineNumbers_ClickedAndDragged_CommitOnlyTheOtherLines()
    {
        using var repository = WithIdentity(1);
        repository.Write("file 00.txt", "one\ntwo\nthree\nfour\n");
        Open(repository);
        _ = PixelAt(Client(1, 1));

        ClickAt(300, FirstDiffRow + 30);
        var one = Changes.Diff.Choice!.State;
        Drag(300, FirstDiffRow + 50, FirstDiffRow + 70);
        var chosen = Enumerable.Range(1, 4).Count(Changes.Diff.Choice!.Has);
        Press(KeyEnter, KeyControl);
        PumpUntil(() => Changes.Last != null && !Changes.IsBusy);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((one, chosen), Is.EqualTo((TickState.Some, 1)));
            Assert.That(repository.Git("show", "HEAD:file 00.txt"), Is.EqualTo("four\n"));
        }
    }

    [Test]
    public void BarBesideABlock_Clicked_LeavesItOutAndTakesItAgain()
    {
        using var repository = WithIdentity(1);
        Open(repository);
        _ = PixelAt(Client(1, 1));

        ClickAt(257, FirstDiffRow + 50);
        var off = Changes.Choices.Of(Changes.Selected!);
        ClickAt(257, FirstDiffRow + 50);

        Assert.That((off, Changes.Choices.Of(Changes.Selected!)), Is.EqualTo((TickState.Off, TickState.On)));
    }

    [Test]
    public void HeaderTick_WithAFilter_ActsOnTheFilesShown()
    {
        using var repository = WithIdentity(3);
        Open(repository);
        Changes.Filter!.Text = "01";
        Pump();

        ClickAt(15, FirstFile - 14);
        Changes.Filter.Clear();
        Pump();

        Assert.That(Changes.Status!.Files.Select(Changes.Choices.Of), Is.EqualTo([TickState.On, TickState.Off, TickState.On]));
    }

    [Test]
    public void SwitchToFolders_Clicked_ShowsThemAndIsSaved()
    {
        using var repository = WithIdentity(1);
        repository.Write("folder/a.txt", "a");
        repository.Write("folder/b.txt", "b");
        Open(repository);
        _ = PixelAt(Client(1, 1));

        ClickAt(230, 28 + 50 + 29 + 18);
        ClickAt(15, FirstFile + 10);
        var ticks = Changes.Status!.Files.Select(Changes.Choices.Of).ToArray();
        ClickAt(100, FirstFile + 10);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ticks, Is.EqualTo([TickState.On, TickState.Off, TickState.Off]));
            Assert.That((Changes.SelectedFolder, Changes.Rows.Rows.Count, _saved!.IsTree), Is.EqualTo(("folder", 2, true)));
        }
    }

    [Test]
    public void SeveralRows_ChosenWithTheKeyboard_AreTickedTogether()
    {
        using var repository = WithIdentity(4);
        Open(repository);

        Press(KeyDown, KeyShift);
        Press(KeyDown, KeyShift);
        Press(KeySpace);
        var some = Changes.Status!.Files.Select(Changes.Choices.Of).ToArray();
        Press('A', KeyControl);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(some, Is.EqualTo([TickState.Off, TickState.Off, TickState.Off, TickState.On]));
            Assert.That((Changes.SelectedFiles.Count, Changes.Selected), Is.EqualTo((4, (ChangedFile?)null)));
        }
    }

    [Test]
    public void Discard_DeletedFile_BringsItBack()
    {
        using var repository = WithIdentity(1);
        repository.Commit();
        File.Delete(Path.Combine(repository.Root, "file 00.txt"));
        Open(repository);

        Press(KeyDelete);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        var isCancelled = _window.Popup == null && Changes.Status!.Files.Count == 1;
        Press(KeyDelete);
        Press(KeyTab, KeyShift);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => Changes.Status!.Files.Count == 0);

        Assert.That((isCancelled, File.Exists(Path.Combine(repository.Root, "file 00.txt"))), Is.EqualTo((true, true)));
    }

    [Test]
    public void Discard_NotToBeAskedAgain_IsDoneAtOnceTheNextTime()
    {
        using var repository = WithIdentity(2);
        repository.Commit();
        File.Delete(Path.Combine(repository.Root, "file 00.txt"));
        File.Delete(Path.Combine(repository.Root, "file 01.txt"));
        Open(repository);
        Press(KeyDelete);
        // From Cancel to the tick, and then to the answer.
        Press(KeyTab);
        Press(KeySpace);
        Press(KeyTab);
        Press(KeyEnter);
        PumpUntil(() => Changes.Status!.Files.Count == 1 && !Changes.IsBusy);

        Press(KeyDelete);
        var isAsked = _window.Popup != null;
        PumpUntil(() => Changes.Status!.Files.Count == 0);

        Assert.That((isAsked, _saved!.Skipped), Is.EqualTo((false, Prompts.Discard)));
    }

    [Test]
    public void Discard_OneLineFromItsMenu_LeavesTheOthers()
    {
        using var repository = WithIdentity(1);
        repository.Write("file 00.txt", "one\ntwo\n");
        repository.Commit();
        repository.Write("file 00.txt", "one\ntwo\nthree\nfour\n");
        Open(repository);
        _ = PixelAt(Client(1, 1));

        ChooseFromMenu(300, FirstDiffRow + 70, KeyDown);
        Press(KeyTab, KeyShift);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => !Changes.IsBusy && File.ReadAllText(Path.Combine(repository.Root, "file 00.txt")).Length == 13);

        Assert.That(File.ReadAllText(Path.Combine(repository.Root, "file 00.txt")), Is.EqualTo("one\ntwo\nfour\n"));
    }

    [Test]
    public void LinesMenu_FirstLetterOfItsItem_ChoosesIt()
    {
        using var repository = WithIdentity(1);
        repository.Commit();
        repository.Write("file 00.txt", "other\n");
        Open(repository);
        var at = Client(300, FirstDiffRow + 30);
        _ = PixelAt(at);

        // The letter, because the key makes another one with a Russian keyboard.
        _ = PostMessageW(Handle, WmChar, 'D', 0);
        _ = SendMessageW(Handle, WmRightUp, 0, (at.Y << 16) | at.X);

        Assert.That(_window.Popup, Is.TypeOf<Dialog>());
    }

    [Test]
    public void FileMenu_IgnoreFile_HidesItFromTheList()
    {
        using var repository = WithIdentity(2);
        Open(repository);
        _ = PixelAt(Client(1, 1));

        ChooseFromMenu(100, FirstFile + 10, KeyDown, KeyDown, KeyDown);
        PumpUntil(() => Changes.Status!.Files.Any(f => f.Path == ".gitignore"));

        Assert.That(Changes.Status!.Files.Select(f => f.Path), Is.EqualTo([".gitignore", "file 01.txt"]));
    }

    [Test]
    public void Draft_OtherRepositoryOpened_IsThereAgainAfterwards()
    {
        using var first = WithIdentity(1);
        using var second = WithIdentity(1);
        Open(first);
        (Panel.Summary.Text, Panel.Description.Text) = ("half", "written");

        Open(second);
        var other = Panel.Summary.Text;
        Open(first);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((other, Panel.Summary.Text, Panel.Description.Text), Is.EqualTo((string.Empty, "half", "written")));
            Assert.That(_book.Find(first.Root), Has.Property(nameof(Repository.Summary)).EqualTo("half"));
        }
    }

    [Test]
    public void Commit_OtherRepositoryOpenedMeanwhile_DoesNotKeepTheMessageAsADraft()
    {
        using var first = WithIdentity(1);
        using var second = WithIdentity(1);
        Open(first);
        Open(second);
        Open(first);
        Panel.Summary.Text = "done";

        Press(KeyEnter, KeyControl);
        _window.Open(second.Root, Started(second));
        var kept = _book.Find(first.Root)!.Summary;
        PumpUntil(() => _book.Find(first.Root)!.Summary.Length == 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((kept, Changes.IsBusy), Is.EqualTo(("done", false)));
            Assert.That(first.Git("log", "-1", "--format=%s").Trim(), Is.EqualTo("done"));
        }
    }

    [Test]
    public void Tab_ThroughTheFields_ComesBackToTheList()
    {
        using var repository = WithIdentity(1);
        Open(repository);
        _ = PixelAt(Client(1, 1));

        Press(KeyTab);
        var filter = Changes.Filter!.HasFocus;
        SendToField(Changes.Filter, KeyTab);
        var summary = Panel.Summary.HasFocus;
        SendToField(Panel.Summary, KeyTab);
        var description = Panel.Description.HasFocus;
        SendToField(Panel.Description, KeyTab);
        _ = PixelAt(Client(1, 1));
        for (var i = 0; i < 20 && !Changes.Diff.HasFocus; i++)
        {
            Press(KeyTab);
            _ = PixelAt(Client(1, 1));
        }

        // Past the diff options, list or tree and the author to Commit.
        Press(KeyTab, KeyShift);
        Press(KeyTab, KeyShift);
        Press(KeyTab, KeyShift);
        Press(KeyTab, KeyShift);
        Press(KeyEnter);

        Assert.That((filter, summary, description, Panel.Description.HasFocus, Changes.IsBusy), Is.EqualTo((true, true, true, false, true)));
        PumpUntil(() => !Changes.IsBusy);
    }

    [Test]
    public void Description_Typed_KeepsLineBreaksAndDeletesWholeWords()
    {
        using var repository = WithIdentity(1);
        Open(repository);
        _ = PixelAt(Client(1, 1));
        Panel.Description.Focus();

        foreach (var letter in "one\rtwo three")
        {
            _ = SendMessageW(HandleOf(Panel.Description), WmChar, letter, 0);
        }

        var typed = Panel.Description.Text;
        SendToField(Panel.Description, 0x08, KeyControl);

        Assert.That((typed, Panel.Description.Text), Is.EqualTo(("one\ntwo three", "one\ntwo ")));
    }

    [Test]
    public void Menu_OpenedFromAField_GivesTheKeyboardBack()
    {
        using var repository = WithIdentity(1);
        Open(repository);
        _ = PixelAt(Client(1, 1));
        Panel.Summary.Focus();

        ClickAt(230, 14);
        var during = (_window.Popup != null, Panel.Summary.HasFocus);
        Press(KeyEscape);

        Assert.That((during, Panel.Summary.HasFocus), Is.EqualTo(((true, false), true)));
    }

    [Test]
    public void LeftAndRight_InTheTree_GoToTheFolderAroundAndIntoIt()
    {
        using var repository = WithIdentity(1);
        repository.Write("one/a.txt", "a");
        repository.Write("one/two/b.txt", "b");
        Open(repository);
        Changes.IsTree = true;
        Changes.SelectFile("one/two/b.txt");

        Press(KeyLeft);
        var inner = Changes.SelectedFolder;
        Press(KeyLeft);
        Press(KeyLeft);
        var outer = Changes.SelectedFolder;
        Press(KeyRight);
        var entered = Changes.SelectedFolder;
        Press(KeyRight);

        Assert.That((inner, outer, entered, Changes.SelectedFolder), Is.EqualTo(("one/two", "one", "one/two", "one/two")));
    }

    [Test]
    public void CommitButton_PressedWithTheKeyboard_LeavesTheKeyboardInTheList()
    {
        using var repository = WithIdentity(2);
        repository.Commit();
        repository.Write("file 00.txt", "changed");
        Open(repository);
        PumpUntil(() => Changes.Last != null);
        _ = PixelAt(Client(1, 1));

        Panel.Description.Focus();
        SendToField(Panel.Description, KeyTab);
        Press(KeyTab);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => Changes.Last?.Summary == "Update file 00.txt");
        _ = PixelAt(Client(1, 1));
        Press(KeySpace);

        Assert.That((Changes.IsBusy, Changes.Status!.Files.Count), Is.EqualTo((false, 0)));
    }

    [Test]
    public void OpenContents_ClosedAndOpened_ChangesOnlyWhatIsInTheFolder()
    {
        using var repository = WithIdentity(1);
        repository.Write("one/a.txt", "a");
        repository.Write("one/two/b.txt", "b");
        repository.Write("other/c.txt", "c");
        Open(repository);
        Changes.IsTree = true;

        Changes.OpenContents("one", isOpen: false);
        var closed = Changes.Rows.Rows.Select(r => r.Name).ToArray();
        Changes.OpenContents("one", isOpen: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(closed, Is.EqualTo(["one", "two", "a.txt", "other", "c.txt", "file 00.txt"]));
            Assert.That(Changes.Rows.Rows, Has.Count.EqualTo(7));
        }
    }

    private static TestRepository WithConflict()
    {
        var repository = WithIdentity(0);
        repository.Write("a.txt", "base\n");
        repository.Commit();
        _ = repository.Git("checkout", "-q", "-b", "side");
        repository.Write("a.txt", "side\n");
        repository.Commit();
        _ = repository.Git("checkout", "-q", "main");
        repository.Write("a.txt", "main\n");
        repository.Commit();
        _ = Assert.Throws<InvalidOperationException>(() => repository.Git("merge", "side"));
        return repository;
    }

    private float Bottom
    {
        get
        {
            _ = GetClientRect(Handle, out var client);
            return client.Bottom / Scale;
        }
    }

    private static TestRepository WithIdentity(int files)
    {
        var repository = WithFiles(files);
        _ = repository.Git("config", "user.name", "Test");
        _ = repository.Git("config", "user.email", "test@example.com");
        return repository;
    }

    private void Press(nint key, int held) => Send(_window, key, held);

    private static void Send(MainWindow window, nint key, int held) => Hold(held, () => _ = SendMessageW(HandleOf(window), WmKeyDown, key, 0));

    private static void SendToField(InlineEdit field, nint key, int held = 0) => Hold(held, () => _ = SendMessageW(HandleOf(field), WmKeyDown, key, 0));

    private static void Hold(int key, Action action)
    {
        var state = new byte[256];
        state[key] = (byte)(key == 0 ? 0 : 0x80);
        _ = SetKeyboardState(state);
        try
        {
            action();
        }
        finally
        {
            _ = SetKeyboardState(new byte[256]);
        }
    }

    private void Drag(float x, float from, float to)
    {
        var start = Client(x, from);
        _ = SendMessageW(Handle, WmLeftDown, 1, (start.Y << 16) | start.X);
        MoveTo(x, to);
        _ = SendMessageW(Handle, WmLeftUp, 0, 0);
    }

    private static unsafe nint HandleOf(MainWindow window) => (nint)window.Handle.Value;

    private static unsafe nint HandleOf(InlineEdit field) => (nint)field.Handle.Value;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKeyboardState([In] byte[] state);
}