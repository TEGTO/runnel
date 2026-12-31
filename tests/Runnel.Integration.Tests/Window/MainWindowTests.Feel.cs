using Runnel.Git;
using Runnel.People;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Window;

namespace Runnel.Integration.Tests.Window;

// The small things that make it feel like Desktop Plus.
public sealed partial class MainWindowTests
{
    private const uint WmActivate = 0x0006;

    [Test]
    public void Dialog_ClickBeside_ClosesIt()
    {
        Shortcut('N', KeyControl);
        var popup = _window.Popup;

        ClickAt(20, 600);

        Assert.That((popup is Dialog, _window.Popup), Is.EqualTo((true, (Popup?)null)));
    }

    [Test]
    public void Options_ThemeTriedAndCancelled_ComesBack()
    {
        Shortcut((char)0xBC, KeyControl);
        Press(KeyDown);
        Press(KeyDown);
        Press(KeyTab);
        Press(KeyUp);
        var tried = PixelAt(Client(300, 600));
        Press(KeyEscape);

        Assert.That((tried != PixelAt(Client(300, 600)), PixelAt(Client(300, 600)), _saved), Is.EqualTo((true, Palette.Dark.Background & 0xFFFFFF, (AppSettings?)null)));
    }

    [Test]
    public void Menu_LetterWithControl_IsTheShortcut()
    {
        ClickAt(50, 14);

        Shortcut('N', KeyControl);

        Assert.That(Dialog.Title, Is.EqualTo("Create a new repository"));
    }

    [Test]
    public void File_ClickedTwice_IsOpenedInTheEditor()
    {
        using var repository = WithFiles(1);
        UseWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place, Editor = Environment.ProcessPath });
        Open(repository);

        ClickAt(100, FirstFile + 14);
        var once = _opened.Count;
        ClickAt(100, FirstFile + 14);

        Assert.That((once, _opened.Single()), Is.EqualTo((0, Path.Combine(repository.Root, "file 00.txt"))));
    }

    [Test]
    public void RepositoryGroup_Clicked_ClosesAndOpensAgain()
    {
        _book.Add([new Repository(@"C:\r\alpha"), new Repository(@"C:\r\beta")]);
        ClickAt(100, 50);
        var popup = (RepositoryPopup)_window.Popup!;

        ClickAt(100, FirstRepository - 25);
        var closed = popup.Rows.Count;
        ClickAt(100, 50);
        ClickAt(100, 50);
        var again = ((RepositoryPopup)_window.Popup!).Rows.Count;
        ClickAt(100, FirstRepository - 25);

        Assert.That((closed, again, ((RepositoryPopup)_window.Popup!).Rows.Count), Is.EqualTo((1, 1, 3)));
    }

    [Test]
    public void Avatar_Clicked_TellsWhoCommitsAndLeadsToTheOptions()
    {
        using var repository = WithIdentity(1);
        Open(repository);
        PumpUntil(() => Panel.Author != null);
        _ = PixelAt(Client(1, 1));

        var at = Panel.DescriptionPlace;
        ClickAt((at.Left / Scale) + 12, (at.Top / Scale) - 22);
        PumpUntil(() => _window.Popup is AuthorPopup);
        var popup = _window.Popup;
        // To Cancel and back.
        Press(KeyTab);
        Press(KeyTab);
        Press(KeyEnter);

        Assert.That((popup is AuthorPopup, _window.Popup is Dialog), Is.EqualTo((true, true)));
    }

    [Test]
    public void Summary_SidebarMadeWider_ShowsTheBeginningAgain()
    {
        const int CharFromPos = 0xD7;
        using var repository = WithIdentity(1);
        Open(repository);
        // The picture takes some of the width.
        PumpUntil(() => Panel.Author != null);
        _ = PixelAt(Client(1, 1));
        Panel.Summary.Text = "A summary that is rather long for the box";
        Panel.Summary.Focus();
        SendToField(Panel.Summary, KeyEnd);
        nint edit;
        unsafe
        {
            edit = (nint)Panel.Summary.Handle.Value;
        }

        var before = SendMessageW(edit, CharFromPos, 0, 0) & 0xFFFF;
        DragFrom(250, 450, 400);
        _ = PixelAt(Client(1, 1));

        Assert.That((before > 0, SendMessageW(edit, CharFromPos, 0, 0) & 0xFFFF), Is.EqualTo((true, (nint)0)));
    }

    [Test]
    public void Window_LeftAndActivatedAgain_KeepsTheKeyboardInTheField()
    {
        using var repository = WithIdentity(1);
        Open(repository);
        _ = PixelAt(Client(1, 1));
        Panel.Description.Focus();

        _ = SendMessageW(Handle, WmActivate, 0, 0);
        _ = SendMessageW(Handle, WmActivate, 1, 0);

        Assert.That(Panel.Description.HasFocus);
    }

    [Test]
    public void History_ReadAnew_StaysWhereItWasScrolled()
    {
        using var repository = WithCommits(100);
        OpenHistory(repository);
        Wheel(-600, 100, 400);
        var before = History.Rows.Y;
        repository.Write("later.txt", "x");
        repository.Commit();

        _ = SendMessageW(Handle, WmActivateApp, 1, 0);
        PumpUntil(() => History.Commits.Count == 101);

        Assert.That((before, History.Rows.Y), Is.EqualTo(((double)(5 * _window.PixelsPerNotch), before)));
    }

    [Test]
    public void CommitFiles_BorderDraggedAndClickedTwice_AreWiderAndAsBefore()
    {
        using var repository = WithCommits(2);
        OpenHistory(repository);
        _ = PixelAt(Client(1, 1));
        var narrow = History.DiffArea.Left;

        DragFrom(500, 560, 400);
        var wide = History.DiffArea.Left;
        ClickAt(560, 400);
        ClickAt(560, 400);

        Assert.That((wide - narrow, History.DiffArea.Left), Is.EqualTo(((int)(60 * Scale), narrow)));
    }

    [Test]
    public void FetchOthers_RepositoryInTheList_KnowsWhatIsNewThere()
    {
        using var repository = WithBranches();
        using var other = WithRemote();
        other.CommitOnRemote("main", "theirs.txt", "x");
        _book.Add([new Repository(other.Root)]);
        UseWindow(new AppSettings { FetchMinutes = 60, Theme = Theme.Dark, Window = Place });
        OpenBranches(repository);

        _window.FetchOthers();
        PumpUntil(() => other.Git("rev-list", "--count", "main..origin/main").Trim() == "1");
        Pump();
        ClickAt(100, 50);
        var popup = (RepositoryPopup)_window.Popup!;
        PumpUntil(() => popup.States.ContainsKey(other.Root));

        Assert.That(popup.States[other.Root].Behind, Is.EqualTo(1));
    }

    [Test]
    public void RepositorySettings_LocalConfig_IsWrittenOnlyThere()
    {
        using var repository = WithBranches();
        OpenBranches(repository);

        Shortcut((char)0xBC, KeyControl, KeyShift);
        Press(KeyDown);
        var fields = Dialog.Fields;
        ((ChoiceField)fields[0]).Choose(1);
        PumpUntil(() => ((TextField)fields[1]).Value.Length > 0);
        ((TextField)fields[1]).Value = "Somebody Else";
        ((TextField)fields[2]).Value = "else@example.com";
        Press(KeyEnter);
        PumpUntil(() => repository.Git("config", "--local", "--default", "", "user.name").Trim() == "Somebody Else");

        PumpUntil(() => repository.Git("config", "--local", "--default", "", "user.email").Trim() == "else@example.com");
        Assert.That(_window.Popup, Is.Null);
    }

    private void DragFrom(float x, float to, float y)
    {
        var (from, end) = (Client(x, y), Client(to, y));
        _ = SendMessageW(Handle, WmLeftDown, 1, (from.Y << 16) | from.X);
        _ = SendMessageW(Handle, WmMouseMove, 1, (end.Y << 16) | end.X);
        _ = SendMessageW(Handle, WmLeftUp, 0, (end.Y << 16) | end.X);
        _ = PixelAt(Client(1, 1));
    }
}