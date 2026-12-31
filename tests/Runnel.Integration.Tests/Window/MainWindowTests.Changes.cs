using Runnel.Changes;
using Runnel.Diff;
using Runnel.Git;
using Runnel.Integration.Tests.Git;
using Runnel.Window;
using System.Diagnostics;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private const uint WmActivateApp = 0x001C;
    private const uint WmKeyDown = 0x0100;
    private const uint WmLeftDown = 0x0201;
    private const uint WmMouseWheel = 0x020A;
    private const uint WmLeftUp = 0x0202;
    private const float FirstFile = 28 + 50 + 29 + 61;
    private const nint KeyPageDown = 0x22;
    private const nint KeyEnd = 0x23;
    private const nint KeyHome = 0x24;
    private const nint KeyUp = 0x26;
    private const nint KeyDown = 0x28;

    private ChangesView Changes => _window.Changes;

    [Test]
    public void Open_RepositoryWithChanges_ShowsTheFirstFileAndItsDiff()
    {
        using var repository = WithFiles(3);

        Open(repository);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Changes.Status!.Files, Has.Count.EqualTo(3));
            Assert.That(Changes.Selected!.Path, Is.EqualTo("file 00.txt"));
            Assert.That(Changes.Diff.Diff!.Lines, Has.Count.EqualTo(201));
            Assert.That(PixelAt(Client(5, FirstFile + 5)), Is.EqualTo(Palette.Dark.Selected & 0xFFFFFF));
            Assert.That(PixelAt(Client(700, 28 + 50 + 30 + 25)), Is.EqualTo(Palette.Dark.Added.Background & 0xFFFFFF));
            Assert.That(_saved!.Repository, Is.EqualTo(repository.Root));
            Assert.That(_book.Find(repository.Root)!.OpenedAt, Is.Positive);
        }
    }

    [Test]
    public void Keys_InTheList_SelectFilesAndStopAtItsEnds()
    {
        using var repository = WithFiles(40);
        Open(repository);

        Press(KeyUp);
        var first = Changes.Selected!.Path;
        for (var i = 0; i < 50; i++)
        {
            Press(KeyDown);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo("file 00.txt"));
            Assert.That(Changes.Selected.Path, Is.EqualTo("file 39.txt"));
            Assert.That(Changes.Files.Visible.Last, Is.EqualTo(39));
        }
    }

    [Test]
    public void List_EndHomeAndPages_MoveTheSelection()
    {
        using var repository = WithFiles(100);
        Open(repository);
        _ = PixelAt(Client(1, 1));

        List<string> selected = [];
        foreach (var key in new[] { KeyEnd, KeyHome, KeyPageDown })
        {
            Press(key);
            selected.Add(Changes.Selected!.Path);
        }

        Assert.That((selected[0], selected[1], string.CompareOrdinal(selected[2], "file 05.txt") > 0), Is.EqualTo(("file 99.txt", "file 00.txt", true)));
    }

    [Test]
    public void KeysAndWheel_OverTheDiff_ScrollIt()
    {
        using var repository = WithFiles(1);
        Open(repository);
        _ = PixelAt(Client(1, 1));
        var rows = Changes.Diff.Rows;
        FocusDiff(Changes.Diff);

        Press(KeyPageDown);
        var page = rows.Y;
        Press(KeyEnd);
        var last = rows.Visible.Last;
        Press(KeyHome);
        Wheel(-120, 600, 300);

        Assert.That((page, last, rows.Y), Is.EqualTo(((double)rows.View, 200, (double)_window.PixelsPerNotch)));
    }

    [Test]
    public void Click_OnAFile_SelectsItAndShowsItsDiff()
    {
        using var repository = WithFiles(3);
        Open(repository);
        _ = PixelAt(Client(1, 1));

        ClickAt(50, FirstFile + 29 + 10);
        PumpUntil(() => Changes.Diff.Diff != null);

        Assert.That(Changes.Selected!.Path, Is.EqualTo("file 01.txt"));
    }

    [Test]
    public void Activated_FilesChangedInTheMeantime_KeepsTheSelectedFile()
    {
        using var repository = WithFiles(3);
        Open(repository);
        Press(KeyDown);
        repository.Write("a new one.txt", "x");

        _ = SendMessageW(Handle, WmActivateApp, 1, 0);
        PumpUntil(() => Changes.Status!.Files.Count == 4);

        Assert.That(Changes.Selected!.Path, Is.EqualTo("file 01.txt"));
    }

    [Test]
    public void Open_NoChanges_ShowsNoFile()
    {
        using var repository = new TestRepository();

        Open(repository, untilDiff: false);

        Assert.That((Changes.Status!.Files.Count, Changes.Selected, Changes.Diff.Diff), Is.EqualTo((0, (ChangedFile?)null, (Runnel.Diff.FileDiff?)null)));
    }

    [Test]
    public void Open_BrokenRepository_ShowsWhatGitSays()
    {
        using var repository = new TestRepository();
        repository.Write(".git/HEAD", "nonsense");

        _window.Open(repository.Root, Started(repository));
        PumpUntil(() => _window.Problem != null);

        Assert.That(_window.Problem, Is.EqualTo($"Can't read \"{Path.GetFileName(repository.Root)}\""));
    }

    private static TestRepository WithFiles(int count)
    {
        var repository = new TestRepository();
        for (var i = 0; i < count; i++)
        {
            repository.Write($"file {i:00}.txt", string.Concat(Enumerable.Range(0, 200).Select(line => $"\tline {line}\n")));
        }

        return repository;
    }

    private static RepositoryWorker Started(TestRepository repository)
    {
        var worker = new RepositoryWorker(new GitRunner(GitExecutable.Find()!), repository.Root);
        worker.Refresh();
        return worker;
    }

    private void Open(TestRepository repository, bool untilDiff = true)
    {
        _window.Open(repository.Root, Started(repository));
        PumpUntil(() => untilDiff ? Changes.Diff.Diff != null : Changes.Status != null);
        Pump();
    }

    private void ClickAt(float x, float y)
    {
        var at = Client(x, y);
        _ = PixelAt(at);
        _ = SendMessageW(Handle, WmLeftDown, 1, (at.Y << 16) | at.X);
        _ = SendMessageW(Handle, WmLeftUp, 0, (at.Y << 16) | at.X);
        _ = PixelAt(at);
    }

    // Tab goes there from the list backwards, past the toolbar.
    private void FocusDiff(DiffView diff)
    {
        for (var i = 0; i < 20 && !diff.HasFocus; i++)
        {
            Press(KeyTab, KeyShift);
            _ = PixelAt(Client(1, 1));
        }

        Assert.That(diff.HasFocus);
    }

    private void Press(nint key) => _ = SendMessageW(Handle, WmKeyDown, key, 0);

    private void Wheel(int delta, float x, float y)
    {
        var at = Client(x, y);
        var point = new ScreenPoint(at.X, at.Y);
        _ = ClientToScreen(Handle, ref point);
        _ = SendMessageW(Handle, WmMouseWheel, delta << 16, (point.Y << 16) | (point.X & 0xFFFF));
        PumpUntil(() => !_window.IsGliding);
    }

    private System.Drawing.Point Client(float x, float y) => new((int)(x * Scale), (int)(y * Scale));

    private static void PumpUntil(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(15)));
            Pump();
            Thread.Sleep(1);
        }
    }
}