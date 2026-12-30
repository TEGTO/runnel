using Runnel.Git;
using System.Diagnostics;

namespace Runnel.Integration.Tests.Git;

public sealed class GitRunnerTests
{
    private TestRepository _repository = null!;
    private GitRunner _runner = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new TestRepository();
        _runner = new GitRunner(GitExecutable.Find()!);
    }

    [TearDown]
    public void TearDown() => _repository.Dispose();

    [TestCase("a \"quoted\" word")]
    [TestCase("ends with a backslash\\")]
    [TestCase("a\\\"b & c | d > e %PATH% $(x)")]
    [TestCase("два слова")]
    [TestCase("")]
    public async Task Run_DifficultArgument_ArrivesUnchanged(string argument)
    {
        var output = await RunAsync("rev-parse", "--sq-quote", argument);

        Assert.That(output.Text, Is.EqualTo($" '{argument}'\n"));
    }

    [Test]
    public async Task Run_CommandThatReadsItsInput_FindsItEmpty() =>
        Assert.That((await RunAsync("hash-object", "--stdin")).Text, Is.EqualTo("e69de29bb2d1d6434b8b29ae775ad8c2e48c5391\n"));

    [Test]
    public async Task Run_FailingCommand_ReturnsItsCodeAndReason()
    {
        var output = await RunAsync("rev-parse", "--verify", "nothing");

        Assert.That((output.ExitCode, output.Error), Is.EqualTo((128, "fatal: Needed a single revision\n")));
    }

    [Test]
    public async Task Run_ManyAtTheSameTime_AllEnd()
    {
        var outputs = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Task.Run(() => RunAsync("rev-parse", "--sq-quote", $"{i}"))));

        Assert.That(outputs.Select(o => o.Text), Is.EqualTo(Enumerable.Range(0, 12).Select(i => $" '{i}'\n")));
    }

    [Test]
    public void Run_Cancelled_StopsTheProgramInsteadOfWaitingForIt()
    {
        var slow = new GitRunner(new GitExecutable(Path.Combine(Environment.SystemDirectory, "PING.EXE"), string.Empty));
        using var cancel = new CancellationTokenSource(200);
        var clock = Stopwatch.StartNew();

        Assert.That(async () => await slow.RunAsync(_repository.Root, ["-n", "30", "127.0.0.1"], 1024 * 1024, cancel.Token), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
    }
    [Test]
    public void Run_FolderThatIsGone_SaysThatGitCouldNotStart() =>
        Assert.That(async () => await _runner.RunAsync(@"C:\nowhere", ["--version"], 1024, default), Throws.TypeOf<GitException>().With.Message.StartsWith("Git could not be started"));

    private Task<GitOutput> RunAsync(params string[] arguments) => _runner.RunAsync(_repository.Root, arguments, 1024, default);
}