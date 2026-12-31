using System.Globalization;
using System.Text;

namespace Runnel.Diff;

internal static class DiffParser
{
    public const string NoFinalBreak = "\\ No newline at end of file";
    private const string Binary = "This binary file has changed.";
    private const string Pointer = "version https://git-lfs.github.com/spec/v1";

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

        if (OnlyLineEnds(patch, lines) is { } ends)
        {
            return FileDiff.Only(ends);
        }

        if (lines.Count > 1 && patch.AsSpan(lines[1].Start, lines[1].Length).SequenceEqual(Pointer))
        {
            return FileDiff.Only("This file is stored with Git LFS.") with { Sizes = (SizeIn(patch, lines, DiffLineKind.Added), SizeIn(patch, lines, DiffLineKind.Deleted)) };
        }

        return new FileDiff(lines.Count == 0 ? string.Empty : patch, lines, lines.Count > 0 ? null : note ?? "The content has not changed.")
        {
            HasChoice = !isSubmodule && lines.Count > 0,
            IsBinary = note == Binary,
            IsSubmodule = isSubmodule,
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

    // Says so when every line has come back with nothing but another end.
    private static string? OnlyLineEnds(string patch, List<DiffLine> lines)
    {
        var deleted = new Queue<DiffLine>();
        var (toWindows, toUnix) = (false, false);
        foreach (var line in lines)
        {
            if (line.Kind == DiffLineKind.Deleted)
            {
                deleted.Enqueue(line);
            }
            else if (line.Kind == DiffLineKind.Added)
            {
                if (!deleted.TryDequeue(out var old) || HasReturn(old) == HasReturn(line) || !patch.AsSpan(old.Start, old.Length).SequenceEqual(patch.AsSpan(line.Start, line.Length)))
                {
                    return null;
                }

                toWindows |= HasReturn(line);
                toUnix |= !HasReturn(line);
            }
            else if (deleted.Count > 0 && line.Kind != DiffLineKind.Remark)
            {
                return null;
            }
        }

        return (deleted.Count, toWindows, toUnix) switch
        {
            (0, true, false) => "Only the line endings have changed, from LF to CRLF.",
            (0, false, true) => "Only the line endings have changed, from CRLF to LF.",
            (0, true, true) => "Only the line endings have changed.",
            _ => null,
        };

        bool HasReturn(DiffLine line) => line.Start + line.Length < patch.Length && patch[line.Start + line.Length] == '\r';
    }

    // As the pointer to the file says it, in the version that doesn't have the other kind of lines.
    private static long? SizeIn(string patch, List<DiffLine> lines, DiffLineKind other)
    {
        const string Size = "size ";
        var line = lines.Find(l => l.Kind != other && patch.AsSpan(l.Start, l.Length).StartsWith(Size));
        return line.Length > 0 && long.TryParse(patch.AsSpan(line.Start + Size.Length, line.Length - Size.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var size) ? size : null;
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