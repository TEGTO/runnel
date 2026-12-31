using Runnel.People;
using System.Globalization;

namespace Runnel.Git;

// Tags and Branches are the names of those at this commit.
internal sealed record Commit(string Hash, IReadOnlyList<string> Parents, string Author, string Address, DateTimeOffset At, string Summary)
{
    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<string> Branches { get; init; } = [];

    // The author first, then who else is named in the message.
    public IReadOnlyList<Person> People { get; init; } = [new(Author, Address)];

    public bool IsMerge => Parents.Count > 1;

    public string ShortHash => Hash[..Math.Min(7, Hash.Length)];
}

// Which part of the history. IsGraph wants children always above their parents, for which Git has to look at all of it first.
internal sealed record HistoryRequest(bool IsAllBranches, bool IsGraph, string Search, int Skip, int Count);

// One commit, or everything a row of commits has changed together. From is what it is compared with, null for nothing at all.
internal sealed record CommitChanges(string? From, string To, string Message, IReadOnlyList<ChangedFile> Files, int Added, int Deleted)
{
    // Only for a stash: the commit that has the files Git didn't know, and which ones these are.
    public (string Commit, IReadOnlySet<ChangedFile> Files)? Untracked { get; init; }

    // What has to be compared for the diff of a file.
    public (string? From, string To) SidesOf(ChangedFile file) => Untracked is var (commit, files) && files.Contains(file) ? (null, commit) : (From, To);
}

internal sealed class HistoryReader(GitRunner git, string root)
{
    private const int MaxOutput = 64 << 20;
    // Shown as soon as they are there; the others follow.
    private const int FirstRows = 60;
    private const int Fields = 8;
    private const char Between = '\x1f';
    // Enough to find everybody who still works on it.
    private const int MostCommits = 10_000;
    private const string TagPrefix = "tag: refs/tags/";
    private const string BranchPrefix = "refs/heads/";
    private const string RemotePrefix = "refs/remotes/";
    private const string HeadPrefix = "HEAD -> ";

    // Calls back with the rows in parts. Returns whether that was the end of the history.
    public async Task<bool> ReadAsync(HistoryRequest request, Action<IReadOnlyList<Commit>> found, CancellationToken cancel)
    {
        var isSearch = request.Search.Length > 0;
        // A search looks at the whole message, and reads until there is enough.
        string[] arguments =
        [
            "log", "-z", "--no-show-signature", "--decorate=full", "--encoding=UTF-8", $"--format=%H%x00%P%x00%aN%x00%aE%x00%at%x00%D%x00%(trailers:key=Co-Authored-By,valueonly,unfold,separator=%x1f)%x00{(isSearch ? "%s%n%b" : "%s")}",
            .. isSearch ? Array.Empty<string>() : [$"--skip={request.Skip}", $"--max-count={request.Count}"],
            .. request.IsGraph ? ["--topo-order"] : Array.Empty<string>(),
            .. request.IsAllBranches ? ["--branches", "--remotes", "HEAD"] : new[] { "HEAD" },
            "--",
        ];
        var (fields, part) = (new List<string>(Fields), new List<Commit>());
        var (count, skipped, isFirst) = (0, 0, true);
        var output = await git.StreamAsync(root, arguments, field =>
        {
            fields.Add(field);
            if (fields.Count < Fields)
            {
                return true;
            }

            var isWanted = !isSearch || IsMatch(fields, request.Search);
            if (isWanted && isSearch && skipped < request.Skip)
            {
                skipped++;
                isWanted = false;
            }

            if (isWanted)
            {
                part.Add(Parse(fields));
                count++;
            }

            fields.Clear();
            if (isFirst && part.Count == FirstRows)
            {
                isFirst = false;
                Pass();
            }

            return count < request.Count;
        }, cancel);
        Pass();
        // Stopped by the count, Git ends with an error of its own.
        _ = count < request.Count ? RepositoryReader.Checked(output) : output;
        return count < request.Count;

        void Pass()
        {
            found(part);
            part = [];
        }
    }

    // What a push of the current branch sends, also what came from another branch that is on the remote. Of other branches, and of one that was never pushed, what no remote has.
    public async Task<HashSet<string>> ReadUnpushedAsync(bool isAllBranches, CancellationToken cancel)
    {
        var upstream = await git.RunAsync(root, ["rev-parse", "--verify", "--quiet", "@{upstream}"], MaxOutput, cancel);
        var isPublished = upstream.ExitCode == 0;
        var unpushed = isPublished ? await ReadAsync("HEAD", "--not", upstream.Text.Trim()) : [];
        if (isAllBranches || !isPublished)
        {
            unpushed.UnionWith(await ReadAsync(isAllBranches ? "--branches" : "HEAD", "--not", "--remotes"));
        }

        return unpushed;

        async Task<HashSet<string>> ReadAsync(params string[] which) =>
            RepositoryReader.Checked(await git.RunAsync(root, ["rev-list", .. which], MaxOutput, cancel)).Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
    }

    // Oldest and newest are the same for a single commit. A merge is compared with the branch it was made on.
    public async Task<CommitChanges> ReadChangesAsync(Commit oldest, Commit newest, CancellationToken cancel)
    {
        var from = oldest.Parents.Count > 0 ? oldest.Parents[0] : null;
        var message = oldest == newest ? git.RunAsync(root, ["log", "-1", "--no-show-signature", "--encoding=UTF-8", "--format=%b", newest.Hash], MaxOutput, cancel) : null;
        var output = await git.RunAsync(root, ChangesBetween(from ?? RepositoryReader.EmptyTree, newest.Hash), MaxOutput, cancel);
        var (files, added, deleted) = ParseChanges(RepositoryReader.Checked(output).Text);
        return new CommitChanges(from, newest.Hash, message == null ? string.Empty : Trailers.Split(RepositoryReader.Checked(await message).Text.Trim()).Text, files, added, deleted);
    }

    // Git keeps new files in a commit of their own, which is only there when there were any.
    public async Task<CommitChanges> ReadStashAsync(string commit, CancellationToken cancel)
    {
        var reading = git.RunAsync(root, ChangesBetween($"{commit}^1", commit), MaxOutput, cancel);
        var added = await git.RunAsync(root, ChangesBetween(RepositoryReader.EmptyTree, $"{commit}^3"), MaxOutput, cancel);
        var (known, plus, minus) = ParseChanges(RepositoryReader.Checked(await reading).Text);
        var (files, lines, _) = added.ExitCode == 0 ? ParseChanges(added.Text) : ([], 0, 0);
        return new CommitChanges($"{commit}^1", commit, string.Empty, [.. known.Concat(files).OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)], plus + lines, minus)
        {
            Untracked = ($"{commit}^3", files.ToHashSet()),
        };
    }

    // In the same order.
    public async Task<IReadOnlyList<string>> ReadMessagesAsync(IReadOnlyList<string> commits)
    {
        var output = await git.RunAsync(root, ["log", "--no-walk=unsorted", "--no-show-signature", "--encoding=UTF-8", "--format=%B%x00", .. commits], MaxOutput, CancellationToken.None);
        return [.. RepositoryReader.Checked(output).Text.Split('\0').Take(commits.Count).Select(m => m.Trim())];
    }

    // Of all branches, those with the most commits first, also those who are only co-authors.
    public async Task<IReadOnlyList<Person>> ReadPeopleAsync()
    {
        var output = await git.RunAsync(root, ["shortlog", "--summary", "--numbered", "--email", "--group=author", "--group=trailer:co-authored-by", $"--max-count={MostCommits}", "--branches", "--remotes"], MaxOutput, CancellationToken.None);
        return Trailers.Distinct(RepositoryReader.Checked(output).Text.Split('\n').Select(l => Person.Parse(l[(l.IndexOf('\t') + 1)..])).OfType<Person>());
    }

    private static string[] ChangesBetween(string from, string to) => ["diff", "--raw", "--numstat", "-z", "--no-abbrev", "--no-ext-diff", "--no-textconv", "--find-renames", from, to, "--"];

    // First ":old-mode new-mode old new letter NUL path NUL [new path NUL]" for every file, then "added TAB deleted TAB path NUL".
    public static (IReadOnlyList<ChangedFile> Files, int Added, int Deleted) ParseChanges(string output)
    {
        var parts = output.Split('\0');
        var files = new List<ChangedFile>();
        var i = 0;
        while (i < parts.Length && parts[i].StartsWith(':'))
        {
            var kind = parts[i][(parts[i].LastIndexOf(' ') + 1)..][0];
            var path = parts[i + 1];
            if (kind is 'R' or 'C')
            {
                files.Add(new ChangedFile(parts[i + 2], kind == 'R' ? ChangeKind.Renamed : ChangeKind.New, OldPath: kind == 'R' ? path : null));
                i += 3;
                continue;
            }

            files.Add(new ChangedFile(path, kind switch
            {
                'A' => ChangeKind.New,
                'D' => ChangeKind.Deleted,
                _ => ChangeKind.Modified,
            }));
            i += 2;
        }

        // A binary file has "-" for both. The two paths of a renamed file stand alone, without tabs in front.
        var counts = parts.Skip(i).Select(p => p.Split('\t', 3)).Where(p => p.Length == 3).ToList();
        return ([.. files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)], counts.Sum(c => Number(c[0])), counts.Sum(c => Number(c[1])));
    }

    public static Commit Parse(IReadOnlyList<string> fields)
    {
        var refs = fields[5].Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(r => r.StartsWith(HeadPrefix, StringComparison.Ordinal) ? r[HeadPrefix.Length..] : r).ToList();
        var message = fields[7].TrimStart();
        var coAuthors = fields[6].Split(Between, StringSplitOptions.RemoveEmptyEntries).Select(Person.Parse).OfType<Person>();
        return new Commit(fields[0], fields[1].Split(' ', StringSplitOptions.RemoveEmptyEntries), fields[2], fields[3], DateTimeOffset.FromUnixTimeSeconds(long.TryParse(fields[4], CultureInfo.InvariantCulture, out var at) ? at : 0), message.Split('\n')[0])
        {
            Tags = [.. refs.Where(r => r.StartsWith(TagPrefix, StringComparison.Ordinal)).Select(r => r[TagPrefix.Length..])],
            Branches = BranchesIn(refs),
            People = Trailers.Distinct(coAuthors.Prepend(new Person(fields[2], fields[3]))),
        };
    }

    // Those of a remote only where the one here is somewhere else.
    private static IReadOnlyList<string> BranchesIn(List<string> refs)
    {
        var here = refs.Where(r => r.StartsWith(BranchPrefix, StringComparison.Ordinal)).Select(r => r[BranchPrefix.Length..]).ToList();
        var remote = refs.Where(r => r.StartsWith(RemotePrefix, StringComparison.Ordinal) && !r.EndsWith("/HEAD", StringComparison.Ordinal)).Select(r => r[RemotePrefix.Length..]);
        return [.. here, .. remote.Where(r => !here.Contains(r[(r.IndexOf('/') + 1)..]))];
    }

    private static bool IsMatch(List<string> fields, string search) =>
        fields[0].StartsWith(search, StringComparison.OrdinalIgnoreCase)
        || fields[2].Contains(search, StringComparison.OrdinalIgnoreCase)
        || fields[3].Contains(search, StringComparison.OrdinalIgnoreCase)
        || fields[7].Contains(search, StringComparison.OrdinalIgnoreCase)
        || (fields[5].Contains(TagPrefix, StringComparison.Ordinal) && Parse(fields).Tags.Any(t => t.Contains(search, StringComparison.OrdinalIgnoreCase)));

    private static int Number(string text) => int.TryParse(text, CultureInfo.InvariantCulture, out var number) ? number : 0;
}