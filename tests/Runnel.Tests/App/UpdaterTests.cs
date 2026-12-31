using Runnel.App;
using System.Security.Cryptography;
using System.Text;

namespace Runnel.Tests.App;

public sealed class UpdaterTests
{
    private static readonly string Hash = new('A', 64);
    private static readonly byte[] Package = "a package"u8.ToArray();

    private readonly List<string> _asked = [];
    private string _root = null!;
    private string _list = null!;
    private byte[] _sent = null!;

    [SetUp]
    public void SetUp()
    {
        _asked.Clear();
        _root = Directory.CreateTempSubdirectory("runnel-update-").FullName;
        _list = List(("0.6.0", Convert.ToHexString(SHA256.HashData(Package))));
        _sent = Package;
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    [Test]
    public void Fetch_NewerVersion_IsDownloadedOnce()
    {
        var updater = Create("0.5.0");

        var first = updater.Fetch();
        var second = updater.Fetch();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(new Update(new Version(0, 6, 0), Path.Combine(_root, "packages", "Runnel-0.6.0-full.nupkg"))));
            Assert.That(second, Is.EqualTo(first));
            Assert.That(File.ReadAllBytes(first!.Package), Is.EqualTo(Package));
            Assert.That(_asked, Is.EqualTo(["/TEGTO/runnel/releases/latest/download/releases.win.json", "/TEGTO/runnel/releases/download/v0.6.0/Runnel-0.6.0-full.nupkg", "/TEGTO/runnel/releases/latest/download/releases.win.json"]));
        }
    }

    [TestCase("0.6.0")]
    [TestCase("0.10.0")]
    public void Fetch_NothingNewer_IsNull(string current)
    {
        var update = Create(current).Fetch();

        Assert.That((update, _asked.Count), Is.EqualTo(((Update?)null, 1)));
    }

    [Test]
    public void Fetch_DamagedPackage_IsThrownAway()
    {
        _sent = "something else"u8.ToArray();

        Assert.That(() => Create("0.5.0").Fetch(), Throws.InstanceOf<IOException>());
        Assert.That(Directory.GetFiles(_root, "*", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public void Fetch_NoAnswer_Throws() =>
        Assert.That(() => new Updater(_root, new Version(0, 5, 0), (_, _) => null).Fetch(), Throws.InstanceOf<IOException>());

    [Test]
    public void Newest_SeveralEntries_IsTheHighestFullOne()
    {
        var list = List(("0.9.0", Hash), ("0.10.0", Hash)).Replace("]}", """,{"PackageId":"Runnel","Version":"0.11.0","Type":"Delta","SHA256":"x"},{"PackageId":"Other","Version":"2.0.0","Type":"Full"}]}""", StringComparison.Ordinal);

        Assert.That(Updater.Newest(list), Is.EqualTo((new Version(0, 10, 0), Hash)));
    }

    [TestCase("")]
    [TestCase("[]")]
    [TestCase("{\"Assets\":1}")]
    [TestCase("{\"Assets\":[1,{\"PackageId\":\"Runnel\",\"Type\":\"Full\",\"Version\":\"..\\\\1\"}]}")]
    public void Newest_NothingUsable_IsNull(string list) => Assert.That(Updater.Newest(list), Is.Null);

    [Test]
    public void Arguments_WithAndWithoutRestart_WaitForThisProgram()
    {
        var update = new Update(new Version(1, 0, 0), "a.nupkg");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(string.Join(' ', Updater.Arguments(update, restarts: true, 7)), Is.EqualTo("--silent apply --waitPid 7 --package a.nupkg"));
            Assert.That(string.Join(' ', Updater.Arguments(update, restarts: false, 7)), Is.EqualTo("--silent apply --waitPid 7 --package a.nupkg --norestart"));
        }
    }

    [Test]
    public void ForThisCopy_NotInstalled_IsNull() => Assert.That(Updater.ForThisCopy(new Version(1, 0), (_, _) => null), Is.Null);

    private Updater Create(string current) => new(_root, Version.Parse(current), (address, target) =>
    {
        _asked.Add(address.AbsolutePath);
        target.Write(address.AbsolutePath.EndsWith(".json", StringComparison.Ordinal) ? Encoding.UTF8.GetBytes(_list) : _sent);
        return 200;
    });

    private static string List(params (string Version, string Hash)[] versions) =>
        $$"""{"Assets":[{{string.Join(',', versions.Select(v => $$"""{"PackageId":"Runnel","Version":"{{v.Version}}","Type":"Full","FileName":"..\\x.nupkg","SHA256":"{{v.Hash}}"}"""))}}]}""";
}