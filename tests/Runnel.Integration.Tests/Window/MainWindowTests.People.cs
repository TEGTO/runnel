using Runnel.Changes;
using Runnel.Git;
using Runnel.Integration.Tests.Git;
using Runnel.Integration.Tests.Native;
using Runnel.People;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Window;
using System.Collections.Concurrent;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private static readonly Person Ada = new("Ada Lovelace", "ada@example.com");

    [Test]
    public void CoAuthor_ChosenFromTheHistory_StandsInTheCommitAndIsGoneAfterwards()
    {
        using var repository = WithAda();
        Open(repository);
        PumpUntil(() => Panel.Author != null);

        _window.AskForCoAuthor();
        PumpUntil(() => _window.Popup is CoAuthorPopup { Rows.Count: 1 });
        var popup = (CoAuthorPopup)_window.Popup!;
        popup.Edit.Text = "LOVE";
        var offered = popup.Rows[0];
        SendToField(popup.Edit, KeyEnter);
        _ = PixelAt(Client(1, 1));
        Panel.Summary.Text = "together";
        Press(KeyEnter, KeyControl);
        PumpUntil(() => Changes.Last?.Summary == "together" && !Changes.IsBusy);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((offered, Panel.Author, Panel.CoAuthors.Count), Is.EqualTo((Ada, new Person("Test", "test@example.com"), 0)));
            Assert.That(repository.Git("log", "-1", "--format=%B").Trim(), Is.EqualTo($"together\n\nCo-Authored-By: {Ada}"));
        }
    }

    [Test]
    public void CoAuthor_NotInTheHistory_CanBeTyped()
    {
        using var repository = WithIdentity(1);
        Open(repository);

        _window.AskForCoAuthor();
        var popup = (CoAuthorPopup)_window.Popup!;
        popup.Edit.Text = "nobody";
        SendToField(popup.Edit, KeyEnter);
        _window.AskForCoAuthor();
        popup = (CoAuthorPopup)_window.Popup!;
        popup.Edit.Text = "New One <new@example.com>";
        SendToField(popup.Edit, KeyEnter);

        _ = PixelAt(Client(1, 1));
        Panel.Summary.Text = "together";
        Press(KeyEnter, KeyControl);
        PumpUntil(() => Changes.Last?.Summary == "together" && !Changes.IsBusy);

        Assert.That(repository.Git("log", "-1", "--format=%b").Trim(), Is.EqualTo("Co-Authored-By: nobody <>\nCo-Authored-By: New One <new@example.com>"));
    }

    [Test]
    public void CoAuthors_OtherRepositoryAndUndo_AreKept()
    {
        using var first = WithAda();
        using var second = WithIdentity(1);
        Open(first);
        Panel.AddCoAuthors([Ada]);
        Open(second);
        var other = Panel.CoAuthors.Count;
        Open(first);
        var back = Panel.CoAuthors.Single();
        Panel.Summary.Text = "together";
        Press(KeyEnter, KeyControl);
        PumpUntil(() => Changes.Last?.Summary == "together" && !Changes.IsBusy);
        _window.ToggleAmend();
        var amended = new Draft(Panel.Summary.Text, Panel.Description.Text, string.Join('\n', Panel.CoAuthors));
        _window.ToggleAmend();

        Assert.That((other, back, amended, Panel.CoAuthors.Count), Is.EqualTo((0, Ada, new Draft("together", string.Empty, Ada.ToString()), 0)));
    }

    [Test]
    public void CoAuthors_ButtonsInThePanel_RemoveThem()
    {
        using var repository = WithIdentity(1);
        Open(repository);
        Panel.AddCoAuthors([Ada, new Person("Bob", "bob@example.com")]);
        _ = PixelAt(Client(1, 1));

        // The cross of the first one, by keyboard: after the description comes the button for all of them.
        Panel.Description.Focus();
        SendToField(Panel.Description, KeyTab);
        _ = PixelAt(Client(1, 1));
        Press(KeyTab);
        Press(KeyEnter);
        var left = Panel.CoAuthors.Single().Name;
        _ = PixelAt(Client(1, 1));
        Panel.Description.Focus();
        SendToField(Panel.Description, KeyTab);
        Press(KeyEnter);

        Assert.That((left, Panel.CoAuthors.Count), Is.EqualTo(("Bob", 0)));
    }

    [Test]
    public void CoAuthors_ButtonPressed_OpensAFieldThatStays()
    {
        using var repository = WithAda();
        Open(repository);
        PumpUntil(() => Panel.Author != null);
        _ = PixelAt(Client(1, 1));
        var before = Panel.DescriptionPlace;

        PressToggle();
        PumpUntil(() => _window.Popup is CoAuthorPopup { Rows.Count: 1 });
        var isTyping = ((CoAuthorPopup)_window.Popup!).Edit.HasFocus;
        SendToField(((CoAuthorPopup)_window.Popup).Edit, KeyEscape);
        _ = PixelAt(Client(1, 1));
        var place = Panel.CoAuthorPlace;
        var isAbove = Panel.DescriptionPlace.Bottom < place.Top && Panel.DescriptionPlace.Y < before.Y;
        ClickAt((place.X + 10) / Scale, (place.Y + 10) / Scale);
        var isOpenAgain = _window.Popup is CoAuthorPopup;
        SendToField(((CoAuthorPopup)_window.Popup!).Edit, KeyEscape);
        PressToggle();
        _ = PixelAt(Client(1, 1));

        Assert.That((isTyping, isAbove, isOpenAgain, _window.Popup, Panel.DescriptionPlace), Is.EqualTo((true, true, true, (Popup?)null, before)));

        void PressToggle()
        {
            _ = PixelAt(Client(1, 1));
            Panel.Description.Focus();
            SendToField(Panel.Description, KeyTab);
            Press(KeyEnter);
        }
    }

    [Test]
    public void CoAuthors_VeryMany_LeaveRoomForTheFiles()
    {
        using var repository = WithIdentity(1);
        Open(repository);

        Panel.AddCoAuthors(Enumerable.Range(0, 12).Select(i => new Person($"Somebody With A Name {i}", $"p{i}@example.com")));
        _ = PixelAt(Client(1, 1));
        var few = Panel.DescriptionPlace;
        Panel.AddCoAuthors(Enumerable.Range(12, 30).Select(i => new Person($"Somebody With A Name {i}", $"p{i}@example.com")));
        _ = PixelAt(Client(1, 1));

        Assert.That((Panel.DescriptionPlace, Panel.CoAuthors.Count), Is.EqualTo((few, 42)));
    }

    [Test]
    public void Description_ClickedBelowTheText_LeavesTheCursorWhereItWas()
    {
        using var repository = WithIdentity(1);
        Open(repository);
        Panel.Description.Text = "My text";
        _ = PixelAt(Client(1, 1));
        Panel.Description.Focus();
        SendToField(Panel.Description, KeyEnd);
        Panel.Summary.Focus();

        var at = Panel.DescriptionPlace;
        ClickAt((at.Right - 20) / Scale, (at.Bottom - 10) / Scale);
        _ = SendMessageW(HandleOf(Panel.Description), WmChar, 'Q', 0);

        Assert.That(Panel.Description.Text, Is.EqualTo("My textQ"));
    }

    [Test]
    public void Pictures_OfTheHost_ReplaceTheInitials()
    {
        using var repository = WithAda();
        _ = repository.Git("remote", "add", "origin", "git@git.example:team/x.git");
        var asked = new ConcurrentBag<(string, string?, PictureSource)>();
        var red = Convert.FromBase64String(PictureDecoderTests.Red);
        _window.Dispose();
        _window = new MainWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place, Pictures = PictureSource.Host }, new WindowServices(_ => { }, new RepositoryBook([], _ => { }), new GitRunner(GitExecutable.Find()!))
        {
            FindPicture = (address, host, source) =>
            {
                asked.Add((address, host, source));
                return address == Ada.Address ? red : [];
            },
        });
        _window.Show();

        OpenHistory(repository);
        // Of the first row, in its lower line.
        PumpUntil(() => PixelAt(Client(18, FirstCommit + 34)) == 0xC81E3C);

        Assert.That(asked, Is.EquivalentTo([(Ada.Address, "git.example", PictureSource.Host), ("test@example.com", "git.example", PictureSource.Host)]));
    }

    // Something to commit, after a commit of hers.
    private static TestRepository WithAda()
    {
        var repository = WithIdentity(1);
        _ = repository.Git("add", ".");
        _ = repository.Git("commit", "-q", "-m", "hers", $"--author={Ada}");
        repository.Write("new.txt", "x");
        return repository;
    }
}