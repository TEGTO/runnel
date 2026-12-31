using Runnel.Git;

namespace Runnel.Integration.Tests.Git;

public sealed class RepositoryWorkerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private TestRepository _repository = null!;
    private RepositoryWorker _worker = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new TestRepository();
        _repository.Write("a.txt", "a");
        _worker = new RepositoryWorker(new GitRunner(GitExecutable.Find()!), _repository.Root);
    }

    [TearDown]
    public void TearDown()
    {
        _worker.Dispose();
        _repository.Dispose();
    }

    [Test]
    public void NotifyWith_AnswerIsAlreadyThere_NotifiesAtOnce()
    {
        _worker.Refresh();
        Assert.That(() => _worker.Collect(), Is.TypeOf<StatusRead>().After((int)Timeout.TotalMilliseconds, 10));
        _worker.Refresh();
        using var notified = new ManualResetEventSlim();

        _worker.NotifyWith(notified.Set);

        Assert.That(notified.Wait(Timeout), Is.True);
    }

    [Test]
    public void Refresh_AskedAgainWhileReading_ReadsOnceMoreAndNotForEachRequest()
    {
        for (var i = 0; i < 10; i++)
        {
            _worker.Refresh();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Answers(count: 5).Select(a => a.GetType()).Where(t => t != typeof(IdentityRead)), Is.EqualTo([typeof(StatusRead), typeof(BranchesRead), typeof(StatusRead), typeof(BranchesRead)]));
            Assert.That(_worker.Collect(), Is.Null);
        }
    }

    [Test]
    public void Refresh_AfterAFailure_ReadsAgain()
    {
        var head = Path.Combine(_repository.Root, ".git", "HEAD");
        var content = File.ReadAllText(head);
        File.WriteAllText(head, "nonsense");
        _worker.Refresh();
        var first = Answers(count: 1)[0];
        File.WriteAllText(head, content);

        _worker.Refresh();

        var second = Answers(count: 1)[0];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.TypeOf<ReadFailed>());
            Assert.That(second, Is.TypeOf<StatusRead>());
        }
    }

    [Test]
    public void ReadDiff_SeveralInARow_AnswersTheLastOne()
    {
        _repository.Commit();
        _repository.Write("a.txt", "b");
        _repository.Write("z.txt", "z");
        for (var i = 0; i < 5; i++)
        {
            _worker.ReadDiff(new ChangedFile("a.txt", ChangeKind.Modified), "HEAD");
        }

        _worker.ReadDiff(new ChangedFile("z.txt", ChangeKind.New, IsTracked: false), null);

        Assert.That(() => _worker.Collect(), Is.TypeOf<DiffRead>().With.Property(nameof(DiffRead.File)).Property(nameof(ChangedFile.Path)).EqualTo("z.txt").After((int)Timeout.TotalMilliseconds, 10));
    }

    private List<RepositoryEvent> Answers(int count)
    {
        var answers = new List<RepositoryEvent>();
        Assert.That(() =>
        {
            while (_worker.Collect() is { } answer)
            {
                answers.Add(answer);
            }

            return answers.Count >= count;
        }, Is.True.After((int)Timeout.TotalMilliseconds, 10));
        return answers;
    }
}