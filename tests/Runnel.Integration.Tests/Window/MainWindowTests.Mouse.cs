using Runnel.Diff;
using Runnel.Integration.Tests.Git;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Tests.Shared;
using Runnel.Window;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Runnel.Integration.Tests.Window;

// By mouse and by the menus of Windows.
public sealed partial class MainWindowTests
{
    private const uint WmRightUp = 0x0205;
    private const uint WmChar = 0x0102;
    private const uint WmSysKeyDown = 0x0104;
    private const uint WmSysKeyUp = 0x0105;
    private const uint WmSysChar = 0x0106;
    private const uint WmDropFiles = 0x0233;
    private const nint KeyAlt = 0x12;
    private const float FirstRepository = 28 + 50 + 45 + 29 + 10;

    [Test]
    public void ContextMenu_Pin_MovesTheRepositoryToThePinnedOnes()
    {
        _book.Add([new Repository(@"C:\r\alpha")]);
        ClickAt(100, 50);

        ChooseFromMenu(60, FirstRepository, KeyDown);

        Assert.That((_book.All.Single().IsPinned, ((RepositoryPopup)_window.Popup!).Rows[0].Title), Is.EqualTo((true, "Pinned")));
    }

    [Test]
    public void ContextMenu_Groups_CreatesOneAndOffersItForTheNext()
    {
        _book.Add([new Repository(@"C:\r\alpha"), new Repository(@"C:\r\beta")]);
        ClickAt(100, 50);

        ChooseFromMenu(60, FirstRepository, KeyDown, KeyDown, KeyRight);
        ((TextField)((Dialog)_window.Popup!).Fields[0]).Value = "Work";
        Press(KeyEnter);
        ChooseFromMenu(60, FirstRepository + 58, KeyDown, KeyDown, KeyRight);

        Assert.That(_book.All.Select(r => r.Group), Is.EqualTo(["Work", "Work"]));
    }

    [Test]
    public void AddButton_CreateNew_AsksForTheRepository()
    {
        _book.Add([new Repository(@"C:\r\alpha")]);
        ClickAt(100, 50);

        Post(KeyDown, KeyDown, KeyEnter);
        ClickAt(210, 100);

        Assert.That(((Dialog)_window.Popup!).Fields, Has.Count.EqualTo(6));
    }

    [Test]
    public void AddAll_OneTakenOut_AddsTheOthers()
    {
        using var folder = new TempFolder();
        foreach (var name in new[] { "a", "b", "c" })
        {
            _ = Directory.CreateDirectory(Path.Combine(folder.Path, name, ".git"));
        }

        _window.AskToAddAll(folder.Path);
        var found = (TickList)((Dialog)_window.Popup!).Fields[1];
        PumpUntil(() => found.Chosen.Count == 3);
        _ = PixelAt(Client(1, 1));
        Press(KeyDown);
        Press(KeySpace);
        Wheel(-120, 500, 300);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => _book.All.Count == 2);

        Assert.That(_book.All.Select(r => r.Name), Is.EquivalentTo(["a", "c"]));
    }

    [Test]
    public void AddAll_NothingThere_AddsNothing()
    {
        using var folder = new TempFolder();
        _window.AskToAddAll(folder.Path);
        _ = PixelAt(Client(1, 1));

        Press(KeyEnter);
        Pump();

        Assert.That(_book.All, Is.Empty);
    }

    [Test]
    public void AltAndLetter_OpensThatMenuAndAltAloneTheFirst()
    {
        _ = SendMessageW(Handle, WmSysKeyDown, 'V', 0);
        var view = ((MenuPopup)_window.Popup!).Open;
        _ = SendMessageW(Handle, WmSysChar, 'v', 0);
        Press(KeyEscape);
        _ = SendMessageW(Handle, WmSysKeyDown, KeyAlt, 0x380001);
        _ = SendMessageW(Handle, WmSysKeyUp, KeyAlt, 0x380001);

        Assert.That((view, ((MenuPopup)_window.Popup!).Open), Is.EqualTo((2, 0)));
    }

    [Test]
    public void File_ClickBesideTheList_StaysSelectedInGrey()
    {
        using var repository = WithFiles(2);
        Open(repository);
        ClickAt(50, FirstFile + 10);
        var pressed = PixelAt(Client(5, FirstFile + 5));
        var file = Changes.Selected;

        ClickAt(100, FirstFile + 150);

        Assert.That((pressed, PixelAt(Client(5, FirstFile + 5)), Changes.Selected), Is.EqualTo((Palette.Accent & 0xFFFFFF, Palette.Dark.Selected & 0xFFFFFF, file)));
    }

    [Test]
    public void AltAlone_SentByAnotherProgram_OpensNoMenu()
    {
        _ = SendMessageW(Handle, WmSysKeyDown, KeyAlt, 1);
        _ = SendMessageW(Handle, WmSysKeyUp, KeyAlt, 1);

        Assert.That(_window.Popup, Is.Null);
    }

    [Test]
    public void Menu_ItemClicked_RunsIt()
    {
        ClickAt(50, 14);
        MoveTo(80, 86);

        ClickAt(80, 86);

        Assert.That(((Dialog)_window.Popup!).Fields, Has.Count.EqualTo(1));
    }

    [Test]
    public void Dialog_FieldsClicked_TakeTheClick()
    {
        ClickAt(50, 14);
        Press('R');
        var dialog = (Dialog)_window.Popup!;
        var (description, readme) = ((TextField)dialog.Fields[3], (TickField)dialog.Fields[4]);
        var isDescription = false;

        ClickDown(() =>
        {
            isDescription |= dialog.Edit == description.Edit;
            return readme.IsOn;
        });

        Assert.That((isDescription, readme.IsOn), Is.EqualTo((true, true)));
    }

    [Test]
    public void OptionsDialog_ChoiceClicked_IsChosen()
    {
        ClickAt(50, 14);
        Press('O');
        Press(KeyDown);
        Press(KeyDown);
        var theme = (ThemeField)((Dialog)_window.Popup!).Fields[0];

        _ = GetClientRect(Handle, out var client);
        for (var x = 0; theme.Chosen != Runnel.Settings.Theme.Windows && x < 280; x += 20)
        {
            ClickAt((client.Right / Scale / 2) + x, 190);
        }

        Assert.That((theme.Chosen, _saved == null), Is.EqualTo((Runnel.Settings.Theme.Windows, true)));
    }

    [Test]
    public void Filter_TypedIntoTheBox_GetsLettersAndGivesKeysToTheList()
    {
        _book.Add([new Repository(@"C:\r\alpha"), new Repository(@"C:\r\beta")]);
        ClickAt(100, 50);
        var popup = (RepositoryPopup)_window.Popup!;
        nint edit;
        unsafe
        {
            edit = (nint)popup.Edit.Handle.Value;
        }

        _ = SendMessageW(edit, WmChar, 'z', 0);
        _ = PixelAt(Client(1, 1));
        var nothing = popup.Rows.Count;
        ClickAt(77, 100);
        var all = popup.Rows.Count;
        _ = SendMessageW(edit, WmKeyDown, KeyDown, 0);
        _ = SendMessageW(edit, WmChar, KeyEscape, 0);
        var selected = popup.Rows[popup.Selected].Title;
        _ = SendMessageW(edit, WmKeyDown, KeyEscape, 0);

        Assert.That((nothing, all, selected, _window.Popup), Is.EqualTo((0, 3, "beta", (Popup?)null)));
    }

    [Test]
    public void Wheel_OverTheFiles_ScrollsTheList()
    {
        using var repository = WithFiles(60);
        Open(repository);
        _ = PixelAt(Client(1, 1));

        Wheel(-240, 60, 400);

        Assert.That(Changes.Files.Y, Is.EqualTo(2.0 * _window.PixelsPerNotch));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Wheel_OverTheDiff_LooksLikeDrawnAnew(bool wraps)
    {
        using var repository = new TestRepository();
        repository.Write("a.cs", string.Join('\n', Enumerable.Range(0, 300).Select(i => $"public int Number{i} => {i}; // {new string('x', i % 7 * 40)}")));
        UseWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place, Diff = new DiffOptions { WrapsLines = wraps } });
        Open(repository);
        PumpUntil(() => Changes.Diff.Rows.Count > 200);
        _ = PixelAt(Client(1, 1));

        foreach (var notches in new[] { -3, -2, 1, -9, 4 })
        {
            Wheel(notches * 120, 700, 400);
            var scrolled = Picture();
            _ = SendMessageW(Handle, WmActivate, 0, 0);
            _ = SendMessageW(Handle, WmActivate, 1, 0);
            _ = PixelAt(Client(1, 1));

            Assert.That(scrolled.SequenceEqual(Picture()));
        }

        uint[] Picture() => Shown(from side in new[] { 15, 120, 260, Changes.DiffArea.Width - 5 }
                                  from y in Enumerable.Range(0, Changes.DiffArea.Height)
                                  select new Point(Changes.DiffArea.Left + side, Changes.DiffArea.Top + y));
    }

    [TestCase("changes")]
    [TestCase("history")]
    [TestCase("stash")]
    [TestCase("repositories")]
    [TestCase("branches")]
    [TestCase("menu")]
    [TestCase("dialog")]
    public void Mouse_MovedOverEverything_LooksLikeDrawnAnew(string part)
    {
        using var repository = part == "history" ? WithCommits(60) : WithFiles(60);
        if (part == "history")
        {
            OpenHistory(repository);
        }
        else
        {
            if (part == "stash")
            {
                repository.Commit();
                Enumerable.Range(0, 40).ToList().ForEach(i => repository.Write($"file {i:00}.txt", "other"));
                _ = repository.Git("stash", "push", "-q", "-m", "On main: !!GitHub_Desktop<main>");
            }

            Open(repository, untilDiff: part != "stash");
        }

        _ = PixelAt(Client(1, 1));
        switch (part)
        {
            case "stash":
                PumpUntil(() => Changes.OwnStashes.Count > 0);
                _ = PixelAt(Client(1, 1));
                Shortcut('H', KeyControl);
                PumpUntil(() => Changes.ShownDiff.Diff != null);
                break;
            case "repositories":
                Shortcut('T', KeyControl);
                PumpUntil(() => ((RepositoryPopup)_window.Popup!).States.Count > 0);
                break;
            case "branches":
                PumpUntil(() => _window.NextStep != null);
                Shortcut('B', KeyControl);
                break;
            case "menu":
                Press(KeyF10);
                break;
            case "dialog":
                Shortcut((char)0xBC, KeyControl);
                break;
            default:
                break;
        }

        _ = PixelAt(Client(1, 1));
        _ = SendMessageW(Handle, WmActivate, 1, 0);
        var wrong = new List<string>();
        var from = Client(1, 1);
        for (var i = 0; i < 90; i++)
        {
            var at = i < 60 ? Client(20 + (i % 10 * 104), 40 + (i / 10 * 115)) : Client(110 + (i % 3), 60 + ((i - 60) * 21));
            // Another program may take the focus in between, but not every time.
            if (Enumerable.Range(0, 3).All(_ => LooksDifferent(from, at)))
            {
                wrong.Add($"{at.X},{at.Y}");
            }

            from = at;
        }

        Assert.That(wrong, Is.Empty);

        bool LooksDifferent(Point from, Point at)
        {
            Pump();
            // Not pumped from here on: Windows would say that the mouse has left, because the real one is somewhere else.
            _ = SendMessageW(Handle, WmMouseMove, 0, (from.Y << 16) | from.X);
            _ = PixelAt(at);
            _ = SendMessageW(Handle, WmMouseMove, 0, (at.Y << 16) | at.X);
            _ = PixelAt(at);
            var partly = Everything();
            _ = SendMessageW(Handle, WmActivate, 0, 0);
            _ = SendMessageW(Handle, WmActivate, 1, 0);
            _ = PixelAt(at);
            return !partly.SequenceEqual(Everything());
        }

        uint[] Everything() => Shown(from y in Enumerable.Range(0, (int)(660 * Scale)) from x in Enumerable.Range(0, (int)(980 * Scale)) select new Point(x, y));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Wheel_OverAList_DrawsItAndMovesWhatCanBeClicked(bool isHistory)
    {
        using var repository = isHistory ? WithCommits(60) : WithFiles(60);
        if (isHistory)
        {
            OpenHistory(repository);
        }
        else
        {
            Open(repository);
        }

        _ = PixelAt(Client(1, 1));
        Wheel(-240, 60, 400);
        var scrolled = Column();
        _ = SendMessageW(Handle, WmActivate, 0, 0);
        _ = SendMessageW(Handle, WmActivate, 1, 0);
        _ = PixelAt(Client(1, 1));
        var anew = Column();
        ClickAt(100, 400);

        var rows = isHistory ? History.Rows : Changes.Files;
        var row = rows.RowAt(Client(100, 400).Y - (isHistory ? History.ListArea : Changes.ListArea).Top)!.Value;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(scrolled, Is.EqualTo(anew));
            Assert.That(isHistory ? History.Selected![0].Hash : Changes.Selected!.Path, Is.EqualTo(isHistory ? History.Commits[row].Hash : Changes.Status!.Files[row].Path));
        }

        uint[] Column() => Shown(Enumerable.Range(170, 250).Select(y => Client(40, y)));
    }

    [Test]
    public void Files_AllKindsOfChanges_AreDrawnInANarrowList()
    {
        using var repository = new TestRepository();
        var folder = string.Join('/', Enumerable.Repeat("a long folder", 8));
        foreach (var name in new[] { "changed.txt", "deleted.txt", "old name.txt" })
        {
            repository.Write($"{folder}/{name}", $"{name}\nsome text\nmore text\n");
        }

        repository.Commit();
        File.Delete(Path.Combine(repository.Root, folder, "deleted.txt"));
        _ = repository.Git("mv", $"{folder}/old name.txt", "new name.txt");
        repository.Write($"{folder}/changed.txt", "x");
        repository.Write("new.txt", "x");
        _ = repository.Git("checkout", "-q", "--detach");

        Open(repository);
        MoveTo(60, FirstFile + 40);

        Assert.That(Changes.Status!.Files.Select(f => f.Kind).Distinct().Count(), Is.EqualTo(4));
    }

    [Test]
    public void Drop_FolderOnTheWindow_OpensItsRepository()
    {
        using var repository = WithFiles(1);

        _ = SendMessageW(Handle, WmDropFiles, Dropped(Path.Combine(repository.Root, "file 00.txt")), 0);
        PumpUntil(() => Changes.Status != null);

        Assert.That(Changes.Status!.Files, Has.Count.EqualTo(1));
    }

    // Down a column that crosses every field, until it is done.
    private void ClickDown(Func<bool> done)
    {
        _ = GetClientRect(Handle, out var client);
        for (var y = 200; !done() && y < 600; y += 6)
        {
            ClickAt((client.Right / Scale / 2) - 160, y);
        }
    }

    private void Post(params nint[] keys)
    {
        foreach (var key in keys)
        {
            _ = PostMessageW(Handle, WmKeyDown, key, 0);
        }
    }

    // The menu takes the keys that wait already.
    private void ChooseFromMenu(float x, float y, params nint[] keys)
    {
        var at = Client(x, y);
        _ = PixelAt(at);
        Post([.. keys, KeyEnter]);
        _ = SendMessageW(Handle, WmRightUp, 0, (at.Y << 16) | at.X);
    }

    // As Windows hands it over: where the names start, 12 bytes nobody needs here, that they are Unicode, and the names. The window frees it.
    private static nint Dropped(string path)
    {
        const int Header = 20;
        const uint ZeroInitialized = 0x40;
        var drop = GlobalAlloc(ZeroInitialized, (nuint)(Header + ((path.Length + 2) * sizeof(char))));
        Marshal.WriteInt32(drop, Header);
        Marshal.WriteInt32(drop, Header - sizeof(int), 1);
        Marshal.Copy(path.ToCharArray(), 0, drop + Header, path.Length);
        return drop;
    }
}