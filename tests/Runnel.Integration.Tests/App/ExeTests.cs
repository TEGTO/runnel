using Runnel.Tests.Shared;
using System.Diagnostics;

namespace Runnel.Integration.Tests.App;

[Category("Window")]
public sealed class ExeTests
{
    private TempFolder _home = null!;

    [SetUp]
    public void SetUp() => _home = new TempFolder();

    [TearDown]
    public void TearDown() => _home.Dispose();

    [Test]
    public async Task Run_ThenClosed_ExitsCleanlyAndRemembersItsPlace()
    {
        using var app = Start();
        Assert.That(app.WaitForInputIdle(RunnelProcess.Timeout), Is.True);

        Assert.That(app.CloseMainWindow(), Is.True);

        var exit = await RunnelProcess.ExitCodeAsync(app);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(exit, Is.Zero);
            Assert.That(await File.ReadAllTextAsync(Path.Combine(_home.Path, "settings.json")), Does.Contain("\"Window\""));
        }
    }

    [Test]
    public async Task Run_InstallerHook_EndsAtOnceWithoutAWindow()
    {
        using var app = Start("--veloapp-obsolete", "1.0.0");

        var exit = await RunnelProcess.ExitCodeAsync(app);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(exit, Is.Zero);
            Assert.That(Directory.EnumerateFileSystemEntries(_home.Path), Is.Empty);
        }
    }

    [Test]
    public async Task Run_SecondCopy_LeavesTheWindowToTheFirstAndEnds()
    {
        using var first = Start();
        Assert.That(first.WaitForInputIdle(RunnelProcess.Timeout), Is.True);

        using var second = Start(@"C:\repo");
        var secondExit = await RunnelProcess.ExitCodeAsync(second);
        var isFirstRunning = !first.HasExited;
        Assert.That(first.CloseMainWindow(), Is.True);
        var firstExit = await RunnelProcess.ExitCodeAsync(first);

        Assert.That((firstExit, secondExit, isFirstRunning), Is.EqualTo((0, 0, true)));
    }

    private Process Start(params string[] arguments) =>
        RunnelProcess.Start(Path.Combine(TestContext.CurrentContext.TestDirectory, "Runnel.exe"), _home, arguments);
}