using Runnel.Native;
using Runnel.People;
using Runnel.Settings;
using Runnel.Tests.Shared;
using System.Security.Cryptography;
using System.Text;

namespace Runnel.Tests.People;

public sealed class PictureFinderTests
{
    private const string Ada = "ada@example.com";
    private static readonly byte[] Picture = [1, 2, 3];
    private static readonly byte[] Unknown = [9];

    private readonly List<Uri> _asked = [];
    private readonly Dictionary<string, WebAnswer?> _answers = [];
    private TempFolder _folder = null!;
    private PictureFinder _finder = null!;

    [SetUp]
    public void SetUp()
    {
        _asked.Clear();
        _answers.Clear();
        _folder = new TempFolder();
        _finder = Create();
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void Find_KnownOnGitHub_DoesNotAskGravatar()
    {
        _answers["email=ada"] = new WebAnswer(200, Picture);
        _answers["email=nobody"] = new WebAnswer(200, Unknown);

        Assert.That((_finder.Find(Ada, "github.com", PictureSource.All), Hosts), Is.EqualTo((Picture, "avatars.githubusercontent.com avatars.githubusercontent.com")));
    }

    [Test]
    public void Find_GitHubShowsItsPictureForEverybody_AsksGravatar()
    {
        _answers["email="] = new WebAnswer(200, Unknown);
        _answers["gravatar.com"] = new WebAnswer(200, Picture);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_finder.Find(Ada, "github.com", PictureSource.All), Is.EqualTo(Picture));
            Assert.That(_asked[^1].AbsoluteUri, Is.EqualTo($"https://gravatar.com/avatar/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Ada)))}?d=404&s=64"));
        }
    }

    [TestCase("""{"avatar_url":"https://git.example/uploads/1.png"}""", "git.example git.example", 3)]
    [TestCase("""{"avatar_url":"https://secure.gravatar.com/avatar/1"}""", "git.example", 0)]
    [TestCase("""{"avatar_url":"http://git.example/uploads/1.png"}""", "git.example", 0)]
    [TestCase("""{"avatar_url":null}""", "git.example", 0)]
    [TestCase("""{"avatar_url":"\ud800"}""", "git.example", 0)]
    [TestCase("[]", "git.example", 0)]
    [TestCase("<html>", "git.example", 0)]
    public void Find_OnlyFromAGitLab_TakesOnlyItsOwnPictures(string answer, string asked, int length)
    {
        _answers["/api/v4/avatar?email=ada%40example.com"] = new WebAnswer(200, Encoding.UTF8.GetBytes(answer));
        _answers["1.png"] = new WebAnswer(200, Picture);

        Assert.That((_finder.Find(Ada, "git.example", PictureSource.Host)?.Length, Hosts), Is.EqualTo((length, asked)));
    }

    [TestCase(null, nameof(PictureSource.Host))]
    [TestCase("github.company.example", nameof(PictureSource.Host))]
    [TestCase("no host", nameof(PictureSource.Host))]
    [TestCase("github.com", nameof(PictureSource.None))]
    public void Find_NobodyMayBeAsked_AsksNobody(string? host, string source) =>
        Assert.That((_finder.Find(Ada, host, Enum.Parse<PictureSource>(source))?.Length, _asked.Count), Is.EqualTo((0, 0)));

    [Test]
    public void Find_AskedAgain_KnowsWhatWasFoundAndWhatWasNot()
    {
        _answers["gravatar.com"] = new WebAnswer(200, Picture);
        _ = _finder.Find(Ada, "git.example", PictureSource.All);
        var asked = _asked.Count;

        var later = Create();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((later.Find(Ada, "git.example", PictureSource.All), later.Find(Ada, "git.example", PictureSource.Host)?.Length, _asked.Count), Is.EqualTo((Picture, 0, asked)));
            Assert.That(Directory.GetFiles(_folder.Path).Select(Path.GetFileName), Has.None.Contains("ada"));
        }
    }

    [Test]
    public void Find_KeptForLong_AsksAgain()
    {
        _answers["gravatar.com"] = new WebAnswer(200, Picture);
        _ = _finder.Find(Ada, null, PictureSource.All);
        File.SetLastWriteTimeUtc(Directory.GetFiles(_folder.Path).Single(), DateTime.UtcNow.AddDays(-8));

        _ = Create().Find(Ada, null, PictureSource.All);

        Assert.That(_asked, Has.Count.EqualTo(2));
    }

    [Test]
    public void Find_HostSendsElsewhere_HasNone()
    {
        _answers["git.example"] = new WebAnswer(302, []);

        Assert.That((_finder.Find(Ada, "git.example", PictureSource.Host)?.Length, _asked.Count), Is.EqualTo((0, 1)));
    }

    [TestCase(0)]
    [TestCase(500)]
    [TestCase(429)]
    public void Find_HostDoesNotAnswer_KeepsNothingAndLeavesItAlone(int status)
    {
        _answers["https://"] = status == 0 ? null : new WebAnswer(status, Picture);

        var first = _finder.Find(Ada, null, PictureSource.All);
        var second = _finder.Find("bob@example.com", null, PictureSource.All);

        Assert.That((first, second, _asked.Count, Directory.GetFiles(_folder.Path).Length), Is.EqualTo(((byte[]?)null, (byte[]?)null, 2, 0)));
    }

    [Test]
    public void Find_OnlyTheHostDoesNotAnswer_TakesTheOneOfGravatarOrDoesNotKnow()
    {
        _answers["git.example"] = null;
        _answers[Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Ada)))] = new WebAnswer(200, Picture);

        Assert.That((_finder.Find(Ada, "git.example", PictureSource.All), _finder.Find("bob@example.com", "git.example", PictureSource.All)), Is.EqualTo((Picture, (byte[]?)null)));
    }

    private string Hosts => string.Join(' ', _asked.Select(a => a.Host));

    // The first answer whose text is in the address.
    private PictureFinder Create() => new(_folder.Path, page =>
    {
        _asked.Add(page);
        return _answers.Where(a => page.AbsoluteUri.Contains(a.Key, StringComparison.Ordinal)).Select(a => a.Value).DefaultIfEmpty(new WebAnswer(404, [])).First();
    });
}