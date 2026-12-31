using Runnel.Git;
using Runnel.Integration.Tests.Git;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Tests.Shared;
using Runnel.Window;
using System.Drawing;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private const uint WmMouseMove = 0x0200;
    private const uint WmTimer = 0x0113;
    private const nint KeyTab = 0x09;
    private const nint KeyEnter = 0x0D;
    private const nint KeyEscape = 0x1B;
    private const nint KeySpace = 0x20;
    private const nint KeyLeft = 0x25;
    private const nint KeyRight = 0x27;
    private const nint KeyF10 = 0x79;

    [Test]
    public void OpenFolder_NotARepository_OffersToCreateOneThere()
    {
        using var folder = new TempFolder();

        _window.OpenFolder(folder.Path);
        var dialog = (Dialog)_window.Popup!;
        PumpUntil(() => dialog.Error != null);
        _ = PixelAt(Client(1, 1));
        var path = ((TextField)dialog.Fields[0]).Value;
        _ = GetClientRect(Handle, out var client);
        for (var y = (client.Bottom / Scale / 2) - 50; _window.Popup == dialog && y < client.Bottom / Scale; y += 4)
        {
            ClickAt((client.Right / Scale / 2) - 140, y);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(path, Is.EqualTo(folder.Path));
            Assert.That(dialog.Error, Is.EqualTo("This directory does not appear to be a Git repository."));
            Assert.That(((TextField)((Dialog)_window.Popup!).Fields[0]).Value, Is.EqualTo(Path.GetFileName(folder.Path)));
            Assert.That(_book.All, Is.Empty);
        }
    }

    [Test]
    public void AddDialog_BareRepositoryInsideAnother_IsRefused()
    {
        using var repository = new TestRepository();
        _ = repository.Git("init", "-q", "--bare", "bare.git");

        _window.OpenFolder(Path.Combine(repository.Root, "bare.git"));
        var dialog = (Dialog)_window.Popup!;
        PumpUntil(() => dialog.Error != null);

        Assert.That((dialog.Error!.Contains("bare", StringComparison.Ordinal), _book.All.Count), Is.EqualTo((true, 0)));
    }

    [Test]
    public void Open_RepositoryOfAnotherUser_IsReadOnceItIsTrusted()
    {
        using var repository = WithFiles(1);
        using var folder = new TempFolder();
        var configuration = Environment.GetEnvironmentVariable("GIT_CONFIG_GLOBAL");
        Environment.SetEnvironmentVariable("GIT_TEST_ASSUME_DIFFERENT_OWNER", "1");
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", Path.Combine(folder.Path, "gitconfig"));
        try
        {
            using var window = new MainWindow(new AppSettings { FetchMinutes = 0, Window = Place }, new WindowServices(_ => { }, _book, new GitRunner(GitExecutable.Find()!)));
            window.OpenFolder(repository.Root);
            PumpUntil(() => window.Problem != null);
            var problem = window.Problem;
            unsafe
            {
                _ = SendMessageW((nint)window.Handle.Value, WmPaint, 0, 0);
                _ = SendMessageW((nint)window.Handle.Value, WmKeyDown, KeyTab, 0);
                _ = SendMessageW((nint)window.Handle.Value, WmKeyDown, KeyEnter, 0);
            }

            PumpUntil(() => window.Changes.Status != null);

            Assert.That((problem, window.Problem), Is.EqualTo(("\"repo\" is potentially unsafe", (string?)null)));
        }
        finally
        {
            Environment.SetEnvironmentVariable("GIT_TEST_ASSUME_DIFFERENT_OWNER", null);
            Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", configuration);
        }
    }

    [Test]
    public void ToolTip_MouseRestsOnAFile_ShowsUntilItMoves()
    {
        using var repository = WithFiles(1);
        repository.Write($"{new string('a', 60)}.txt", "x");
        repository.Write($"{new string('b', 60)}.txt", "x");
        Open(repository);
        _ = PixelAt(Client(1, 1));
        MoveTo(60, FirstFile + 40);
        var before = PixelAt(Client(70, FirstFile + 75));

        _ = SendMessageW(Handle, WmTimer, 1, 0);
        var shown = Enumerable.Range(40, 60).Any(y => PixelAt(Client(64, FirstFile + y)) == (Palette.Dark.ToolTip & 0xFFFFFF));
        Press(KeyDown);

        Assert.That((shown, PixelAt(Client(70, FirstFile + 75))), Is.EqualTo((true, before)));
    }

    [Test]
    public void StartScreen_TabAndEnter_ReachesTheCards()
    {
        _ = PixelAt(Client(1, 1));

        Press(KeyEnter);

        Assert.That(((Dialog)_window.Popup!).Fields, Has.Count.EqualTo(2));
    }

    [Test]
    public void AddDialog_FolderInsideARepository_OpensTheRepository()
    {
        using var repository = WithFiles(1);
        ClickAt(50, 14);
        Press('L');

        ((TextField)((Dialog)_window.Popup!).Fields[0]).Value = Path.Combine(repository.Root, ".git");
        Press(KeyEnter);
        PumpUntil(() => Changes.Status != null);
        Pump();

        Assert.That((_window.Popup, _book.All.Single().Path), Is.EqualTo(((Popup?)null, repository.Root)));
    }

    [Test]
    public void OpenFolder_KnownRepositoryInsideAnotherHasLostItsGit_IsMissing()
    {
        using var outer = WithFiles(1);
        var inner = Directory.CreateDirectory(Path.Combine(outer.Root, "inner")).FullName;
        _book.Add([new Repository(inner)]);

        _window.OpenFolder(inner);
        Pump();

        Assert.That((_window.Problem, _book.All.Count), Is.EqualTo(("Can't find \"inner\"", 1)));
    }

    [Test]
    public void CreateDialog_TickFocused_TextFieldsKeepTheirColours()
    {
        ClickAt(50, 14);
        Press('R');
        var dialog = (Dialog)_window.Popup!;
        var field = dialog.Fields[0].Edit!;
        _ = PixelAt(Client(1, 1));

        // Over the button that asks for a folder.
        Press(KeyTab);
        Press(KeyTab);
        Press(KeyTab);
        Press(KeyTab);

        Assert.That((dialog.Edit, dialog.EditOf(field.Handle)), Is.EqualTo(((InlineEdit?)null, field)));
    }

    [Test]
    public void OpenFolder_KnownRepositoryIsGone_ShowsThatItIsMissingUntilItIsBack()
    {
        using var repository = WithFiles(1);
        var hidden = repository.Root + " moved";
        Directory.Move(repository.Root, hidden);
        _book.Add([new Repository(repository.Root)]);

        _window.OpenFolder(repository.Root);
        Pump();
        var problem = _window.Problem;
        _ = PixelAt(Client(1, 1));
        Directory.Move(hidden, repository.Root);
        _ = SendMessageW(Handle, WmActivateApp, 1, 0);
        PumpUntil(() => Changes.Status != null);

        Assert.That((problem, _window.Problem), Is.EqualTo(("Can't find \"repo\"", (string?)null)));
    }

    [Test]
    public void Paint_AskedForByWindows_DrawsTheProblemAgain()
    {
        using var repository = WithFiles(1);
        Open(repository);
        _ = PixelAt(Client(1, 1));
        _book.Add([new Repository(@"C:\r\gone")]);
        _window.OpenFolder(@"C:\r\gone");
        _ = PixelAt(Client(1, 1));
        var before = Row(425);

        _ = InvalidateRect(Handle, 0, erase: false);

        Assert.That(Row(425), Is.EqualTo(before).And.Some.Not.EqualTo(Palette.Dark.Background & 0xFFFFFF));
    }

    [Test]
    public void SwitchBack_RepositorySeenBefore_ShowsItsFilesBeforeGitAnswers()
    {
        using var first = WithFiles(3);
        using var second = WithFiles(1);
        Open(first);
        Press(KeyDown);
        PumpUntil(() => Changes.Diff.Diff != null);
        Open(second);

        _window.Open(first.Root, Started(first));

        Assert.That((Changes.Status!.Files.Count, Changes.Selected!.Path, Changes.Diff.Diff != null), Is.EqualTo((3, "file 01.txt", true)));
    }

    [Test]
    public void RepositoryList_ArrowAndEnter_OpensTheOther()
    {
        using var first = WithFiles(1);
        using var second = WithFiles(2);
        _book.Add([new Repository(second.Root, Group: "Z")]);
        Open(first);

        ClickAt(100, 50);
        var popup = (RepositoryPopup)_window.Popup!;
        var titles = popup.Rows.Select(r => r.Title).ToArray();
        Press(KeyUp);
        Press(KeyEnter);
        PumpUntil(() => Changes.Status is { Files.Count: 2 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(titles, Is.EqualTo(["Z", "repo", "Other", "repo"]));
            Assert.That(_window.Popup, Is.Null);
            Assert.That(_saved!.Repository, Is.EqualTo(second.Root));
        }
    }

    [Test]
    public void RepositoryList_TypedText_FiltersAndSelectsTheFirst()
    {
        _book.Add([new Repository(@"C:\r\alpha"), new Repository(@"C:\r\beta"), new Repository(@"C:\r\gamma")]);
        ClickAt(100, 50);
        var popup = (RepositoryPopup)_window.Popup!;

        popup.Edit.Text = "bet";

        Assert.That((popup.Rows.Count, popup.Rows[popup.Selected].Title), Is.EqualTo((2, "beta")));
    }

    [Test]
    public void RepositoryList_CurrentOneFarBelow_OpensAtTheBeginning()
    {
        using var repository = WithFiles(1);
        using var first = WithFiles(1);
        _book.Add([new Repository(first.Root) { Group = "A" }, .. Enumerable.Range(0, 100).Select(i => new Repository($@"C:\r\r{i:00}") { Group = "B" })]);
        Open(repository);
        ClickAt(100, 50);
        var popup = (RepositoryPopup)_window.Popup!;
        _ = PixelAt(Client(1, 1));

        var selected = popup.Selected;
        // The first one, below its heading.
        ClickAt(100, 163);
        PumpUntil(() => _saved!.Repository == first.Root);

        Assert.That((selected > 90, _window.Popup, _saved!.Repository), Is.EqualTo((true, (Popup?)null, first.Root)));
    }

    [Test]
    public void RepositoryList_ManyRepositories_ScrollsWithWheelAndKeys()
    {
        _book.Add(Enumerable.Range(0, 100).Select(i => new Repository($@"C:\r\r{i:00}")));
        ClickAt(100, 50);
        var popup = (RepositoryPopup)_window.Popup!;
        var before = PixelAt(Client(14, 600));

        for (var i = 0; i < 99; i++)
        {
            Press(KeyDown);
        }

        _ = PixelAt(Client(14, 600));
        Wheel(120, 100, 300);
        ClickAt(247, 600);

        Assert.That((before, popup.Rows[popup.Selected].Title), Is.EqualTo((before, "r99")));
    }

    [Test]
    public void RepositoryList_ClickOutside_ClosesIt()
    {
        _book.Add([new Repository(@"C:\r\alpha")]);
        ClickAt(100, 50);
        var wasOpen = _window.Popup is RepositoryPopup;

        ClickAt(700, 400);

        Assert.That((wasOpen, _window.Popup), Is.EqualTo((true, (Popup?)null)));
    }

    [Test]
    public void Menus_Keyboard_MovesPastLinesAndItemsThatCannotBeChosen()
    {
        Press(KeyF10);
        var menu = (MenuPopup)_window.Popup!;
        List<int?> selected = [menu.Selected];
        for (var i = 0; i < 3; i++)
        {
            Press(KeyDown);
            selected.Add(menu.Selected);
        }

        Press(KeyLeft);
        var last = menu.Open;
        Press(KeyRight);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selected, Is.EqualTo([0, 2, 3, 4]));
            Assert.That((last, menu.Open), Is.EqualTo((5, 0)));
        }
    }

    [Test]
    public void Menus_OpenedByMouse_FollowTheArrowKeysToo()
    {
        ClickAt(50, 14);
        MoveTo(51, 14);
        var menu = (MenuPopup)_window.Popup!;

        Press(KeyRight);
        _ = PixelAt(Client(1, 1));

        Assert.That(menu.Open, Is.EqualTo(1));
    }

    [Test]
    public void CreateDialog_NameThatIsThereAlready_OffersToAddIt()
    {
        using var repository = WithFiles(1);
        ClickAt(50, 14);
        Press('R');
        var dialog = (Dialog)_window.Popup!;
        ((TextField)dialog.Fields[2]).Value = Path.GetDirectoryName(repository.Root)!;
        ((TextField)dialog.Fields[0]).Value = "repo";
        PumpUntil(() => dialog.Error != null);
        _ = PixelAt(Client(1, 1));
        var isReady = dialog.IsReady();
        for (var i = 0; i < 5; i++)
        {
            Press(KeyTab);
        }

        Press(KeyEnter);

        Assert.That((isReady, ((TextField)((Dialog)_window.Popup!).Fields[0]).Value), Is.EqualTo((false, repository.Root)));
    }

    [Test]
    public void Menus_MouseOverTheNextTitle_OpensThatOne()
    {
        ClickAt(50, 14);
        var menu = (MenuPopup)_window.Popup!;
        _ = PixelAt(Client(1, 1));

        MoveTo(100, 14);

        Assert.That(menu.Open, Is.EqualTo(1));
    }

    [Test]
    public void OptionsDialog_AnotherTheme_IsAppliedAndSaved()
    {
        ClickAt(50, 14);
        Press('O');
        _ = PixelAt(Client(1, 1));
        Press(KeyDown);
        Press(KeyDown);
        Press(KeyTab);
        Press(KeyUp);
        Press(KeyEnter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_saved!.Theme, Is.EqualTo(Theme.Light));
            Assert.That(PixelAt(Client(300, 600)), Is.EqualTo(Palette.Light.Background & 0xFFFFFF));
        }
    }

    [Test]
    public void CreateDialog_NameAndFolder_CreatesAndOpensTheRepository()
    {
        using var folder = new TestRepository();
        ClickAt(50, 14);
        Press('R');
        var fields = ((Dialog)_window.Popup!).Fields;
        Press(KeyEnter);
        var wasReady = _window.Popup == null;
        ((TextField)fields[0]).Value = "new?";
        ((TextField)fields[2]).Value = folder.Root;

        Press(KeyEnter);
        PumpUntil(() => Changes.Status != null);
        Pump();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wasReady, Is.False);
            Assert.That(_window.Popup, Is.Null);
            Assert.That(_book.All.Single().Name, Is.EqualTo("new-"));
            Assert.That((Changes.Status!.Branch, Changes.Status.Files.Count), Is.EqualTo(("main", 0)));
        }

    }

    [Test]
    public void RemoveDialog_EnterCancelsAndTheRemoveButtonRemoves()
    {
        using var repository = WithFiles(1);
        Open(repository);
        ClickAt(230, 14);
        Press('R');
        var dialog = (Dialog)_window.Popup!;
        Press(KeySpace);
        var isTicked = ((TickField)dialog.Fields[3]).IsOn;
        Press(KeySpace);
        Press(KeyEnter);
        var kept = _book.All.Count;

        ClickAt(230, 14);
        Press('R');
        Press(KeyTab);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((isTicked, kept, _book.All.Count), Is.EqualTo((true, 1, 0)));
            Assert.That((_saved!.Repository, _window.Popup, Changes.Status), Is.EqualTo(((string?)null, (Popup?)null, (Runnel.Git.RepositoryStatus?)null)));
            Assert.That(Directory.Exists(repository.Root), Is.True);
        }
    }

    [Test]
    public void AboutDialog_Escape_ClosesIt()
    {
        Press(KeyF10);
        Press(KeyLeft);
        Press('A');
        _ = PixelAt(Client(1, 1));
        var wasOpen = _window.Popup is Dialog;

        Press(KeyEscape);

        Assert.That((wasOpen, _window.Popup), Is.EqualTo((true, (Popup?)null)));
    }

    [Test]
    public void RepositoryList_PressedAndReleasedElsewhere_OnlySelects()
    {
        using var repository = WithFiles(1);
        using var other = WithFiles(2);
        Open(repository);
        _book.Add([new Repository(other.Root)]);
        Shortcut('T', KeyControl);
        _ = PixelAt(Client(1, 1));
        var popup = (RepositoryPopup)_window.Popup!;
        var row = popup.Rows.ToList().FindIndex(r => r.Repository?.Path == other.Root);
        // Whichever height it has: down the list until it is the one.
        var y = Enumerable.Range(0, 60).Select(i => 170 + (i * 6)).First(y =>
        {
            PressAt(100, y);
            return popup.Selected == row;
        });

        var whilePressed = _window.Popup;
        ReleaseAt(600, 400);
        var afterwards = (_window.Popup, popup.Selected);
        ClickAt(100, y);
        PumpUntil(() => Changes.Status?.Files.Count == 2);

        Assert.That((whilePressed, afterwards, _window.Popup), Is.EqualTo(((Popup?)popup, ((Popup?)popup, row), (Popup?)null)));

        void PressAt(float x, float at) => _ = SendMessageW(Handle, WmLeftDown, 1, Packed(x, at));

        void ReleaseAt(float x, float at) => _ = SendMessageW(Handle, WmLeftUp, 0, Packed(x, at));
    }

    [TestCase(nameof(BranchNames.Always), true)]
    [TestCase(nameof(BranchNames.NotDefault), false)]
    [TestCase(nameof(BranchNames.Never), false)]
    public void RepositoryList_BranchNames_AreThereWhenWanted(string wanted, bool isThere)
    {
        using var repository = WithBranches();
        _window.Dispose();
        _window = new MainWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place, BranchNames = Enum.Parse<BranchNames>(wanted), CountsChanges = true }, new WindowServices(_ => { }, new RepositoryBook([], _ => { }), new GitRunner(GitExecutable.Find()!)));
        _window.Show();
        repository.Write("new.txt", "x");
        OpenBranches(repository);
        ClickAt(100, 50);
        var popup = (RepositoryPopup)_window.Popup!;
        PumpUntil(() => popup.States.Count == 1);
        _ = PixelAt(Client(1, 1));

        var row = Enumerable.Range(40, 150).Select(x => PixelAt(Client(x, 160))).ToList();

        Assert.That(row.Contains(Palette.Dark.SelectedBadge & 0xFFFFFF), Is.EqualTo(isThere));
    }

    [Test]
    public void RepositoryList_EdgeDragged_IsWiderAndStillTakesLetters()
    {
        using var repository = WithFiles(1);
        Open(repository);
        Shortcut('T', KeyControl);
        _ = PixelAt(Client(1, 1));
        var popup = (RepositoryPopup)_window.Popup!;

        _ = SendMessageW(Handle, WmLeftDown, 1, Packed(250, 400));
        MoveTo(340, 400);
        _ = PixelAt(Client(1, 1));
        _ = SendMessageW(Handle, WmLeftUp, 0, Packed(340, 400));
        _ = PixelAt(Client(1, 1));

        Assert.That((popup.Width(), popup.Edit.HasFocus, IsWindowVisible(HandleOf(popup.Edit)), _window.Popup), Is.EqualTo((340, true, true, (Popup?)popup)));
    }

    [Test]
    public void ToolTip_AnywhereOnTheAuthorAndTheDate_IsTheSame()
    {
        using var repository = WithCommits(3);
        OpenHistory(repository);

        // The picture, then the time.
        uint[] shown = [Tip(16), Tip(75)];

        Assert.That(shown, Is.All.EqualTo(Palette.Dark.ToolTip & 0xFFFFFF));

        uint Tip(float x)
        {
            MoveTo(600, 300);
            MoveTo(x, FirstCommit + 34);
            _ = PixelAt(Client(1, 1));
            _ = SendMessageW(Handle, WmTimer, 1, 0);
            return PixelAt(Client(5, FirstCommit + 34 + 35));
        }
    }

    [Test]
    public void Divider_WhileDragged_TextFieldsArePartOfTheFrame()
    {
        using var repository = WithFiles(1);
        Open(repository);
        _ = PixelAt(Client(1, 1));
        var summary = HandleOf(Panel.Summary);
        var from = Client(250, 300);

        _ = SendMessageW(Handle, WmLeftDown, 1, (from.Y << 16) | from.X);
        MoveTo(310, 300);
        _ = PixelAt(Client(1, 1));
        var whileDragged = IsWindowVisible(summary);
        _ = SendMessageW(Handle, WmLeftUp, 0, 0);
        PumpUntil(() => IsWindowVisible(summary));

        Assert.That(whileDragged, Is.False);
    }

    [Test]
    public void Divider_Dragged_MakesTheListWiderAndIsSaved()
    {
        using var repository = WithFiles(1);
        Open(repository);
        _ = PixelAt(Client(1, 1));

        var from = Client(250, 300);
        _ = SendMessageW(Handle, WmLeftDown, 1, (from.Y << 16) | from.X);
        MoveTo(310, 300);
        _ = SendMessageW(Handle, WmLeftUp, 0, 0);
        MoveTo(400, 300);
        _ = SendMessageW(Handle, WmClose, 0, 0);

        Assert.That(_saved!.SidebarWidth, Is.EqualTo(310));
    }

    [Test]
    public void ScrollBarOfTheDiff_Dragged_ScrollsToTheEnd()
    {
        using var repository = WithFiles(1);
        Open(repository);
        _ = GetClientRect(Handle, out var client);
        var right = client.Right / Scale;
        _ = PixelAt(Client(1, 1));

        var from = Client(right - 4, 115);
        _ = SendMessageW(Handle, WmLeftDown, 1, (from.Y << 16) | from.X);
        MoveTo(right - 4, 2000);
        _ = SendMessageW(Handle, WmLeftUp, 0, 0);

        Assert.That(Changes.Diff.Rows.Visible.Last, Is.EqualTo(200));
    }

    [Test]
    public void Start_NoGit_SaysSoWhateverIsOpened()
    {
        using var window = new MainWindow(new AppSettings { FetchMinutes = 0, Window = Place }, new WindowServices(_ => { }, _book, Git: null));
        window.Fail("Runnel needs Git", "Install it");

        window.Open(@"C:\r\alpha", worker: null);

        Assert.That((window.Problem, _book.All.Count), Is.EqualTo(("Runnel needs Git", 0)));
    }

    private uint[] Row(float y) => [.. Enumerable.Range(25, 60).Select(x => PixelAt(Client(x * 10, y)))];

    private void MoveTo(float x, float y)
    {
        Point at = Client(x, y);
        _ = SendMessageW(Handle, WmMouseMove, 0, (at.Y << 16) | at.X);
        _ = PixelAt(new Point(1, 1));
    }

    [Test]
    public void Dialog_Animated_GrowsAndLeavesNothingBehind()
    {
        _window.Dispose();
        _window = new MainWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place }, Services() with { IsAnimated = true });
        _window.Show();
        _ = PixelAt(Client(1, 1));
        var before = PixelAt(Client(600, 400));

        Shortcut((char)0xBC, KeyControl);
        var first = Row(400);
        PumpUntil(() => !Row(400).SequenceEqual(first));
        Press(KeyEscape);
        var closed = _window.Popup;
        PumpUntil(() => PixelAt(Client(600, 400)) == before);

        Assert.That(closed, Is.Null);
    }
}