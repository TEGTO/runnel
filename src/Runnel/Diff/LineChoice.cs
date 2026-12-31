namespace Runnel.Diff;

internal enum TickState
{
    Off,
    Some,
    On,
}

// Which of the changed lines of a file are meant. Knows the others, because mostly there are none.
internal sealed class LineChoice(FileDiff diff, IReadOnlySet<int> leftOut)
{
    private readonly int _changes = diff.Lines.Count(l => l.IsChange);

    public FileDiff Diff => diff;

    public TickState State
    {
        get
        {
            if (leftOut.Count == 0)
            {
                return TickState.On;
            }

            return leftOut.Count == _changes ? TickState.Off : TickState.Some;
        }
    }

    public static LineChoice All(FileDiff diff) => new(diff, new HashSet<int>());

    public static LineChoice None(FileDiff diff) => Only(diff, []);

    public static LineChoice Only(FileDiff diff, IEnumerable<int> lines)
    {
        var leftOut = Enumerable.Range(0, diff.Lines.Count).Where(i => diff.Lines[i].IsChange).ToHashSet();
        leftOut.ExceptWith(lines);
        return new(diff, leftOut);
    }

    public bool Has(int line) => diff.Lines[line].IsChange && !leftOut.Contains(line);

    // Both ends belong to it, in any order. Only is for one kind of them. Lines without a change stay what they are.
    public LineChoice With(int from, int to, bool isChosen, DiffLineKind? only = null)
    {
        var changed = leftOut.ToHashSet();
        for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++)
        {
            if (diff.Lines[i].IsChange && (only ?? diff.Lines[i].Kind) == diff.Lines[i].Kind)
            {
                _ = isChosen ? changed.Remove(i) : changed.Add(i);
            }
        }

        return new(diff, changed);
    }

    // The neighbouring changes a line belongs to.
    public (int First, int Last) BlockAt(int line)
    {
        var (first, last) = (line, line);
        while (first > 0 && IsPart(first - 1))
        {
            first--;
        }

        while (last < diff.Lines.Count - 1 && IsPart(last + 1))
        {
            last++;
        }

        return (first, last);

        bool IsPart(int i) => diff.Lines[i].Kind is DiffLineKind.Added or DiffLineKind.Deleted or DiffLineKind.Remark;
    }

    public TickState StateOf(int first, int last)
    {
        if (leftOut.Count == 0)
        {
            return TickState.On;
        }

        var (some, all) = (false, true);
        for (var i = first; i <= last; i++)
        {
            if (diff.Lines[i].IsChange)
            {
                some |= Has(i);
                all &= Has(i);
            }
        }

        if (all)
        {
            return TickState.On;
        }

        return some ? TickState.Some : TickState.Off;
    }

    // After the file has changed again: lines that were left out stay out wherever they are now, and new ones are taken.
    public LineChoice MovedTo(FileDiff newer)
    {
        if (newer.Text == diff.Text)
        {
            return new(newer, leftOut);
        }

        // The same text can stand in several places: the first one there is the first one here.
        var known = new Dictionary<(DiffLineKind, string), Queue<bool>>();
        for (var i = 0; i < diff.Lines.Count && leftOut.Count > 0; i++)
        {
            if (diff.Lines[i].IsChange)
            {
                var key = KeyOf(diff, i);
                if (!known.TryGetValue(key, out var places))
                {
                    known[key] = places = [];
                }

                places.Enqueue(leftOut.Contains(i));
            }
        }

        return new(newer, Enumerable.Range(0, newer.Lines.Count).Where(i => newer.Lines[i].IsChange && known.TryGetValue(KeyOf(newer, i), out var places) && places.TryDequeue(out var isOut) && isOut).ToHashSet());
    }

    private static (DiffLineKind, string) KeyOf(FileDiff diff, int line) => (diff.Lines[line].Kind, diff.TextOf(diff.Lines[line]).ToString());
}