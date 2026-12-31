using Runnel.Integration.Tests.Git;
using Runnel.Tests.Shared;
using System.Diagnostics;
using System.Text.Json;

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
        using (Assert.EnterMultipleScope())
        {
            Assert.That(app.WaitForInputIdle(RunnelProcess.Timeout), Is.True);
            Assert.That(app.CloseMainWindow(), Is.True);
        }

        var exit = await RunnelProcess.ExitCodeAsync(app);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(exit, Is.Zero);
            Assert.That(await File.ReadAllTextAsync(Path.Combine(_home.Path, "settings.json")), Does.Contain("\"Window\""));
        }
    }

    [Test]
    public async Task Run_LastRepositoryIsGoneFromInsideAnother_DoesNotOpenTheOther()
    {
        using var outer = new TestRepository();
        var inner = Directory.CreateDirectory(Path.Combine(outer.Root, "inner")).FullName;
        await File.WriteAllTextAsync(Path.Combine(_home.Path, "settings.json"), $$"""{ "Repository": {{JsonSerializer.Serialize(inner)}} }""");
        using var app = Start();
        Assert.That(app.WaitForInputIdle(RunnelProcess.Timeout), Is.True);

        Assert.That(() => TitleOf(app) == "inner - Runnel", Is.True.After(5000, 20));

        Assert.That(app.CloseMainWindow(), Is.True);
        _ = await RunnelProcess.ExitCodeAsync(app);
    }

    [Test]
    public async Task Run_InstallerHook_EndsAtOnceWithoutAWindow()
    {
        using var app = Start("--veloapp-obsolete", "1.0.0");

        var exit = await RunnelProcess.ExitCodeAsync(app);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(exit, Is.Zero);
            // Which the test has put there.
            Assert.That(Directory.EnumerateFileSystemEntries(_home.Path).Select(Path.GetFileName), Is.EqualTo(["settings.json"]));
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

    [Test]
    public async Task Run_RepositoryFromASecondCopy_IsOpenedByTheFirstAndByTheNextStart()
    {
        using var repository = new TestRepository();
        using var first = Start();
        Assert.That(first.WaitForInputIdle(RunnelProcess.Timeout), Is.True);

        using var second = Start(Path.Combine(repository.Root, ".git"));
        _ = await RunnelProcess.ExitCodeAsync(second);
        Assert.That(() => TitleOf(first) == "repo - Runnel", Is.True.After(5000, 20));
        Assert.That(first.CloseMainWindow(), Is.True);
        _ = await RunnelProcess.ExitCodeAsync(first);
        using var next = Start();

        Assert.That(() => TitleOf(next) == "repo - Runnel", Is.True.After(5000, 20));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(next.CloseMainWindow(), Is.True);
            Assert.That(await RunnelProcess.ExitCodeAsync(next), Is.Zero);
        }
    }

    private static string TitleOf(Process app)
    {
        app.Refresh();
        return app.MainWindowTitle;
    }

    private Process Start(params string[] arguments) =>
        RunnelProcess.Start(Path.Combine(TestContext.CurrentContext.TestDirectory, "Runnel.exe"), _home, arguments);
}