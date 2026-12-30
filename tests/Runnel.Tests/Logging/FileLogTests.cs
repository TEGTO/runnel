using Runnel.Logging;

namespace Runnel.Tests.Logging;

public sealed class FileLogTests
{
    private string _directory = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), "runnel-tests", Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Test]
    public void Create_TooManyOldFiles_KeepsNewestUpToLimit()
    {
        _ = Directory.CreateDirectory(_directory);
        for (var i = 0; i < FileLog.MaxFiles + 3; i++)
        {
            File.WriteAllText(Path.Combine(_directory, $"runnel-2026-01-{i + 1:00}_00-00-00.log"), "x");
        }

        var log = FileLog.Create(_directory, LogLevel.Information, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Local));
        log.Information("hello");

        var files = Directory.GetFiles(_directory).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(files, Has.Length.EqualTo(FileLog.MaxFiles));
            Assert.That(files[^1], Is.EqualTo("runnel-2026-02-01_00-00-00.log"));
            Assert.That(files[0], Is.EqualTo("runnel-2026-01-05_00-00-00.log"));
        }
    }

    [Test]
    public void Write_BelowMinLevel_IsSkipped()
    {
        var log = FileLog.Create(_directory, LogLevel.Warning, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Local));

        log.Information("skipped");
        log.Error("kept");

        var content = File.ReadAllText(log.FilePath);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(content, Does.Not.Contain("skipped"));
            Assert.That(content, Does.Contain("[Error] kept"));
        }
    }
}