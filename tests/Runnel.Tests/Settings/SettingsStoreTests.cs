using Runnel.App;
using Runnel.Diff;
using Runnel.Settings;
using Runnel.Tests.Shared;

namespace Runnel.Tests.Settings;

public sealed class SettingsStoreTests
{
    private TempFolder _folder = null!;
    private string _path = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TempFolder();
        _path = Path.Combine(_folder.Path, "nested", "settings.json");
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void Save_ChangedSettings_LoadReturnsThem()
    {
        var settings = new AppSettings { Theme = Theme.Dark, Repository = @"C:\repo", SidebarWidth = 300, IsTree = true, Pictures = PictureSource.Host, Editor = "Zed", Terminal = Terminal.GitBash, FetchMinutes = 15, UpdatesByRebase = true, AlwaysShowsWorktrees = false, UpdatesItself = false, RecentRepositories = 10, BranchNames = BranchNames.NotDefault, CountsChanges = true, Skipped = Prompts.Discard | Prompts.ForcePush, OnSwitch = ChangesOnSwitch.Leave, WarnsOfLongSummary = false, Diff = new DiffOptions { IsSplit = true, HidesWhitespace = true, WrapsLines = false }, Window = new WindowPlace(-1200, 40, 900, 700, IsMaximized: true) };

        SettingsStore.Save(_path, settings);

        Assert.That(SettingsStore.Load(_path), Is.EqualTo((settings, (string?)null)));
    }

    [Test]
    public void Load_NoFile_ReturnsDefaultsSilently() =>
        Assert.That(SettingsStore.Load(_path), Is.EqualTo((new AppSettings(), (string?)null)));

    [Test]
    public void Load_CorruptFile_ReturnsDefaultsWithAWarning()
    {
        var (settings, warning) = SettingsStore.Load(_folder.Write("bad.json", "{ not json"u8.ToArray()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings, Is.EqualTo(new AppSettings()));
            Assert.That(warning, Is.Not.Null);
        }
    }

    [TestCase("0", 0)]
    [TestCase("-3", 0)]
    [TestCase("1", 5)]
    [TestCase("1e9", 1440)]
    [TestCase("true", 60)]
    public void Deserialize_TimeBetweenFetches_StaysWithinItsLimits(string value, int expected) =>
        Assert.That(SettingsStore.Deserialize($$"""{ "FetchMinutes": {{value}} }""").FetchMinutes, Is.EqualTo(expected));

    [TestCase("[]")]
    [TestCase("""{ "Theme": "Pink", "Newer": 1 }""")]
    [TestCase("""{ "Theme": "7" }""")]
    [TestCase("""{ "Skipped": "Discard, Pink", "OnSwitch": "9" }""")]
    [TestCase("""{ "Window": 3 }""")]
    [TestCase("""{ "Window": { "X": 1, "Y": 1, "Width": 0, "Height": 700 } }""")]
    [TestCase("""{ "Window": { "X": 1e300, "Y": 1, "Width": 900, "Height": 700 } }""")]
    public void Deserialize_WrongOrUnknownValues_KeepsDefaults(string text) =>
        Assert.That(SettingsStore.Deserialize(text), Is.EqualTo(new AppSettings()));
}