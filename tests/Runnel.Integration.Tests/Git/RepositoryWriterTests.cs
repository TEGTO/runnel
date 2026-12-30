using Runnel.Diff;
using Runnel.Git;
using System.Text;

namespace Runnel.Integration.Tests.Git;

public sealed class RepositoryWriterTests
{
    private static readonly string Lines = string.Concat(Enumerable.Range(1, 30).Select(i => $"line {i}\n"));

    private TestRepository _repository = null!;
    private RepositoryWriter _writer = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new TestRepository();
        _ = _repository.Git("config", "user.name", "Test");
        _ = _repository.Git("config", "user.email", "test@example.com");
        _writer = new RepositoryWriter(new GitRunner(GitExecutable.Find()!), _repository.Root);
    }

    [TearDown]
    public void TearDown() => _repository.Dispose();

    [Test]
    public async Task Commit_FirstOne_TakesOnlyTheChosenFiles()
    {
        _repository.Write("a.txt", "a");
        _repository.Write("b.txt", "b");
        _ = _repository.Git("add", "b.txt");

        await CommitAsync("The first\n\nWith *more* # to say", "a.txt");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Files("HEAD"), Is.EqualTo(["a.txt"]));
            Assert.That(_repository.Git("log", "-1", "--format=%B").TrimEnd(), Is.EqualTo("The first\n\nWith *more* # to say"));
            Assert.That(await ChangedAsync(), Is.EqualTo(["b.txt New"]));
        }
    }

    [Test]
    public async Task Commit_EveryKindOfChange_EndsUpAsInTheFolder()
    {
        _repository.Write("changed.txt", "1");
        _repository.Write("deleted.txt", "2");
        _repository.Write("moved here.txt", Lines);
        _repository.Write("becomes a folder", "3");
        _repository.Commit();
        _repository.Write("changed.txt", "one");
        File.Delete(Path.Combine(_repository.Root, "deleted.txt"));
        _ = _repository.Git("mv", "moved here.txt", "moved there.txt");
        File.Delete(Path.Combine(_repository.Root, "becomes a folder"));
        _repository.Write("becomes a folder/with a file", "4");
        _repository.Write("-dash [1] ünï 日本.txt", "5");
        _repository.Write($"{new string('d', 120)}/{new string('e', 120)}/{new string('f', 60)}.txt", "6");
        var before = await ChangedAsync();

        await CommitAsync("all", [.. (await StatusAsync()).Files.Select(f => f.Path)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Has.Count.EqualTo(7).And.Contains("moved there.txt Renamed"));
            Assert.That(await ChangedAsync(), Is.Empty);
            Assert.That(Files("HEAD"), Has.Length.EqualTo(5));
        }
    }

    [Test]
    public async Task Commit_RepositoryInsideAnother_IsTakenAsItsCommit()
    {
        _ = _repository.Git("init", "-q", "inner");
        _ = _repository.Git("-C", "inner", "commit", "-q", "--allow-empty", "-m", "x");
        var file = (await StatusAsync()).Files.Single();

        await CommitAsync("inner", file.Path);

        Assert.That(_repository.Git("ls-tree", "HEAD"), Does.StartWith("160000 commit"));
    }

    [Test]
    public async Task Commit_NobodyIsConfigured_SaysSoUntilSomebodyIs()
    {
        _ = _repository.Git("config", "--unset", "user.email");
        _repository.Write("a.txt", "a");
        string[] names = ["GIT_AUTHOR_NAME", "GIT_AUTHOR_EMAIL", "GIT_COMMITTER_NAME", "GIT_COMMITTER_EMAIL"];
        var values = names.Select(Environment.GetEnvironmentVariable).ToList();
        foreach (var name in names)
        {
            Environment.SetEnvironmentVariable(name, null);
        }

        _writer = new RepositoryWriter(new GitRunner(GitExecutable.Find()!), _repository.Root);
        foreach (var (name, value) in names.Zip(values))
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        await Assert.ThatAsync(() => CommitAsync("x", "a.txt"), Throws.TypeOf<NoIdentityException>());
        await _writer.SetIdentityAsync("Zoë", "zoe@example.com", isForAll: false);
        await CommitAsync("x", "a.txt");

        Assert.That(_repository.Git("log", "-1", "--format=%an %ae").Trim(), Is.EqualTo("Zoë zoe@example.com"));
    }

    [Test]
    public async Task Commit_HookRefuses_TellsWhatItSaidAndCanBeSkipped()
    {
        _repository.Write("a.txt", "a");
        _repository.Write(".git/hooks/pre-commit", "#!/bin/sh\necho checked\necho not good >&2\nexit 1\n");

        await Assert.ThatAsync(() => CommitAsync("x", "a.txt"), Throws.TypeOf<HookException>().With.Message.EqualTo("checked\nnot good"));
        await _writer.CommitAsync(new CommitRequest([new ChosenFile(new ChangedFile("a.txt", ChangeKind.New, IsTracked: false))], "x", null, SkipsHooks: true));

        Assert.That(Files("HEAD"), Is.EqualTo(["a.txt"]));
    }

    [Test]
    public void Commit_IndexIsLocked_SaysSoAndLeavesTheLock()
    {
        _repository.Write("a.txt", "a");
        _repository.Write(".git/index.lock", "");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => CommitAsync("x", "a.txt"), Throws.TypeOf<LockedException>());
            Assert.That(File.Exists(Path.Combine(_repository.Root, ".git", "index.lock")), Is.True);
        }
    }

    [Test]
    public async Task Commit_OnlyLineEndsDiffer_SaysThatThereIsNothing()
    {
        _repository.Write("a.txt", "a\n");
        _repository.Commit();

        await Assert.ThatAsync(() => CommitAsync("x", "a.txt"), Throws.TypeOf<GitException>().With.Message.Contains("same as in the last commit"));

        Assert.That(await ChangedAsync(), Is.Empty);
    }

    [Test]
    public async Task Commit_Amend_ReplacesTheLastOneAlsoWithoutFiles()
    {
        _repository.Write("a.txt", "a");
        await CommitAsync("first", "a.txt");
        _repository.Write("b.txt", "b");
        await CommitAsync("second", "b.txt");
        _repository.Write("c.txt", "c");

        await _writer.CommitAsync(new CommitRequest([], "second, better", await HeadAsync(), IsAmend: true));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_repository.Git("log", "--format=%s"), Is.EqualTo("second, better\nfirst\n"));
            Assert.That(await ChangedAsync(), Is.EqualTo(["c.txt New"]));
        }
    }

    [Test]
    public async Task Undo_LastAndFirstCommit_BringsTheirChangesBack()
    {
        _repository.Write("a.txt", "a");
        await CommitAsync("first", "a.txt");
        _repository.Write("a.txt", "b");
        await CommitAsync("second", "a.txt");

        var second = await _repository.Reader.ReadLastCommitAsync(CancellationToken.None);
        await _writer.UndoAsync(second);
        var afterSecond = await ChangedAsync();
        var first = await _repository.Reader.ReadLastCommitAsync(CancellationToken.None);
        await _writer.UndoAsync(first);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((second.Message, second.IsPushed, first.Message, first.Parent), Is.EqualTo(("second", false, "first", (string?)null)));
            Assert.That(afterSecond, Is.EqualTo(["a.txt Modified"]));
            Assert.That(await ChangedAsync(), Is.EqualTo(["a.txt New"]));
            Assert.That((await StatusAsync()).Head, Is.Null);
        }
    }

    [Test]
    public async Task Undo_BranchHasMoved_ChangesNothing()
    {
        _repository.Write("a.txt", "a");
        await CommitAsync("first", "a.txt");
        var first = await _repository.Reader.ReadLastCommitAsync(CancellationToken.None);
        _ = _repository.Git("commit", "-q", "--allow-empty", "-m", "from the terminal");

        await Assert.ThatAsync(() => _writer.UndoAsync(first), Throws.InstanceOf<GitException>());
        Assert.That(_repository.Git("log", "--format=%s"), Is.EqualTo("from the terminal\nfirst\n"));
    }

    [Test]
    public async Task ReadLastCommit_FoundOnARemote_IsPushed()
    {
        _repository.Write("a.txt", "a");
        await CommitAsync("first", "a.txt");
        _ = _repository.Git("update-ref", "refs/remotes/origin/other", "HEAD");

        Assert.That((await _repository.Reader.ReadLastCommitAsync(CancellationToken.None)).IsPushed, Is.True);
    }

    [Test]
    public async Task Restore_EveryKindOfChange_IsAsInTheLastCommit()
    {
        _repository.Write("changed.txt", "1");
        _repository.Write("deleted [1].txt", "2");
        _repository.Write("old.txt", Lines);
        _repository.Write("other.txt", "3");
        _repository.Commit();
        _repository.Write("deleted 1.txt", "not a pattern");
        _repository.Write("other.txt", "stays");
        _ = _repository.Git("add", "-A");
        _repository.Write("changed.txt", "one");
        _ = _repository.Git("rm", "-q", "-f", ":(literal)deleted [1].txt");
        _ = _repository.Git("mv", "old.txt", "new.txt");
        var files = (await StatusAsync()).Files.Where(f => f.Path is not ("other.txt" or "deleted 1.txt")).ToList();
        File.Delete(Path.Combine(_repository.Root, "changed.txt"));
        File.Delete(Path.Combine(_repository.Root, "new.txt"));

        await _writer.RestoreAsync(files);

        Assert.That(await ChangedAsync(), Is.EqualTo(["deleted 1.txt New", "other.txt Modified"]));
    }

    [Test]
    public async Task Restore_NewFileBeforeTheFirstCommit_LeavesNothing()
    {
        _repository.Write("a.txt", "a");
        _ = _repository.Git("add", "a.txt");
        var files = (await StatusAsync()).Files;
        File.Delete(Path.Combine(_repository.Root, "a.txt"));

        await _writer.RestoreAsync(files);

        Assert.That(_repository.Git("ls-files"), Is.Empty);
    }

    [Test]
    public async Task Lines_AnyChoiceInAnyFile_CommitsAndDiscardsExactlyThose([Values] bool isCommit)
    {
        const int Count = 24;
        var random = new Random(7);
        var before = Enumerable.Range(0, Count).Select(_ => Enumerable.Range(0, random.Next(1, 40)).Select(i => $"w{random.Next(12)} \u00E9{i % 5}").ToList()).ToList();
        var after = before.Select(lines => Edited(lines, random)).ToList();
        for (var i = 0; i < Count; i++)
        {
            _repository.Write($"{i:00}.txt", Bytes(before[i], i));
        }

        _repository.Commit();
        for (var i = 0; i < Count; i++)
        {
            _repository.Write($"{i:00}.txt", Bytes(after[i], i + 1));
        }

        var head = await HeadAsync();
        var chosen = new List<(ChosenFile File, string Expected)>();
        foreach (var file in (await StatusAsync()).Files)
        {
            var diff = await _repository.Reader.ReadDiffAsync(file, head, CancellationToken.None);
            var lines = LineChoice.Only(diff, Enumerable.Range(0, diff.Lines.Count).Where(_ => random.Next(2) == 0));
            var number = int.Parse(file.Path[..2], System.Globalization.CultureInfo.InvariantCulture);
            chosen.Add((new ChosenFile(file, lines), isCommit ? Result(before[number], lines, isCommit, number) : Result(after[number], lines, isCommit, number + 1)));
        }

        if (isCommit)
        {
            await _writer.CommitAsync(new CommitRequest([.. chosen.Select(c => c.File)], "lines", head));
        }
        else
        {
            foreach (var (file, _) in chosen)
            {
                await _writer.DiscardLinesAsync(file.File, file.Lines!, head);
            }
        }

        var found = chosen.Select(c => isCommit
            ? _repository.Git("show", $"HEAD:{c.File.File.Path}")
            : Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(_repository.Root, c.File.File.Path)))).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chosen, Has.Count.GreaterThan(Count / 2));
            for (var i = 0; i < chosen.Count; i++)
            {
                Assert.That(found[i], Is.EqualTo(isCommit ? Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(chosen[i].Expected)) : chosen[i].Expected));
            }
        }
    }

    [Test]
    public async Task Lines_OfNewRenamedAndDeletedFiles_CommitsExactlyThose()
    {
        _repository.Write("old.txt", Lines);
        _repository.Write("deleted.txt", "a\nb\nc\n");
        _repository.Commit();
        _ = _repository.Git("mv", "old.txt", "new.txt");
        _repository.Write("new.txt", $"first\n{Lines}last\n");
        File.Delete(Path.Combine(_repository.Root, "deleted.txt"));
        _repository.Write("added.txt", "1\n2\n3");
        var head = await HeadAsync();

        await _writer.CommitAsync(new CommitRequest([await ChooseAsync("new.txt", "last"), await ChooseAsync("deleted.txt", "b"), await ChooseAsync("added.txt", "1", "3")], "lines", head));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Files("HEAD"), Is.EqualTo(["added.txt", "deleted.txt", "new.txt"]));
            Assert.That(_repository.Git("show", "HEAD:new.txt"), Is.EqualTo($"{Lines}last\n"));
            Assert.That(_repository.Git("show", "HEAD:deleted.txt"), Is.EqualTo("a\nc\n"));
            Assert.That(_repository.Git("show", "HEAD:added.txt"), Is.EqualTo("1\n3"));
        }
    }

    [Test]
    public async Task Lines_GitConvertsLineEnds_KeepsThoseOfTheFolder()
    {
        _ = _repository.Git("config", "core.autocrlf", "true");
        var file = Lines.ReplaceLineEndings("\r\n");
        _repository.Write("a.txt", file);
        await CommitAsync("x", "a.txt");
        _repository.Write("a.txt", $"first\r\n{file}last\r\n");
        _repository.Write("new.txt", "1\r\n2\r\n");

        await _writer.CommitAsync(new CommitRequest([await ChooseAsync("a.txt", "first"), await ChooseAsync("new.txt", "2")], "lines", await HeadAsync()));
        var last = await ChooseAsync("a.txt", "last");
        await _writer.DiscardLinesAsync(last.File, last.Lines!, await HeadAsync());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_repository.Git("show", "HEAD:a.txt"), Is.EqualTo($"first\n{Lines}"));
            Assert.That(_repository.Git("show", "HEAD:new.txt"), Is.EqualTo("2\n"));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(_repository.Root, "a.txt")), Is.EqualTo($"first\r\n{file}"));
        }
    }

    [Test]
    public async Task Lines_FileHasChangedSince_AreNotUsed()
    {
        _repository.Write("a.txt", "a\n");
        _repository.Commit();
        _repository.Write("a.txt", "a\nb\nc\n");
        var chosen = await ChooseAsync("a.txt", "b");
        _repository.Write("a.txt", "a\nx\nb\nc\n");
        var head = await HeadAsync();

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(() => _writer.CommitAsync(new CommitRequest([chosen], "x", head)), Throws.TypeOf<ChangedMeanwhileException>());
            await Assert.ThatAsync(() => _writer.DiscardLinesAsync(chosen.File, chosen.Lines!, head), Throws.TypeOf<ChangedMeanwhileException>());
            Assert.That(await HeadAsync(), Is.EqualTo(head));
        }
    }

    [Test]
    public async Task Ignore_UnusualNames_AreIgnoredAndNothingElseIs()
    {
        _repository.Write(".gitignore", "x\r\ny");
        string[] names = ["#a.txt", "!b.txt", "c [1].txt", "d 1.txt", "e.LOG", "f/g/h.txt", "f/i.txt", "sub/e.LOG"];
        foreach (var name in names)
        {
            _repository.Write(name, "1");
        }

        IgnoreFile.Add(_repository.Root, [IgnoreFile.PatternForFile("#a.txt"), IgnoreFile.PatternForFile("!b.txt"), IgnoreFile.PatternForFile("c [1].txt"), IgnoreFile.PatternForExtension(".LOG"), IgnoreFile.PatternForFolder("f/g")]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await ChangedAsync(), Is.EqualTo([".gitignore New", "d 1.txt New", "f/i.txt New"]));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(_repository.Root, ".gitignore")), Does.StartWith("x\r\ny\r\n/#a.txt\r\n"));
        }
    }

    private static List<string> Edited(List<string> lines, Random random)
    {
        var edited = new List<string>();
        foreach (var line in lines)
        {
            var dice = random.Next(10);
            if (dice > 1)
            {
                edited.Add(line);
            }

            if (dice is 1 or 2)
            {
                edited.AddRange(Enumerable.Range(0, random.Next(1, 4)).Select(_ => $"n{random.Next(12)} \u00E9"));
            }
        }

        return edited.Count == 0 ? ["n"] : edited;
    }

    private static byte[] Bytes(List<string> lines, int kind) => Encoding.Latin1.GetBytes(Joined(lines, kind));

    private static string Joined(List<string> lines, int kind) => string.Join('\n', lines) + (kind % 3 == 0 ? string.Empty : "\n");

    private static string Result(List<string> source, LineChoice choice, bool isCommit, int kind)
    {
        var result = new List<string>();
        var next = 0;
        var isEnded = true;
        foreach (var (line, i) in choice.Diff.Lines.Select((l, i) => (l, i)).Where(l => l.l.Kind is not DiffLineKind.Block and not DiffLineKind.Remark))
        {
            var isInSource = line.Kind == DiffLineKind.Unchanged || line.Kind == (isCommit ? DiffLineKind.Deleted : DiffLineKind.Added);
            if (isInSource)
            {
                var number = (isCommit ? line.OldNumber : line.NewNumber) - 1;
                result.AddRange(source[next..number]);
                next = number + 1;
            }

            if (isInSource != choice.Has(i))
            {
                result.Add(isInSource ? source[next - 1] : choice.Diff.TextOf(line).ToString().Replace('\uFFFD', '\u00E9'));
                isEnded = choice.Diff.Lines.ElementAtOrDefault(i + 1).Kind != DiffLineKind.Remark;
            }
        }

        if (next < source.Count)
        {
            result.AddRange(source[next..]);
            isEnded = kind % 3 != 0;
        }

        var end = isEnded ? "\n" : string.Empty;
        return result.Count == 0 ? string.Empty : string.Join('\n', result) + end;
    }

    private async Task<ChosenFile> ChooseAsync(string path, params string[] lines)
    {
        var file = (await StatusAsync()).Files.Single(f => f.Path == path);
        var diff = await _repository.Reader.ReadDiffAsync(file, await HeadAsync(), CancellationToken.None);
        return new ChosenFile(file, LineChoice.Only(diff, Enumerable.Range(0, diff.Lines.Count).Where(i => lines.Contains(diff.TextOf(diff.Lines[i]).ToString()))));
    }

    private async Task CommitAsync(string message, params string[] paths)
    {
        var status = await StatusAsync();
        await _writer.CommitAsync(new CommitRequest([.. paths.Select(p => new ChosenFile(status.Files.FirstOrDefault(f => f.Path == p) ?? new ChangedFile(p, ChangeKind.Modified)))], message, status.Head));
    }

    private Task<RepositoryStatus> StatusAsync() => _repository.Reader.ReadStatusAsync(CancellationToken.None);

    private async Task<string?> HeadAsync() => (await StatusAsync()).Head;

    private async Task<List<string>> ChangedAsync() => [.. (await StatusAsync()).Files.Select(f => $"{f.Path} {f.Kind}")];

    private string[] Files(string commit) => _repository.Git("ls-tree", "-r", "--name-only", commit).Split('\n', StringSplitOptions.RemoveEmptyEntries);
}