using Runnel.Repositories;

namespace Runnel.Remotes;

// The pages of a repository on GitHub or GitLab. Anything that doesn't call itself GitHub is taken for a GitLab, which is the one people host themselves.
internal sealed record HostPages(RemoteAddress Address)
{
    public bool IsGitHub => Address.Host.Contains("github", StringComparison.OrdinalIgnoreCase);

    public string HostName
    {
        get
        {
            if (IsGitHub)
            {
                return "GitHub";
            }

            return Address.Host.Contains("gitlab", StringComparison.OrdinalIgnoreCase) ? "GitLab" : Address.Host;
        }
    }

    public string RequestName => IsGitHub ? "pull request" : "merge request";

    // Null when the remote has no pages, such as a folder.
    public static HostPages? For(string? address) => address != null && RemoteAddress.Parse(address) is { } parsed ? new HostPages(parsed) : null;

    public string Branch(string name) => $"{Address.WebPage}{(IsGitHub ? string.Empty : "/-")}/tree/{Escaped(name)}";

    public string Commit(string hash) => $"{Address.WebPage}{(IsGitHub ? string.Empty : "/-")}/commit/{hash}";

    public string Request(string number) => $"{Address.WebPage}{(IsGitHub ? "/pull/" : "/-/merge_requests/")}{number}";

    public string NewRequest(string branch) => IsGitHub
        ? $"{Address.WebPage}/compare/{Escaped(branch)}?expand=1"
        : $"{Address.WebPage}/-/merge_requests/new?merge_request%5Bsource_branch%5D={Uri.EscapeDataString(branch)}";

    private static string Escaped(string name) => string.Join('/', name.Split('/').Select(Uri.EscapeDataString));
}