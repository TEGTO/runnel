using System.Globalization;

namespace Runnel.Diff;

internal static class DiffParser
{
    // Reads the patch of one file.
    public static FileDiff Parse(string patch)
    {
        var lines = new List<DiffLine>();
        string? note = null;
        // Told by the block's header, because a deleted line "-- x" looks like the start of another file.
        int oldNumber = 0, newNumber = 0, oldLeft = 0, newLeft = 0;
        foreach (var range in Lines(patch))
        {
            var start = range.Start.Value;
            var line = patch.AsSpan(range);
            if (line.StartsWith("\\"))
            {
                lines.Add(new DiffLine(DiffLineKind.Remark, 0, 0, start + 2, Math.Max(0, line.Length - 2)));
            }
            else if (oldLeft > 0 || newLeft > 0)
            {
                Add(line, start);
            }
            else if (line.StartsWith("@@"))
            {
                (oldNumber, oldLeft, newNumber, newLeft) = ReadHeader(line);
                lines.Add(new DiffLine(DiffLineKind.Block, 0, 0, start, line.TrimEnd('\r').Length));
            }
            else
            {
                note ??= NoteIn(line);
            }
        }

        return new FileDiff(lines.Count == 0 ? string.Empty : patch, lines, lines.Count > 0 ? null : note ?? "The content has not changed.");

        void Add(ReadOnlySpan<char> line, int start)
        {
            // Some tools strip the space of an empty unchanged line.
            var kind = line.IsEmpty ? ' ' : line[0];
            var length = Math.Max(0, line.TrimEnd('\r').Length - 1);
            var isOld = kind != '+';
            var isNew = kind != '-';
            var lineKind = kind switch
            {
                '+' => DiffLineKind.Added,
                '-' => DiffLineKind.Deleted,
                _ => DiffLineKind.Unchanged,
            };
            lines.Add(new DiffLine(lineKind, isOld ? oldNumber : 0, isNew ? newNumber : 0, length == 0 ? start : start + 1, length));
            (oldNumber, oldLeft) = isOld ? (oldNumber + 1, oldLeft - 1) : (oldNumber, oldLeft);
            (newNumber, newLeft) = isNew ? (newNumber + 1, newLeft - 1) : (newNumber, newLeft);
        }
    }

    // A file Git doesn't know yet: everything in it is new.
    public static FileDiff ForNewFile(string content)
    {
        if (content.Length == 0)
        {
            return FileDiff.Only("The file is empty.");
        }

        var lines = new List<DiffLine>();
        foreach (var range in Lines(content))
        {
            lines.Add(new DiffLine(DiffLineKind.Added, 0, lines.Count + 1, range.Start.Value, content.AsSpan(range).TrimEnd('\r').Length));
        }

        return new FileDiff(content, lines);
    }

    // Without the empty one after a final line break.
    private static MemoryExtensions.SpanSplitEnumerator<char> Lines(string text) =>
        (text.EndsWith('\n') ? text.AsSpan(0, text.Length - 1) : text.AsSpan()).Split('\n');

    private static string? NoteIn(ReadOnlySpan<char> line) => line switch
    {
        _ when line.StartsWith("Binary files ") => "This binary file has changed.",
        _ when line.StartsWith("new mode ") => "Only the file mode has changed.",
        _ when line.StartsWith("new file ") => "The file is empty.",
        _ when line.StartsWith("deleted file ") => "The file was empty.",
        _ when line.StartsWith("rename to ") => "The file was renamed without changing its content.",
        _ => null,
    };
    // @@ -12,7 +12,9 @@, where a count of 1 is left out.
    private static (int OldNumber, int OldCount, int NewNumber, int NewCount) ReadHeader(ReadOnlySpan<char> line)
    {
        var minus = line.IndexOf('-');
        var plus = line.IndexOf('+');
        var (oldNumber, oldCount) = Range(line[(minus + 1)..(plus - 1)]);
        var after = line[(plus + 1)..];
        var (newNumber, newCount) = Range(after[..after.IndexOf(' ')]);
        return (oldNumber, oldCount, newNumber, newCount);
    }

    private static (int Number, int Count) Range(ReadOnlySpan<char> text)
    {
        var comma = text.IndexOf(',');
        return comma < 0
            ? (int.Parse(text, CultureInfo.InvariantCulture), 1)
            : (int.Parse(text[..comma], CultureInfo.InvariantCulture), int.Parse(text[(comma + 1)..], CultureInfo.InvariantCulture));
    }
}