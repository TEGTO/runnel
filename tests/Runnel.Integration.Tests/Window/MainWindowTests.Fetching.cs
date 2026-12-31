using Runnel.App;
using Runnel.Git;
using Runnel.Integration.Tests.Git;
using Runnel.Remotes;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Tests.Shared;
using Runnel.Window;
using System.Runtime.InteropServices;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private const nuint KeyF11 = 0x7A;

    [Test]
    public void Open_LastFetchIsLongAgo_FetchesInTheBackground()
    {
        using var repository = WithRemote();
        repository.CommitOnRemote("main", "theirs.txt", "x");
        UseWindow(new AppSettings { Theme = Theme.Dark, Window = Place });

        Open(repository, untilDiff: false);
        PumpUntil(() => _window.NextStep?.Action == SyncAction.Pull);

        Assert.That((_window.IsFetching, _window.Popup), Is.EqualTo((false, (Popup?)null)));
    }

    [Test]
    public void Open_RemoteDoesNotAnswer_OnlyNotesItAndTriesNoMore()
    {
        using var repository = WithRemote();
        _ = repository.Git("remote", "set-url", "origin", $"{repository.Root}-gone");
        UseWindow(new AppSettings { Theme = Theme.Dark, Window = Place });

        Open(repository, untilDiff: false);
        PumpUntil(() => _window.NextStep is { } step && step.Description.StartsWith("Fetch failed", StringComparison.Ordinal) && !_window.IsFetching);
        _ = SendMessageW(Handle, WmActivateApp, 1, 0);
        _ = SendMessageW(Handle, WmTimer, 4, 0);

        Assert.That((_window.IsFetching, _window.Popup), Is.EqualTo((false, (Popup?)null)));
    }

    [Test]
    public void Fetch_FailsLater_KeepsTheTimeOfTheLastGoodOne()
    {
        using var repository = WithRemote();
        _ = repository.Git("fetch", "-q");
        File.SetLastWriteTime(Path.Combine(repository.Root, ".git", "FETCH_HEAD"), DateTime.Now.AddHours(-3));
        Open(repository, untilDiff: false);
        PumpUntil(() => _window.NextStep != null);
        _ = repository.Git("remote", "set-url", "origin", $"{repository.Root}-gone");

        FocusLastStop();
        Press(KeyEnter);
        PumpUntil(() => _window.Popup is Dialog && File.ReadAllText(Path.Combine(repository.Root, ".git", "FETCH_HEAD")).Length == 0);
        Press(KeyEscape);
        repository.Write("another.txt", "x");
        _ = SendMessageW(Handle, WmActivateApp, 1, 0);
        PumpUntil(() => Changes.Status!.Files.Count == 1);

        Assert.That(_window.NextStep!.Description, Is.EqualTo("Last fetched 3 hours ago"));
    }

    [Test]
    public void PullAll_FromTheList_PullsWhatItCanAndTellsTheRest()
    {
        using var behind = WithRemote();
        using var changed = WithRemote();
        using var alone = WithBranches();
        behind.CommitOnRemote("main", "theirs.txt", "x");
        changed.CommitOnRemote("main", "theirs.txt", "x");
        changed.Write("mine.txt", "x");
        _book.Add([new Repository(changed.Root), new Repository(alone.Root)]);
        OpenBranches(behind);
        ClickAt(100, 50);
        _ = PixelAt(Client(1, 1));

        ClickAt(60, 100);
        PumpUntil(() => _window.Notice?.Link != null);
        var said = _window.Notice!.Text;
        _window.Notice.Link!.Value.Click();
        var lines = ((PullSummary)Dialog.Fields[0]).Lines.Select(l => l.Text ?? l.Title).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(said, Is.EqualTo("Pulled 1 of 3 repositories."));
            Assert.That(lines, Is.EqualTo(["Pulled (1)", "1 commit", "Skipped (2)", "it has local changes", "it has no remote"]));
            Assert.That((File.Exists(Path.Combine(behind.Root, "theirs.txt")), File.Exists(Path.Combine(changed.Root, "theirs.txt")), _window.Notice), Is.EqualTo((true, false, (Notice?)null)));
        }
    }

    [Test]
    public void RepositoryList_Opened_ReadsHowTheRepositoriesAre()
    {
        using var repository = WithBranches();
        using var other = WithFiles(3);
        _book.Add([new Repository(other.Root)]);
        OpenBranches(repository);

        ClickAt(100, 50);
        var popup = (RepositoryPopup)_window.Popup!;
        PumpUntil(() => popup.States.Count == 2);
        _ = PixelAt(Client(1, 1));

        Assert.That((popup.States[repository.Root], popup.States[other.Root].Changes), Is.EqualTo((new RepositoryState("main", 0, 0, 0), 3)));
    }

    [Test]
    public void Options_ChangedOnSeveralPages_AreSaved()
    {
        using var folder = new TempFolder();
        var config = folder.Write("gitconfig", "[user]\n\tname = Before\n"u8.ToArray());
        var before = Environment.GetEnvironmentVariable("GIT_CONFIG_GLOBAL");
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", config);
        try
        {
            UseWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place });
        }
        finally
        {
            Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", before);
        }

        ClickAt(50, 14);
        Press('O');
        _ = PixelAt(Client(1, 1));
        Press(KeyTab);
        Press(KeyTab);
        Press(KeyDown);
        var terminal = ((SelectField)Dialog.Fields[1]).Value;
        Press(KeyTab, KeyShift);
        Press(KeyTab, KeyShift);
        Press(KeyDown);
        _ = PixelAt(Client(1, 1));
        var name = (TextField)Dialog.Fields[1];
        PumpUntil(() => name.Value == "Before");
        name.Value = "After";
        for (var i = 0; i < 3; i++)
        {
            ((SelectField)Dialog.Fields[3]).Key((int)KeyDown);
        }

        ((SelectField)Dialog.Fields[4]).Key((int)KeyDown);
        SendToField(name.Edit!, KeyEnter);
        PumpUntil(() => File.ReadAllText(config).Contains("After", StringComparison.Ordinal));

        Assert.That((terminal, _saved!.Terminal, _saved.FetchMinutes, _saved.UpdatesByRebase, _saved.Editor), Is.EqualTo(("Command Prompt", Terminal.CommandPrompt, 30, true, (string?)null)));
    }

    [Test]
    public void RepositoryOptions_AnotherEditor_IsKeptForThisOne()
    {
        using var repository = WithBranches();
        OpenBranches(repository);

        Shortcut((char)0xBC, KeyControl, KeyShift);
        Press(KeyDown);
        Press(KeyEnter);

        Assert.That((_window.Popup, _book.Find(repository.Root)!.Editor), Is.EqualTo(((Popup?)null, "default program")));
    }

    [Test]
    public void UpdateFromDefault_ByRebase_MovesTheCommits()
    {
        using var repository = WithBranches(diverge: true, isDifferentFile: true);
        _ = repository.Git("switch", "-q", "topic");
        UseWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place, UpdatesByRebase = true });
        OpenBranches(repository);

        Shortcut('U', KeyControl, KeyShift);
        PumpUntil(() => repository.Git("merge-base", "main", "topic") == repository.Git("rev-parse", "main"));

        Assert.That(repository.Git("rev-list", "--merges", "--count", "topic").Trim(), Is.EqualTo("0"));
    }

    [Test]
    public void UpdateFromDefault_ByRebaseOfAPushedBranch_AsksFirst()
    {
        using var repository = WithRemote();
        _ = repository.Git("switch", "-q", "topic");
        _ = repository.Git("push", "-q", "-u", "origin", "topic");
        var head = repository.Git("rev-parse", "topic");
        UseWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place, UpdatesByRebase = true });
        OpenBranches(repository);

        Shortcut('U', KeyControl, KeyShift);

        Assert.That((((Dialog?)_window.Popup)?.Title, repository.Git("rev-parse", "topic")), Is.EqualTo(("Rebase topic", head)));
    }

    [Test]
    public void Options_BackOnAPage_ItsFieldsAreThereAgain()
    {
        ClickAt(50, 14);
        Press('O');
        Press(KeyDown);
        _ = PixelAt(Client(1, 1));
        var name = HandleOf(((TextField)Dialog.Fields[1]).Edit!);
        Press(KeyDown);
        var whileAway = IsWindowVisible(name);
        Press(KeyUp);

        Assert.That((whileAway, IsWindowVisible(name)), Is.EqualTo((false, true)));
    }

    [Test]
    public void Options_OtherInterval_IsKept()
    {
        UseWindow(new AppSettings { FetchMinutes = 20, Theme = Theme.Dark, Window = Place });

        ClickAt(50, 14);
        Press('O');
        Press(KeyDown);
        _ = ((SelectField)Dialog.Fields[4]).Key((int)KeyDown);
        Press(KeyEnter);

        Assert.That((_saved!.FetchMinutes, _saved.UpdatesByRebase), Is.EqualTo((20, true)));
    }

    [Test]
    public void OpenInEditor_ProgramIsGone_SaysSo()
    {
        using var repository = WithBranches();
        UseWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place, Editor = Path.Combine(repository.Root, "gone.exe") });
        OpenBranches(repository);

        Shortcut('A', KeyControl, KeyShift);

        Assert.That(Dialog.Title, Is.EqualTo("The editor was not found"));
    }

    [Test]
    public void PullAll_RemoteIsGone_IsNotedAndStopsNothingElse()
    {
        using var repository = WithRemote();
        _ = repository.Git("remote", "set-url", "origin", $"{repository.Root}-gone");
        OpenBranches(repository);

        _window.PullRepositories(_book.All);
        PumpUntil(() => _window.Notice?.Link != null && _window.NextStep!.Description.StartsWith("Fetch failed", StringComparison.Ordinal));

        Assert.That(_window.Notice!.Text, Is.EqualTo("Pulled 0 of 1 repository, 1 failed."));
    }

    [Test]
    public void PullAll_StoppedAtOnce_EndsWithoutPulling()
    {
        using var repository = WithRemote();
        repository.CommitOnRemote("main", "theirs.txt", "x");
        OpenBranches(repository);

        _window.PullRepositories(_book.All);
        ClickAt(100, 50);
        _ = PixelAt(Client(1, 1));
        ClickAt(60, 100);
        PumpUntil(() => _window.Notice?.Link != null);

        Assert.That((_window.Notice!.Text, File.Exists(Path.Combine(repository.Root, "theirs.txt"))), Is.EqualTo(("Pulled 0 of 1 repository.", false)));
    }

    [Test]
    public void FullScreen_TwiceF11_ReturnsToTheSamePlace()
    {
        _ = GetClientRect(Handle, out var before);
        Press((nint)KeyF11);
        _ = GetClientRect(Handle, out var full);
        var caption = Hit(600, 14);
        _ = PixelAt(Client(1, 1));
        Press((nint)KeyF11);
        _ = GetClientRect(Handle, out var after);
        _ = SendMessageW(Handle, WmClose, 0, 0);

        Assert.That((full.Right > before.Right, caption, after, _saved), Is.EqualTo((true, (nint)1, before, (AppSettings?)null)));
    }

    private void UseWindow(AppSettings settings)
    {
        _window.Dispose();
        _window = new MainWindow(settings, new WindowServices(changed => _saved = changed, _book, new GitRunner(GitExecutable.Find()!)));
        _window.Show();
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    private static TestRepository WithRemote()
    {
        var repository = WithBranches();
        _ = repository.AddRemote();
        _ = repository.Git("push", "-q", "-u", "origin", "main");
        return repository;
    }
}