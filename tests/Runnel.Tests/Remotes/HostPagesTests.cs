using Runnel.Remotes;

namespace Runnel.Tests.Remotes;

public sealed class HostPagesTests
{
    [TestCase("git@github.com:me/it.git", "GitHub", "https://github.com/me/it/tree/feat/%23%201", "https://github.com/me/it/compare/feat/%23%201?expand=1", "https://github.com/me/it/pull/7")]
    [TestCase("https://gitlab.com/group/sub/it.git", "GitLab", "https://gitlab.com/group/sub/it/-/tree/feat/%23%201", "https://gitlab.com/group/sub/it/-/merge_requests/new?merge_request%5Bsource_branch%5D=feat%2F%23%201", "https://gitlab.com/group/sub/it/-/merge_requests/7")]
    [TestCase("ssh://git@code.example.com:2222/me/it", "code.example.com", "https://code.example.com/me/it/-/tree/feat/%23%201", "https://code.example.com/me/it/-/merge_requests/new?merge_request%5Bsource_branch%5D=feat%2F%23%201", "https://code.example.com/me/it/-/merge_requests/7")]
    public void For_KnownKindsOfHosts_BuildsTheirPages(string address, string name, string branch, string newRequest, string request)
    {
        var pages = HostPages.For(address)!;

        Assert.That((pages.HostName, pages.Branch("feat/# 1"), pages.NewRequest("feat/# 1"), pages.Request("7")), Is.EqualTo((name, branch, newRequest, request)));
    }

    [TestCase(null)]
    [TestCase(@"C:\folder\it.git")]
    [TestCase("file:///C:/folder/it.git")]
    public void For_AddressWithoutPages_IsNull(string? address) => Assert.That(HostPages.For(address), Is.Null);
}