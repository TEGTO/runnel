using System.Text;

namespace Runnel.Git;

// How the last commits of a branch are to be made anew, the oldest first. A joined one becomes a part of the commit before it.
internal sealed class RebasePlan
{
    private readonly IReadOnlyList<(string Hash, bool IsJoined)> _steps;

    // The parameter rows are the commits as they are now, the newest first.
    private RebasePlan(IReadOnlyList<string> rows, IReadOnlyList<(string Hash, bool IsJoined)> steps)
    {
        // Those that stay what they are.
        var same = 0;
        while (same < steps.Count && steps[same] == (rows[^(same + 1)], false) && (same + 1 == steps.Count || !steps[same + 1].IsJoined))
        {
            same++;
        }

        (_steps, Rows, Base) = ([.. steps.Skip(same)], [.. rows.Take(rows.Count - same)], same == 0 ? null : rows[^same]);
    }

    // The commits that are made anew, as they are now, the newest first.
    public IReadOnlyList<string> Rows { get; }

    // The last commit that stays, or null when none of the rows does.
    public string? Base { get; }

    public bool IsEmpty => _steps.Count == 0;

    // All of them become one, where the target is.
    public static RebasePlan Squash(IReadOnlyList<string> rows, IReadOnlySet<string> squashed, string target)
    {
        var steps = new List<(string, bool)>();
        foreach (var hash in rows.Reverse())
        {
            if (hash == target)
            {
                steps.AddRange(rows.Reverse().Where(h => h == target || squashed.Contains(h)).Select((h, i) => (h, i > 0)));
            }
            else if (!squashed.Contains(hash))
            {
                steps.Add((hash, false));
            }
        }

        return new RebasePlan(rows, steps);
    }

    // They go between the rows At - 1 and At, in the order they have now.
    public static RebasePlan Move(IReadOnlyList<string> rows, IReadOnlySet<string> moved, int at) => new(rows,
    [
        .. rows.Skip(at).Reverse().Where(h => !moved.Contains(h)).Select(h => (h, false)),
        .. rows.Reverse().Where(moved.Contains).Select(h => (h, false)),
        .. rows.Take(at).Reverse().Where(h => !moved.Contains(h)).Select(h => (h, false)),
    ]);

    // For Git. Message is the blob that has the one of the joined commit.
    // Read from there and not from a file, so that it is still there when somebody goes on after conflicts, even much later.
    public string Write(string? message)
    {
        var text = new StringBuilder();
        for (var i = 0; i < _steps.Count; i++)
        {
            _ = text.Append(_steps[i].IsJoined ? "fixup " : "pick ").Append(_steps[i].Hash).Append('\n');
            if (_steps[i].IsJoined && (i + 1 == _steps.Count || !_steps[i + 1].IsJoined))
            {
                _ = text.Append($"exec git cat-file blob {message} | git commit --amend --allow-empty --no-verify --quiet --cleanup=whitespace --file=-\n");
            }
        }

        return text.ToString();
    }
}