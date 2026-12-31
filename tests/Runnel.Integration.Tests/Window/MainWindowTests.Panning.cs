using Runnel.Diff;
using Runnel.Integration.Tests.Git;
using Runnel.Repositories;
using Runnel.Settings;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private const uint WmMiddleDown = 0x0207;
    private const uint WmMiddleUp = 0x0208;

    [Test]
    public void MiddleButton_Click_ScrollsUntilTheNextClickAndChoosesNothing()
    {
        using var repository = WithFiles(100);
        Open(repository);
        _ = PixelAt(Client(1, 1));
        var selected = Changes.Selected;

        Middle(WmMiddleDown, 60, 300);
        Middle(WmMiddleUp, 60, 300);
        var isKept = _window.IsPanning;
        PanTo(60, 400);
        PumpUntil(() => Changes.Files.Y > 20);
        PanTo(60, 150);
        PumpUntil(() => Changes.Files.Y < 1);
        ClickAt(60, 400);

        Assert.That((isKept, _window.IsPanning, _window.IsGliding, Changes.Selected), Is.EqualTo((true, false, false, selected)));
    }

    [Test]
    public void MiddleButton_HeldAndReleasedElsewhere_Stops()
    {
        using var repository = WithFiles(100);
        Open(repository);
        _ = PixelAt(Client(1, 1));

        Middle(WmMiddleDown, 60, 300);
        PanTo(60, 420);
        PumpUntil(() => Changes.Files.Y > 0);
        Middle(WmMiddleUp, 60, 420);

        Assert.That(_window.IsPanning, Is.False);
    }

    [Test]
    public void MiddleButton_ListThatFits_DoesNothing()
    {
        using var repository = WithFiles(2);
        Open(repository);
        _ = PixelAt(Client(1, 1));

        Middle(WmMiddleDown, 60, 300);

        Assert.That(_window.IsPanning, Is.False);
    }

    [Test]
    public void MiddleButton_OverLongLines_ScrollsSidewaysToo()
    {
        using var repository = new TestRepository();
        repository.Write("a.txt", string.Concat(Enumerable.Repeat(new string('x', 900) + "\n", 200)));
        UseWindow(new AppSettings { FetchMinutes = 0, Window = Place, Diff = new DiffOptions { WrapsLines = false } });
        Open(repository);
        PumpUntil(() => Changes.Diff.Rows.Count > 100);
        _ = PixelAt(Client(1, 1));
        uint[] before = [.. Row(200)];

        Middle(WmMiddleDown, 500, 300);
        PanTo(620, 300);
        PumpUntil(() => !Row(200).SequenceEqual(before));

        Assert.That((_window.IsPanning, Changes.Diff.Rows.Y), Is.EqualTo((true, 0.0)));
    }

    [Test]
    public void MiddleButton_InTheListOfRepositories_EscapeEndsItAndLeavesTheListOpen()
    {
        _book.Add(Enumerable.Range(0, 100).Select(i => new Repository($@"C:\r\r{i:00}")));
        ClickAt(100, 50);
        var popup = (RepositoryPopup)_window.Popup!;
        _ = PixelAt(Client(1, 1));

        Middle(WmMiddleDown, 100, 300);
        PanTo(100, 420);
        PumpUntil(() => popup.Scrolled!.Y > 0);
        Press((int)KeyEscape);

        Assert.That((_window.IsPanning, _window.Popup, popup.Edit.HasFocus), Is.EqualTo((false, popup, true)));
    }

    private void Middle(uint message, float x, float y) => _ = SendMessageW(Handle, message, 0, Packed(x, y));

    private void PanTo(float x, float y) => _ = SendMessageW(Handle, WmMouseMove, 0, Packed(x, y));
}