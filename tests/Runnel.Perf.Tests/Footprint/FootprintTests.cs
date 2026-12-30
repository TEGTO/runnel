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
    private static readonly TimeSpan IdleWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    private TempFolder _home = null!;
    private string _exe = null!;

    [SetUp]
    public void SetUp()
    {
        _exe = Path.Combine(RepoRoot(), "artifacts", "publish", "Runnel.exe");
        Assume.That(File.Exists(_exe), Is.True);
        _home = new TempFolder();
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
    public async Task Idle_MemoryAndCpu_StayWithinBudget()
    {
        using var app = RunnelProcess.Start(_exe, _home);
        try
        {
            _ = app.WaitForInputIdle(RunnelProcess.Timeout);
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
                while (!IsDrawn(app))
                {
                    Assert.That(clock.Elapsed, Is.LessThan(RunnelProcess.Timeout));
                    await Task.Delay(1);
                }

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
}