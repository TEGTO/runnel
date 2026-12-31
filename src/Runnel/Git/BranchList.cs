namespace Runnel.Git;

// A branch of the remote has the remote in its name, such as "origin/main". Upstream is what a branch here follows; Remote and RemoteName are its two parts.
internal sealed record Branch(string Name, string Tip, DateTimeOffset At, bool IsRemote = false, string? Upstream = null, string? Remote = null, string? RemoteName = null);

// Remote is the one in use: that of the current branch, else "origin", else the first one. Recent has names, the last one first.
internal sealed record BranchList(IReadOnlyList<Branch> Local, IReadOnlyList<Branch> OfRemote, string? Remote, Branch? Default, IReadOnlyList<string> Recent)
{
    public static readonly BranchList None = new([], [], null, null, []);

    public string? RemoteUrl { get; init; }

    // The commits that have one.
    public IReadOnlySet<string> Tagged { get; init; } = new HashSet<string>();

    public IReadOnlySet<string> Tags { get; init; } = new HashSet<string>();

    // Another one whenever any branch or tag has moved, came or went.
    public int Fingerprint { get; init; }

    public DateTimeOffset? FetchedAt { get; init; }

    public Operation? Operation { get; init; }

    // The newest one first.
    public IReadOnlyList<Stash> Stashes { get; init; } = [];

    // The folder these were read in.
    public string? Root { get; init; }

    // All folders of the repository, also the open one.
    public IReadOnlyList<Worktree> Worktrees { get; init; } = [];

    // Those of the remote that nothing here follows, because they would be there twice.
    public IEnumerable<Branch> All => [.. Local, .. OfRemote.Where(r => !Local.Any(l => l.Upstream == r.Name || l.Name == r.RemoteName))];

    public Branch? Find(string? name) => name == null ? null : Local.FirstOrDefault(b => b.Name == name);

    // The other folder where it is checked out. Git allows only one.
    public Worktree? WorktreeOf(Branch branch) => branch.IsRemote ? null : Worktrees.FirstOrDefault(w => w.Branch == branch.Name && !w.IsAt(Root));

    // Where its upstream is, as far as is known here. Null when it has none or the remote has it no more.
    public Branch? UpstreamOf(Branch branch) => branch.Upstream == null ? null : OfRemote.FirstOrDefault(b => b.Name == branch.Upstream);
}