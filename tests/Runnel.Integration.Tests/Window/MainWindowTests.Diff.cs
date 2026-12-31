using Runnel.Diff;
using Runnel.Git;
using Runnel.Window;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private const uint WmMouseSideways = 0x020E;

    [Test]
    public void DiffOptions_Chosen_ChangeTheDiffAndAreSaved()
    {
        using var repository = WithIdentity(1);
        repository.Write("file 00.txt", "one\n");
        repository.Commit();
        repository.Write("file 00.txt", "  one\n");
        Open(repository);
        _ = PixelAt(Client(1, 1));
        _ = GetClientRect(Handle, out var client);

        ClickAt((client.Right / Scale) - 45, 28 + 50 + 15);
        var popup = _window.Popup;
        // The first is about whitespace, the third is split.
        Press(KeyDown);
        Press(KeySpace);
        Press(KeyDown);
        Press(KeyDown);
        Press(KeySpace);
        PumpUntil(() => Changes.Diff.Diff?.Note != null);
        Press(KeyEscape);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(popup, Is.TypeOf<DiffOptionsPopup>());
            Assert.That(_window.Popup, Is.Null);
            Assert.That(Changes.Diff.Diff!.Note, Does.Contain("Only whitespace"));
            Assert.That(_saved!.Diff, Is.EqualTo(new DiffOptions { IsSplit = true, HidesWhitespace = true }));
        }
    }

    [Test]
    public void Numbers_WhileWhitespaceIsHidden_OfferToShowIt()
    {
        using var repository = WithIdentity(1);
        repository.Write("file 00.txt", "one\n");
        repository.Commit();
        repository.Write("file 00.txt", "two\n");
        using var window = new MainWindow(new Runnel.Settings.AppSettings { FetchMinutes = 0, Window = Place, Diff = new DiffOptions { HidesWhitespace = true } }, new WindowServices(s => _saved = s, _book, new GitRunner(GitExecutable.Find()!)));
        window.Show();
        window.Open(repository.Root, Started(repository));
        PumpUntil(() => window.Changes!.Diff.Diff != null);
        _ = SendMessageW(HandleOf(window), WmPaint, 0, 0);

        var at = Client(300, FirstDiffRow + 30);
        _ = SendMessageW(HandleOf(window), WmLeftDown, 1, (at.Y << 16) | at.X);
        var question = window.Popup;
        Send(window, KeyEnter, 0);
        PumpUntil(() => window.Changes!.Diff.Choice != null);

        Assert.That((question is Dialog, _saved!.Diff.HidesWhitespace), Is.EqualTo((true, false)));
    }

    [Test]
    public void CtrlF_InTheChanges_SearchesTheDiff()
    {
        using var repository = WithFiles(1);
        Open(repository);
        _ = PixelAt(Client(1, 1));

        Press('F', KeyControl);
        var search = (DiffSearchPopup)_window.Popup!;
        search.Edit.Text = "150";
        search.TextChanged();
        _ = PixelAt(Client(1, 1));
        var (first, last) = Changes.Diff.Rows.Visible;
        _ = SendMessageW(Handle, WmMouseSideways, 120 << 16, 0);
        SendToField(search.Edit, KeyEnter);
        SendToField(search.Edit, KeyEscape);

        Assert.That((first < 150 && last > 150, _window.Popup), Is.EqualTo((true, (Popup?)null)));
    }

    // Desktop Plus loses the menu of a changed line once the lines above it are shown.
    [TestCase(false)]
    [TestCase(true)]
    public void Discard_ChangedLinesBelowExpandedOnes_StillWorks(bool isWholeFile)
    {
        using var repository = WithIdentity(1);
        var lines = Enumerable.Range(1, 100).Select(i => $"line {i}\n").ToArray();
        var before = string.Concat(lines);
        repository.Write("file 00.txt", before);
        repository.Commit();
        lines[29] = "changed\n";
        repository.Write("file 00.txt", string.Concat(lines));
        Open(repository);
        PumpUntil(() => Changes.Diff.Rows.Count == 1 + 8 + 1);
        _ = PixelAt(Client(1, 1));
        _ = GetClientRect(Handle, out var client);
        if (isWholeFile)
        {
            ClickAt((client.Right / Scale) - 78, 28 + 50 + 15);
        }
        else
        {
            ClickAt(300, FirstDiffRow + 10);
        }

        // Lines 7 to 29 or 1 to 29 stand above it now, below the header.
        var row = isWholeFile ? 1 + 29 : 1 + 23;
        Changes.Diff.Rows.ScrollTo(row * Changes.Diff.Rows.RowHeight);
        var top = Changes.Diff.Rows.Top(row) / Scale;
        ChooseFromMenu(257, FirstDiffRow + top + 10, KeyDown);
        var question = _window.Popup is Runnel.Window.Dialog;
        Press(KeyTab, KeyShift);
        _ = PixelAt(Client(1, 1));
        Press(KeyEnter);
        PumpUntil(() => !Changes.IsBusy && File.ReadAllText(Path.Combine(repository.Root, "file 00.txt")) == before);

        Assert.That(question, Is.True);
    }

    [Test]
    public void ShowWholeFile_InTheHeader_ShowsEveryLine()
    {
        using var repository = WithIdentity(1);
        var lines = Enumerable.Range(1, 100).Select(i => $"line {i}\n").ToArray();
        repository.Write("file 00.txt", string.Concat(lines));
        repository.Commit();
        lines[49] = "changed\n";
        repository.Write("file 00.txt", string.Concat(lines));
        Open(repository);
        // With the button for the lines below once the file was read.
        PumpUntil(() => Changes.Diff.Rows.Count == 1 + 8 + 1);
        _ = PixelAt(Client(1, 1));
        _ = GetClientRect(Handle, out var client);

        ClickAt((client.Right / Scale) - 78, 28 + 50 + 15);

        Assert.That((Changes.Diff.IsWholeFile, Changes.Diff.Rows.Count), Is.EqualTo((true, 102)));
    }
}