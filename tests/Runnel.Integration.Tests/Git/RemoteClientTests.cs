using Runnel.App;
using Runnel.Git;
using Runnel.Tests.Shared;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Runnel.Integration.Tests.Git;

public sealed class RemoteClientTests
{
    private readonly List<GitProgress> _progress = [];
    private TestRepository _repository = null!;
    private GitRunner _git = null!;
    private RemoteClient _client = null!;
    private string _remote = null!;

    [SetUp]
    public void SetUp()
    {
        _progress.Clear();
        _repository = new TestRepository();
        _git = new GitRunner(GitExecutable.Find()!);
        _client = new RemoteClient(_git, _repository.Root, p => { lock (_progress) { _progress.Add(p); } }, default);
        _repository.Write("a.txt", "a\n");
        _repository.Commit();
        _remote = _repository.AddRemote();
    }

    [TearDown]
    public void TearDown() => _repository.Dispose();

    [Test]
    public async Task Push_NewBranch_IsFollowedFromNowOn()
    {
        await _client.PushAsync(new PushRequest("origin", "main", "main", IsNew: true));

        var branches = await ReadAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(branches.UpstreamOf(branches.Find("main")!)!.Tip, Is.EqualTo(OnRemote("main")));
            Assert.That(_progress, Is.Not.Empty);
        }
    }

    [Test]
    public async Task Push_SomebodyWasFaster_IsRejectedUntilItWasFetched()
    {
        await _client.PushAsync(new PushRequest("origin", "main", "main", IsNew: true));
        _repository.CommitOnRemote("main", "b.txt", "b");
        _repository.Write("c.txt", "c");
        _repository.Commit();

        await Assert.ThatAsync(async () => await _client.PushAsync(new PushRequest("origin", "main", "main")), Throws.TypeOf<RejectedException>());
        await _client.FetchAsync("origin");
        var outcome = await new BranchWriter(_git, _repository.Root, _ => { }).PullAsync("main", "origin/main");
        await _client.PushAsync(new PushRequest("origin", "main", "main"));

        Assert.That((outcome, _repository.Git("log", "-1", "--format=%P").Split(' ').Length, OnRemote("main")), Is.EqualTo((Outcome.Done, 2, _repository.Git("rev-parse", "HEAD").Trim())));
    }

    [TestCase("pull.rebase", "true", 1)]
    [TestCase("branch.main.rebase", "true", 1)]
    [TestCase("branch.other.rebase", "true", 2)]
    public async Task Pull_BranchesHaveDiverged_FollowsTheSettings(string setting, string value, int parents)
    {
        await _client.PushAsync(new PushRequest("origin", "main", "main", IsNew: true));
        _repository.CommitOnRemote("main", "b.txt", "b");
        _repository.Write("c.txt", "c");
        _repository.Commit();
        _ = _repository.Git("config", setting, value);

        await _client.FetchAsync("origin");
        _ = await new BranchWriter(_git, _repository.Root, _ => { }).PullAsync("main", "origin/main");

        Assert.That((_repository.Git("log", "-1", "--format=%P").Split(' ').Length, File.Exists(Path.Combine(_repository.Root, "b.txt"))), Is.EqualTo((parents, true)));
    }

    [Test]
    public async Task Push_ForcedAfterARewrite_ReplacesOnlyWhatWasSeen()
    {
        await _client.PushAsync(new PushRequest("origin", "main", "main", IsNew: true));
        var seen = OnRemote("main");
        _ = _repository.Git("commit", "-q", "--amend", "-m", "other words");
        await _client.PushAsync(new PushRequest("origin", "main", "main", Expected: seen));
        var isReplaced = OnRemote("main") == _repository.Git("rev-parse", "HEAD").Trim();
        _repository.CommitOnRemote("main", "b.txt", "b");
        var theirs = OnRemote("main");
        _ = _repository.Git("commit", "-q", "--amend", "-m", "still other words");

        await Assert.ThatAsync(async () => await _client.PushAsync(new PushRequest("origin", "main", "main", Expected: _repository.Git("rev-parse", "origin/main").Trim())), Throws.TypeOf<RejectedException>());
        Assert.That((isReplaced, OnRemote("main")), Is.EqualTo((true, theirs)));
    }

    [Test]
    public async Task Fetch_BranchDeletedOnTheRemote_IsGoneHereToo()
    {
        await _client.PushAsync(new PushRequest("origin", "main", "main", IsNew: true));
        await _client.PushAsync(new PushRequest("origin", "main", "topic", IsNew: true));
        _ = _repository.Git("-C", _remote, "branch", "-D", "topic");

        await _client.FetchAsync("origin");

        var branches = await ReadAsync();
        Assert.That((branches.Find("main")!.Upstream, branches.UpstreamOf(branches.Find("main")!), branches.FetchedAt != null), Is.EqualTo(("origin/topic", (Branch?)null, true)));
    }

    [Test]
    public async Task Rename_CommitThatWasNotPushed_StaysHere()
    {
        _ = _repository.Git("switch", "-q", "-c", "old");
        await _client.PushAsync(new PushRequest("origin", "old", "old", IsNew: true));
        _repository.Write("a.txt", "b\n");
        _repository.Commit();
        var upstream = (await ReadAsync()).OfRemote.Single(b => b.RemoteName == "old");
        _ = _repository.Git("branch", "-m", "old", "new");

        await _client.RenameAsync(upstream, "new", "new");

        Assert.That((OnRemote("new"), OnRemote("old"), (await ReadAsync()).Find("new")!.Upstream), Is.EqualTo((upstream.Tip, string.Empty, "origin/new")));
    }

    [Test]
    public async Task FindRequest_SeveralAtTheCommit_ReturnsTheNewest()
    {
        await _client.PushAsync(new PushRequest("origin", "main", "main", IsNew: true));
        foreach (var number in new[] { "9", "12" })
        {
            _ = _repository.Git("-C", _remote, "update-ref", $"refs/merge-requests/{number}/head", "main");
        }

        Assert.That((await _client.FindRequestAsync("origin", OnRemote("main")), await _client.FindRequestAsync("origin", new string('a', 40))), Is.EqualTo(("12", (string?)null)));
    }

    [Test]
    public async Task Clone_IntoANewFolder_ReportsItsProgress()
    {
        await _client.PushAsync(new PushRequest("origin", "main", "main", IsNew: true));
        using var folder = new WritableFolder();
        var target = Path.Combine(folder.Path, "deeper", "copy");
        var reported = new List<GitProgress>();

        await RemoteClient.CloneAsync(_git, new Uri(_remote).AbsoluteUri, target, p => { lock (reported) { reported.Add(p); } }, default);

        Assert.That((File.Exists(Path.Combine(target, "a.txt")), reported.Count > 0), Is.EqualTo((true, true)));
    }

    [Test]
    public void Clone_FolderWithFiles_IsRefusedAndLeftAlone()
    {
        using var folder = new TempFolder();
        _ = folder.Write("mine.txt", [1]);

        Assert.That(async () => await RemoteClient.CloneAsync(_git, _remote, folder.Path, _ => { }, default), Throws.TypeOf<GitException>());
        Assert.That(File.Exists(Path.Combine(folder.Path, "mine.txt")), Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Clone_Cancelled_LeavesTheFolderAsItWas(bool wasThere)
    {
        using var folder = new WritableFolder();
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        var target = Path.Combine(folder.Path, "copy");
        if (wasThere)
        {
            _ = Directory.CreateDirectory(target);
        }

        using var cancel = new CancellationTokenSource(700);
        var address = $"http://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/x.git";

        Assert.That(async () => await RemoteClient.CloneAsync(_git, address, target, _ => { }, cancel.Token), Throws.InstanceOf<OperationCanceledException>());
        Assert.That((Directory.Exists(target), Directory.EnumerateFileSystemEntries(folder.Path, "*", SearchOption.AllDirectories).Count()), Is.EqualTo((wasThere, wasThere ? 1 : 0)));
    }

    [Test]
    public async Task Fetch_HostWantsAPassword_AsksForItThroughRunnel()
    {
        using var host = new HttpListener();
        var port = FreePort();
        host.Prefixes.Add($"http://127.0.0.1:{port}/");
        host.Start();
        var sent = new TaskCompletionSource<string>();
        _ = Task.Run(async () =>
        {
            while (host.IsListening)
            {
                var context = await host.GetContextAsync();
                if (context.Request.Headers["Authorization"] is { } given)
                {
                    _ = sent.TrySetResult(Encoding.UTF8.GetString(Convert.FromBase64String(given.Split(' ')[1])));
                    context.Response.StatusCode = 403;
                }
                else
                {
                    context.Response.StatusCode = 401;
                    context.Response.AddHeader("WWW-Authenticate", "Basic realm=\"test\"");
                }

                context.Response.Close();
            }
        });
        using var listening = new CancellationTokenSource();
        var pipe = $"runnel-test-{Guid.NewGuid():N}";
        var questions = new List<string>();
        var listener = Questions.ListenAsync(pipe, question =>
        {
            questions.Add(question);
            return Task.FromResult<string?>(question.StartsWith("Username", StringComparison.Ordinal) ? "müller" : "a \"secret\"");
        }, listening.Token);
        var git = new GitRunner(GitExecutable.Find()!, new Questioner(Path.Combine(TestContext.CurrentContext.TestDirectory, "Runnel.exe").Replace('\\', '/'), Questions.Variable, pipe));
        _ = _repository.Git("remote", "set-url", "origin", $"http://127.0.0.1:{port}/x.git");

        await Assert.ThatAsync(async () => await new RemoteClient(git, _repository.Root, _ => { }, default).FetchAsync("origin"), Throws.TypeOf<GitException>());
        await listening.CancelAsync();
        await listener;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await sent.Task, Is.EqualTo("müller:a \"secret\""));
            Assert.That(questions, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task Fetch_NobodyAskedForIt_FailsInsteadOfAskingForAPassword()
    {
        using var host = new HttpListener();
        var port = FreePort();
        host.Prefixes.Add($"http://127.0.0.1:{port}/");
        host.Start();
        _ = Task.Run(async () =>
        {
            while (host.IsListening)
            {
                var context = await host.GetContextAsync();
                context.Response.StatusCode = 401;
                context.Response.AddHeader("WWW-Authenticate", "Basic realm=\"test\"");
                context.Response.Close();
            }
        });
        using var listening = new CancellationTokenSource();
        var pipe = $"runnel-test-{Guid.NewGuid():N}";
        var questions = new List<string>();
        var listener = Questions.ListenAsync(pipe, question =>
        {
            questions.Add(question);
            return Task.FromResult<string?>("x");
        }, listening.Token);
        var git = new GitRunner(GitExecutable.Find()!, new Questioner(Path.Combine(TestContext.CurrentContext.TestDirectory, "Runnel.exe").Replace('\\', '/'), Questions.Variable, pipe));
        _ = _repository.Git("remote", "set-url", "origin", $"http://127.0.0.1:{port}/x.git");

        await Assert.ThatAsync(async () => await new RemoteClient(git, _repository.Root, null, default).FetchAsync("origin"), Throws.TypeOf<GitException>());
        await listening.CancelAsync();
        await listener;

        Assert.That(questions, Is.Empty);
    }

    [Test]
    public async Task PassQuestion_RefusedOrNobodyThere_Fails()
    {
        using var listening = new CancellationTokenSource();
        var pipe = $"runnel-test-{Guid.NewGuid():N}";
        _ = Questions.ListenAsync(pipe, _ => Task.FromResult<string?>(null), listening.Token);

        var refused = await Task.Run(() => Questions.Pass(pipe, "Password: "));
        await listening.CancelAsync();

        Assert.That(refused, Is.EqualTo(1));
    }

    private string OnRemote(string branch) => _repository.Git("-C", _remote, "for-each-ref", "--format=%(objectname)", $"refs/heads/{branch}").Trim();

    private Task<BranchList> ReadAsync() => new BranchReader(_git, _repository.Root).ReadAsync(_repository.Git("branch", "--show-current").Trim(), default);

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private sealed class WritableFolder : IDisposable
    {
        private readonly TempFolder _folder = new();

        public string Path => _folder.Path;

        public void Dispose()
        {
            foreach (var file in new DirectoryInfo(Path).EnumerateFiles("*", SearchOption.AllDirectories))
            {
                file.Attributes = FileAttributes.Normal;
            }

            _folder.Dispose();
        }
    }
}