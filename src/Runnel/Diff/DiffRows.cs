namespace Runnel.Diff;

// Where the unchanged lines go that a button shows: after the block above, before the one below, or both because there are only few.
[Flags]
internal enum Expander
{
    None = 0,
    Up = 1,
    Down = 2,
    All = 4,
}

// Index is its place in the diff, or -1 for one that Git left out. Partner is the line it became or was before, or -1.
internal readonly record struct ShownLine(DiffLineKind Kind, int OldNumber, int NewNumber, int Index = -1, int Partner = -1, bool HasNoBreak = false);

// In one column everything is on the left. A row with a header has no lines, and stands for those that are left out in the gap.
internal readonly record struct DiffRow(ShownLine? Left, ShownLine? Right, string? Header = null, int Gap = 0, Expander Expander = Expander.None);

// What of a diff stands in which row, before long lines are wrapped.
internal static class DiffRows
{
    private const int FewLines = 20;

    // The header above lines that belong together, whose numbers grow with what is shown around them.
    private sealed class Header(int row, int oldStart, int newStart, string text)
    {
        public int Row => row;

        public int OldCount { get; set; }

        public int NewCount { get; set; }

        public bool IsChanged { get; set; }

        public string Text => IsChanged ? $"@@ -{oldStart},{OldCount} +{newStart},{NewCount} @@" : text;
    }

    // NewLines is how long the new version is, or -1 while that is not known.
    public static List<DiffRow> Build(FileDiff diff, bool isSplit, Expansion expansion, int newLines)
    {
        var rows = new List<DiffRow>(diff.Lines.Count);
        var headers = new List<Header>();
        // The first lines that were not passed yet.
        var (old, now, gap) = (1, 1, 0);
        var i = NextBlock(diff, 0);
        while (i < diff.Lines.Count)
        {
            var text = diff.TextOf(diff.Lines[i]);
            var (oldNumber, oldCount, newNumber, newCount) = DiffParser.ReadHeader(text);
            // Of no lines, the number is that of the one before.
            var (firstOld, firstNew) = (oldCount == 0 ? oldNumber + 1 : oldNumber, newCount == 0 ? newNumber + 1 : newNumber);
            var hidden = Math.Max(0, firstNew - now);
            var (down, up) = expansion.Of(gap, hidden);
            AddUnchanged(down);
            var left = hidden - down - up;
            if (left > 0 || gap == 0)
            {
                (old, now) = (old + left, now + left);
                headers.Add(new Header(rows.Count, firstOld - up, firstNew - up, text.ToString()));
                rows.Add(new DiffRow(null, null, string.Empty, gap, ExpanderFor(gap, left)));
            }

            AddUnchanged(up);
            var end = NextBlock(diff, i + 1);
            AddBlock(rows, diff, i + 1, end, isSplit);
            headers[^1].OldCount += oldCount;
            headers[^1].NewCount += newCount;
            (old, now, gap, i) = (firstOld + oldCount, firstNew + newCount, gap + 1, end);
        }

        if (headers.Count > 0 && newLines >= now)
        {
            var hidden = newLines - now + 1;
            var (down, up) = expansion.Of(gap, hidden);
            AddUnchanged(down + up);
            if (hidden > down + up)
            {
                rows.Add(new DiffRow(null, null, string.Empty, gap, Expander.Down));
            }
        }

        foreach (var header in headers)
        {
            rows[header.Row] = rows[header.Row] with { Header = header.Text };
        }

        return rows;

        void AddUnchanged(int count)
        {
            for (var added = 0; added < count; added++)
            {
                var line = new ShownLine(DiffLineKind.Unchanged, old++, now++);
                rows.Add(new DiffRow(line, isSplit ? line : null));
            }

            if (count > 0)
            {
                headers[^1].OldCount += count;
                headers[^1].NewCount += count;
                headers[^1].IsChanged = true;
            }
        }
    }

    private static int NextBlock(FileDiff diff, int from)
    {
        while (from < diff.Lines.Count && diff.Lines[from].Kind != DiffLineKind.Block)
        {
            from++;
        }

        return from;
    }

    private static Expander ExpanderFor(int gap, int left) => (gap, left) switch
    {
        (_, 0) => Expander.None,
        (0, _) => Expander.Up,
        (_, <= FewLines) => Expander.All,
        _ => Expander.Up | Expander.Down,
    };

    private static void AddBlock(List<DiffRow> rows, FileDiff diff, int first, int end, bool isSplit)
    {
        var (deleted, added) = (new List<int>(), new List<int>());
        for (var i = first; i < end; i++)
        {
            switch (diff.Lines[i].Kind)
            {
                case DiffLineKind.Deleted:
                    deleted.Add(i);
                    break;
                case DiffLineKind.Added:
                    added.Add(i);
                    break;
                case DiffLineKind.Unchanged:
                    AddChanges(rows, diff, deleted, added, isSplit);
                    var line = Shown(diff, i, -1);
                    rows.Add(new DiffRow(line, isSplit ? line : null));
                    break;
                default:
                    break;
            }
        }

        AddChanges(rows, diff, deleted, added, isSplit);
    }

    // Lines are compared with each other only where as many were added as deleted.
    private static void AddChanges(List<DiffRow> rows, FileDiff diff, List<int> deleted, List<int> added, bool isSplit)
    {
        var (before, after) = deleted.Count == added.Count ? (deleted.ToArray(), added.ToArray()) : ([], []);
        if (isSplit)
        {
            for (var i = 0; i < Math.Max(deleted.Count, added.Count); i++)
            {
                rows.Add(new DiffRow(Old(i), New(i)));
            }
        }
        else
        {
            rows.AddRange(deleted.Select((_, i) => new DiffRow(Old(i), null)));
            rows.AddRange(added.Select((_, i) => new DiffRow(New(i), null)));
        }

        deleted.Clear();
        added.Clear();

        ShownLine? Old(int i) => i < deleted.Count ? Shown(diff, deleted[i], PartnerIn(after, i)) : null;

        ShownLine? New(int i) => i < added.Count ? Shown(diff, added[i], PartnerIn(before, i)) : null;
    }

    private static int PartnerIn(int[] others, int i) => i < others.Length ? others[i] : -1;

    private static ShownLine Shown(FileDiff diff, int index, int partner)
    {
        var line = diff.Lines[index];
        return new ShownLine(line.Kind, line.OldNumber, line.NewNumber, index, partner, index + 1 < diff.Lines.Count && diff.Lines[index + 1].Kind == DiffLineKind.Remark);
    }
}