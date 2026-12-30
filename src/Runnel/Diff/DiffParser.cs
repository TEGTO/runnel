using System.Globalization;
using System.Text;

namespace Runnel.Diff;

internal static class DiffParser
{
    public const string NoFinalBreak = "\\ No newline at end of file";
    private const string Binary = "This binary file has changed.";

    // Reads the patch of one file.
    public static FileDiff Parse(string patch)
    {
        var lines = new List<DiffLine>();
        string? note = null;
        // One line that names a commit, which Git takes only as a whole.
        var isSubmodule = false;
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
                // The last one is the most exact: a file can be renamed and binary.
                note = NoteIn(line) ?? note;
                isSubmodule |= line.EndsWith(" 160000");
            }
        }

        return new FileDiff(lines.Count == 0 ? string.Empty : patch, lines, lines.Count > 0 ? null : note ?? "The content has not changed.")
        {
            HasChoice = !isSubmodule && lines.Count > 0,
            IsBinary = note == Binary,
        };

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
            lines.Add(new DiffLine(lineKind, isOld ? oldNumber : 0, isNew ? newNumber : 0, line.IsEmpty ? start : start + 1, length));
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

        // Written the way Git would, so that it can be used like any other.
        var count = content.AsSpan().Count('\n') + (content.EndsWith('\n') ? 0 : 1);
        var patch = new StringBuilder(content.Length + count + 80).Append(CultureInfo.InvariantCulture, $"@@ -0,0 +1{(count == 1 ? string.Empty : $",{count}")} @@\n");
        foreach (var range in Lines(content))
        {
            _ = patch.Append('+').Append(content.AsSpan(range)).Append('\n');
        }

        return Parse((content.EndsWith('\n') ? patch : patch.Append(NoFinalBreak).Append('\n')).ToString());
    }

    // Without the empty one after a final line break.
    private static MemoryExtensions.SpanSplitEnumerator<char> Lines(string text) =>
        (text.EndsWith('\n') ? text.AsSpan(0, text.Length - 1) : text.AsSpan()).Split('\n');

    private static string? NoteIn(ReadOnlySpan<char> line) => line switch
    {
        _ when line.StartsWith("Binary files ") => Binary,
        _ when line.StartsWith("new mode ") => "Only the file mode has changed.",
        _ when line.StartsWith("new file ") => "The file is empty.",
        _ when line.StartsWith("deleted file ") => "The file was empty.",
        _ when line.StartsWith("rename to ") => "The file was renamed without changing its content.",
        _ => null,
    };

    // @@ -12,7 +12,9 @@, where a count of 1 is left out.
    public static (int OldNumber, int OldCount, int NewNumber, int NewCount) ReadHeader(ReadOnlySpan<char> line)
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