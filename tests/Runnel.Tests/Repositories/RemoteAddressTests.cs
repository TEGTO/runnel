using Runnel.Repositories;

namespace Runnel.Tests.Repositories;

public sealed class RemoteAddressTests
{
    [TestCase("https://gitlab.example/team/app.git", "gitlab.example/team", "https://gitlab.example/team/app")]
    [TestCase("https://user:secret@gitlab.example/team/sub/app", "gitlab.example/team/sub", "https://gitlab.example/team/sub/app")]
    [TestCase("git@github.example:someone/app.git", "github.example/someone", "https://github.example/someone/app")]
    [TestCase("ssh://git@gitlab.example:2222/team/app.git", "gitlab.example/team", "https://gitlab.example/team/app")]
    public void Parse_AddressOfAHost_GivesOwnerAndPage(string url, string owner, string page)
    {
        var address = RemoteAddress.Parse(url);

        Assert.That((address!.Owner, address.WebPage), Is.EqualTo((owner, page)));
    }

    [TestCase(@"C:\repos\app.git")]
    [TestCase("../app")]
    [TestCase("file:///C:/Windows/System32/calc.exe")]
    [TestCase("javascript://x/a/b")]
    [TestCase("https://gitlab.example/")]
    [TestCase("https://gitlab.example/app")]
    [TestCase("")]
    public void Parse_NothingWithAPage_ReturnsNull(string url) => Assert.That(RemoteAddress.Parse(url), Is.Null);
}