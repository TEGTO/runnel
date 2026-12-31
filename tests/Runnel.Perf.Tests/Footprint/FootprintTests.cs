using Runnel.Git;
using Runnel.Native;
using Runnel.People;
using Runnel.Repositories;
using Runnel.Settings;
using Runnel.Tests.Shared;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Runnel.Perf.Tests.Footprint;

[Category("Footprint")]
[NonParallelizable]
public sealed partial class FootprintTests
{
    private const long MaxPrivateBytes = 30 * 1024 * 1024;
    private const long MaxExeBytes = 10 * 1024 * 1024;
    private static readonly TimeSpan MaxIdleCpu = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan MaxLaunch = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan MaxOwnTime = TimeSpan.FromMilliseconds(5);
    private static readonly TimeSpan MaxFrame = TimeSpan.FromMilliseconds(16);
    private static readonly TimeSpan IdleWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    private const uint WmKeyDown = 0x0100;
    private const uint WmMouseMove = 0x0200;
    private const uint WmMouseWheel = 0x020A;
    private const nint VkUp = 0x26;
    private const nint VkDown = 0x28;
    private const uint ClientOnlyFullContent = 3;
    private const uint WmNull = 0;
    private const uint WmLeftDown = 0x0201;
    private const nint VkReturn = 0x0D;
    private static readonly TimeSpan MaxSwitch = TimeSpan.FromMilliseconds(50);
    // Of the selected file in the dark and in the light theme, as Windows orders the bytes.
    private static readonly uint[] Selected = [0x564D44, 0xF1EEEB];

    private static readonly uint[] Accent = [0xD66603];
    // Where the first row of either list is.
    private const int FirstFile = 173;
    private const int HistoryRow = 150;
    // Scrolls at once, as a touchpad does. A whole notch is spread over many frames.
    private const int PartOfANotch = -119;
    private const nint PerMonitorV2 = -4;

    private static readonly string[] StatusCommand = ["--no-optional-locks", "status", "--porcelain=v2", "--branch", "--untracked-files=all", "-z"];

    private readonly byte[] _picture = CreatePicture();
    private TempFolder _home = null!;
    private string _exe = null!;
    private string _repository = null!;

    [OneTimeSetUp]
    public void CreateRepository()
    {
        // Otherwise Windows scales the places of clicks once more on their way to Runnel.
        _ = SetProcessDpiAwarenessContext(PerMonitorV2);
        _repository = ReferenceRepository.Create(Path.Combine(RepoRoot(), "artifacts", "reference"));
    }

    [SetUp]
    public void SetUp()
    {
        _exe = Path.Combine(RepoRoot(), "artifacts", "publish", "Runnel.exe");
        Assume.That(File.Exists(_exe), Is.True);
        _home = new TempFolder();
        // Everybody has a picture, which was found already: nothing is looked up while measuring.
        _ = _home.Write("settings.json", "{ \"Pictures\": \"All\" }"u8.ToArray());
        var finder = new PictureFinder(Path.Combine(_home.Path, "pictures"), _ => new WebAnswer(200, _picture));
        foreach (var address in Enumerable.Range(0, ReferenceRepository.Authors).Select(i => $"author{i}@example.com").Append(RunnelProcess.Address))
        {
            _ = finder.Find(address, null, PictureSource.All);
        }
    }

    [TearDown]
    public void TearDown() => _home?.Dispose();

    [Test]
    public void PublishedExe_Size_StaysWithinBudget()
    {
        var size = new FileInfo(_exe).Length;
        TestContext.Out.WriteLine($"exe: {size / 1024.0 / 1024:F1} MB");

        Assert.That(size, Is.LessThanOrEqualTo(MaxExeBytes));
    }

    [Test]
    public async Task RepositoryOpen_MemoryAndIdleCpu_StayWithinBudget()
    {
        using var app = RunnelProcess.Start(_exe, _home, _repository);
        try
        {
            WaitUntil(() => ShowsFiles(app));
            for (var i = 0; i < ReferenceRepository.ChangedFiles; i++)
            {
                _ = SendMessageW(app.MainWindowHandle, WmKeyDown, VkDown, 0);
                await Task.Delay(20);
            }

            // The pictures too.
            OpenHistory(app.MainWindowHandle);
            await Task.Delay(SettleTime);
            for (var i = 0; i < 40; i++)
            {
                _ = SendMessageW(app.MainWindowHandle, WmMouseWheel, PartOfANotch << 16, ScreenPointIn(app.MainWindowHandle, 100, 400));
                await Task.Delay(20);
            }

            await Task.Delay(SettleTime);
            app.Refresh();
            var before = app.TotalProcessorTime;
            await Task.Delay(IdleWindow);
            app.Refresh();
            var used = app.TotalProcessorTime - before;
            await TestContext.Out.WriteLineAsync($"private: {app.PrivateMemorySize64 / 1024.0 / 1024:F1} MB, idle CPU: {used.TotalMilliseconds:F0} ms in {IdleWindow.TotalSeconds:F0} s");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(app.PrivateMemorySize64, Is.LessThanOrEqualTo(MaxPrivateBytes));
                Assert.That(used, Is.LessThanOrEqualTo(MaxIdleCpu));
            }
        }
        finally
        {
            app.Kill();
            await app.WaitForExitAsync();
        }
    }

    [Test]
    public async Task Launch_UntilTheFilesAreVisible_TakesLittleLongerThanGit()
    {
        const int Launches = 9;
        List<double> git = [], runnel = [];
        for (var i = 0; i <= Launches; i++)
        {
            git.Add(Plain(StatusCommand));
            var clock = Stopwatch.StartNew();
            using var app = RunnelProcess.Start(_exe, _home, _repository);
            try
            {
                WaitUntil(() => ShowsFiles(app));
                runnel.Add(clock.Elapsed.TotalMilliseconds);
            }
            finally
            {
                app.Kill();
                await app.WaitForExitAsync();
            }
        }

        var (status, files) = (Median(git.Skip(1)), Median(runnel.Skip(1)));
        await TestContext.Out.WriteLineAsync($"files visible: median {files:F0} ms, git status alone {status:F0} ms");

        Assert.That(files - status, Is.LessThan(MaxLaunch.TotalMilliseconds));
    }

    // With a short command, because the time of a long one varies by more than the budget. What Runnel adds is the same for every command.
    [Test]
    public async Task ReadStatus_ComparedWithPlainGit_AddsAlmostNothing()
    {
        const int Rounds = 80;
        const int WarmUp = 10;
        string[] shortCommand = ["--version"];
        var runner = new GitRunner(GitExecutable.Find()!);
        List<double> added = [], noise = [], parsing = [];
        for (var i = 0; i < Rounds; i++)
        {
            // In turns, so neither always runs first.
            var before = i % 2 == 0 ? Plain(shortCommand) : 0;
            var start = Stopwatch.GetTimestamp();
            _ = await runner.RunAsync(_repository, shortCommand, 1024, default);
            var through = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var plain = i % 2 == 0 ? before : Plain(shortCommand);
            added.Add(through - plain);
            noise.Add(Plain(shortCommand) - plain);
        }

        var status = (await runner.RunAsync(_repository, StatusCommand, int.MaxValue, default)).Text;
        for (var i = 0; i < Rounds; i++)
        {
            var start = Stopwatch.GetTimestamp();
            _ = StatusParser.Parse(status);
            parsing.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        var own = Median(added.Skip(WarmUp)) + Median(parsing.Skip(WarmUp));
        await TestContext.Out.WriteLineAsync($"own time: {own:F1} ms, of it parsing {Median(parsing.Skip(WarmUp)):F2} ms; plain git against itself {Median(noise.Skip(WarmUp)):F1} ms");

        Assert.That(own, Is.LessThan(MaxOwnTime.TotalMilliseconds));
    }

    // Every key selects another file, so Git is running for the diff all the time.
    [Test]
    public Task SelectFiles_WhileGitRuns_EveryFrameStaysWithinBudget() =>
        MeasureFramesAsync("select", (window, i) => SendMessageW(window, WmKeyDown, i / 50 % 2 == 0 ? VkDown : VkUp, 0));

    [Test]
    public Task MoveMouse_OverTheFiles_StaysWithinBudget() =>
        MeasureFramesAsync("mouse", (window, i) =>
        {
            var scale = GetDpiForWindow(window) / 96f;
            _ = SendMessageW(window, WmMouseMove, 0, ((int)((200 + (i % 8 * 29)) * scale) << 16) | (int)(100 * scale));
        });

    [Test]
    public Task ScrollDiff_EveryFrame_StaysWithinBudget() =>
        MeasureFramesAsync("scroll", (window, i) => SendMessageW(window, WmMouseWheel, (i < 200 ? PartOfANotch : -PartOfANotch) << 16, 0));

    // The most there is to draw: both versions, with colours, and words that have changed in every other line.
    [Test]
    public async Task ScrollCode_BesideEachOther_StaysWithinBudget()
    {
        using var folder = new TempFolder();
        _ = _home.Write("settings.json", "{ \"Pictures\": \"None\", \"IsSplit\": true }"u8.ToArray());
        _ = GitCommand.Run(folder.Path, null, "init", "--quiet");
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "Code.cs"), Code("count"));
        _ = GitCommand.Run(folder.Path, null, "add", ".");
        _ = GitCommand.Run(folder.Path, null, "-c", "user.name=Test", "-c", "user.email=nobody@example.com", "commit", "--quiet", "-m", "first");
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "Code.cs"), Code("total"));

        await MeasureFramesAsync("code", (window, i) => SendMessageW(window, WmMouseWheel, (i < 200 ? PartOfANotch : -PartOfANotch) << 16, 0), repository: folder.Path);

        static string Code(string name) => string.Concat(Enumerable.Range(0, 2000).Select(i => $"    public static string Line{i}(int {name}) => {name} > {i} ? \"text {i}\" : string.Empty; // note {i}\n    private readonly int _field{i} = 0x{i:X};\n"));
    }

    // From choosing it in the list until its files are drawn again.
    [Test]
    public async Task SwitchRepository_SeenBefore_ShowsWhatIsKnownWithinBudget()
    {
        const int Switches = 40;
        using var folder = new TempFolder();
        // Sorted after the other one.
        var second = Path.Combine(folder.Path, "zz");
        _ = Directory.CreateDirectory(second);
        _ = GitCommand.Run(second, null, "init", "--quiet");
        await File.WriteAllTextAsync(Path.Combine(second, "new.txt"), "new");
        using var app = RunnelProcess.Start(_exe, _home, _repository);
        try
        {
            WaitUntil(() => ShowsFiles(app));
            using var handOver = RunnelProcess.Start(_exe, _home, second);
            await handOver.WaitForExitAsync();
            var window = app.MainWindowHandle;
            BringToFront(window);
            await Task.Delay(SettleTime);
            var scale = GetDpiForWindow(window) / 96f;
            var times = new List<double>();
            var shown = 0;
            for (var i = 0; i < Switches; i++)
            {
                _ = SendMessageW(window, WmLeftDown, 1, ((int)(50 * scale) << 16) | (int)(100 * scale));
                _ = UpdateWindow(window);
                _ = SendMessageW(window, WmKeyDown, i % 2 == 0 ? VkUp : VkDown, 0);
                times.Add(FrameTime(window, i, (target, _) => SendMessageW(target, WmKeyDown, VkReturn, 0)));
                // Another frame may be due already, such as for the mouse.
                shown += HasFiles(window) ? 1 : 0;
                await Task.Delay(50);
            }

            var sorted = times.Order().ToArray();
            await TestContext.Out.WriteLineAsync($"switch: median {sorted[Switches / 2]:F1} ms, 95% {sorted[Switches * 95 / 100]:F1} ms");

            Assert.That((shown, sorted[Switches * 95 / 100] < MaxSwitch.TotalMilliseconds), Is.EqualTo((Switches, true)));
        }
        finally
        {
            app.Kill();
            await app.WaitForExitAsync();
        }
    }

    [Test]
    public Task ScrollHistory_EveryFrame_StaysWithinBudget() =>
        MeasureFramesAsync("history", (window, _) => SendMessageW(window, WmMouseWheel, PartOfANotch << 16, ScreenPointIn(window, 100, 400)), OpenHistory);

    [Test]
    public async Task ScrollRepositories_EveryFrame_StaysWithinBudget()
    {
        List<Repository> all = [new(_repository), .. Enumerable.Range(0, 200).Select(i => new Repository(Path.Combine(_home.Path, $"repository {i}")))];
        _ = _home.Write("repositories.json", System.Text.Encoding.UTF8.GetBytes(RepositoryBook.Serialize(all)));
        await MeasureFramesAsync("repositories", ScrollList, OpenRepositories);
    }

    // Meanwhile Git tells about one repository after another.
    [Test]
    public async Task ScrollRepositories_JustOpened_StaysWithinBudget()
    {
        using var folder = new TempFolder();
        List<Repository> all = [new(_repository)];
        for (var i = 0; i < 60; i++)
        {
            var path = Path.Combine(folder.Path, $"repository {i}");
            _ = Directory.CreateDirectory(path);
            _ = GitCommand.Run(path, null, "init", "--quiet");
            await File.WriteAllTextAsync(Path.Combine(path, "new.txt"), "new");
            all.Add(new Repository(path));
        }

        _ = _home.Write("repositories.json", System.Text.Encoding.UTF8.GetBytes(RepositoryBook.Serialize(all)));
        await MeasureFramesAsync("repositories just opened", ScrollList, OpenRepositories, settle: TimeSpan.Zero);
    }

    private static void ScrollList(nint window, int i) =>
        SendMessageW(window, WmMouseWheel, (i / 20 % 2 == 0 ? PartOfANotch : -PartOfANotch) << 16, ScreenPointIn(window, 100, 400));

    private static void OpenRepositories(nint window)
    {
        var scale = GetDpiForWindow(window) / 96f;
        _ = SendMessageW(window, WmLeftDown, 1, ((int)(50 * scale) << 16) | (int)(100 * scale));
    }

    // Until the first commits are on screen, beside what Git alone takes for them. The list has a line below every row.
    [Test]
    public async Task OpenHistory_FirstRows_AddLittleToGit()
    {
        const int Rounds = 9;
        List<double> git = [], runnel = [];
        for (var i = 0; i <= Rounds; i++)
        {
            git.Add(Plain(["log", "-z", "--max-count=60", "--format=%H%x00%P%x00%aN%x00%aE%x00%at%x00%D%x00%s", "HEAD"]));
            using var app = RunnelProcess.Start(_exe, _home, _repository);
            try
            {
                WaitUntil(() => ShowsFiles(app));
                BringToFront(app.MainWindowHandle);
                await Task.Delay(300);
                var clock = Stopwatch.StartNew();
                OpenHistory(app.MainWindowHandle);
                WaitUntil(() => Accent.Contains(PixelOf(app.MainWindowHandle, HistoryRow)));
                runnel.Add(clock.Elapsed.TotalMilliseconds);
            }
            finally
            {
                app.Kill();
                await app.WaitForExitAsync();
            }
        }

        var (alone, shown) = (Median(git.Skip(1)), Median(runnel.Skip(1)));
        await TestContext.Out.WriteLineAsync($"history: first rows after {shown:F0} ms, git log alone {alone:F0} ms");

        Assert.That(shown - alone, Is.LessThan(2 * MaxFrame.TotalMilliseconds));
    }

    private static void OpenHistory(nint window)
    {
        var scale = GetDpiForWindow(window) / 96f;
        _ = SendMessageW(window, WmLeftDown, 1, ((int)(93 * scale) << 16) | (int)(186 * scale));
    }

    private static nint ScreenPointIn(nint window, int x, int y)
    {
        var scale = GetDpiForWindow(window) / 96f;
        var at = new Place((int)(x * scale), (int)(y * scale));
        _ = ClientToScreen(window, ref at);
        return (at.Y << 16) | (at.X & 0xFFFF);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessDpiAwarenessContext(nint context);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Place(int X, int Y);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ClientToScreen(nint window, ref Place point);

    private async Task MeasureFramesAsync(string name, Action<nint, int> input, Action<nint>? prepare = null, string? repository = null, TimeSpan? settle = null)
    {
        using var app = RunnelProcess.Start(_exe, _home, repository ?? _repository);
        try
        {
            WaitUntil(() => ShowsFiles(app));
            BringToFront(app.MainWindowHandle);
            prepare?.Invoke(app.MainWindowHandle);
            await Task.Delay(settle ?? SettleTime);
            var frames = Enumerable.Range(0, 400).Select(i => FrameTime(app.MainWindowHandle, i, input)).Order().ToArray();
            var slow = frames[frames.Length * 95 / 100];
            await TestContext.Out.WriteLineAsync($"{name}: median {frames[frames.Length / 2]:F1} ms, 95% {slow:F1} ms, worst {frames[^1]:F1} ms");

            Assert.That(slow, Is.LessThan(MaxFrame.TotalMilliseconds));
        }
        finally
        {
            app.Kill();
            await app.WaitForExitAsync();
        }
    }

    [Test]
    public async Task Launch_UntilTheWindowIsDrawn_StaysWithinBudget()
    {
        const int Launches = 9;
        var times = new List<double>();
        for (var i = 0; i <= Launches; i++)
        {
            var clock = Stopwatch.StartNew();
            using var app = RunnelProcess.Start(_exe, _home);
            try
            {
                WaitUntil(() => IsDrawn(app));

                times.Add(clock.Elapsed.TotalMilliseconds);
            }
            finally
            {
                app.Kill();
                await app.WaitForExitAsync();
            }
        }

        var counted = times.Skip(1).Order().ToArray();
        await TestContext.Out.WriteLineAsync($"window drawn: median {counted[Launches / 2]:F0} ms, worst {counted[^1]:F0} ms");

        Assert.That(counted[Launches / 2], Is.LessThan(MaxLaunch.TotalMilliseconds));
    }

    // The same command and the same Git with nothing around it, and as fast as in a terminal: with a hidden console it takes 25 ms more.
    private double Plain(string[] arguments)
    {
        var start = Stopwatch.GetTimestamp();
        using var git = ChildProcess.Start(GitExecutable.Find()!.FilePath, arguments, _repository, ChildProcess.Environment());
        git.Output.CopyTo(Stream.Null);
        _ = git.WaitForExit();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    // A bitmap of the size that the hosts send.
    private static byte[] CreatePicture()
    {
        const int Side = 64;
        const int Header = 54;
        var file = new byte[Header + (Side * Side * 4)];
        Random.Shared.NextBytes(file.AsSpan(Header));
        "BM"u8.CopyTo(file);
        (file[10], file[14], file[18], file[22], file[26], file[28]) = (Header, 40, Side, Side, 1, 32);
        return file;
    }

    private static double Median(IEnumerable<double> values) => values.Order().ToArray() is var sorted ? sorted[sorted.Length / 2] : 0;

    private static void WaitUntil(Func<bool> done)
    {
        // Otherwise a millisecond takes up to 16, which is counted as launch time.
        _ = timeBeginPeriod(1);
        using var never = new ManualResetEventSlim();
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.That(clock.Elapsed, Is.LessThan(RunnelProcess.Timeout));
            _ = never.Wait(1);
        }
    }

    // Only the window in front gets keys, and Windows moves the others to the slow cores of the processor, where a frame takes twice as long.
    // Windows lets no program push itself to the front, but a window that is restored may go there.
    private static void BringToFront(nint window)
    {
        const int Minimize = 6;
        const int Restore = 9;
        if (GetForegroundWindow() != window)
        {
            _ = ShowWindow(window, Minimize);
            _ = ShowWindow(window, Restore);
        }

        WaitUntil(() => GetForegroundWindow() == window);
    }

    private static double FrameTime(nint window, int frame, Action<nint, int> input)
    {
        var start = Stopwatch.GetTimestamp();
        input(window, frame);
        // Either this draws the frame, or the window is drawing it already and answers the message after it.
        _ = UpdateWindow(window);
        _ = SendMessageW(window, WmNull, 0, 0);
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private static bool ShowsFiles(Process app) => IsDrawn(app) && HasFiles(app.MainWindowHandle);

    // The first file is selected, so the row below the toolbar, the tabs and the header is highlighted.
    // What the window has painted. PrintWindow waits for the screen, which rounds every time up to one of its next frames.
    private static uint PixelOf(nint window, int row)
    {
        var scale = GetDpiForWindow(window) / 96f;
        var dc = GetDC(window);
        try
        {
            return GetPixel(dc, (int)(5 * scale), (int)(row * scale));
        }
        finally
        {
            _ = ReleaseDC(window, dc);
        }
    }

    private static bool HasFiles(nint window) => HasFiles(window, FirstFile, Selected);

    private static bool HasFiles(nint window, int row, uint[] colors)
    {
        var scale = GetDpiForWindow(window) / 96f;
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        // Large enough for the row, so taking the picture is quick.
        var bitmap = CreateCompatibleBitmap(screen, (int)(20 * scale), (int)(190 * scale));
        var previous = SelectObject(memory, bitmap);
        try
        {
            return PrintWindow(window, memory, ClientOnlyFullContent) && colors.Contains(GetPixel(memory, (int)(5 * scale), (int)(row * scale)));
        }
        finally
        {
            _ = SelectObject(memory, previous);
            _ = DeleteObject(bitmap);
            _ = DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    // Nothing left to paint means the first frame is on its way to the screen.
    private static bool IsDrawn(Process app)
    {
        app.Refresh();
        var window = app.MainWindowHandle;
        return window != 0 && IsWindowVisible(window) && !GetUpdateRect(window, 0, erase: false);
    }

    private static string RepoRoot()
    {
        var folder = TestContext.CurrentContext.TestDirectory;
        while (!File.Exists(Path.Combine(folder, "Runnel.slnx")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        return folder;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetUpdateRect(nint window, nint area, [MarshalAs(UnmanagedType.Bool)] bool erase);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(nint window, nint dc, uint flags);

    [LibraryImport("winmm.dll")]
    private static partial uint timeBeginPeriod(uint milliseconds);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleBitmap(nint dc, int width, int height);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint item);

    [LibraryImport("gdi32.dll")]
    private static partial uint GetPixel(nint dc, int x, int y);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);
}