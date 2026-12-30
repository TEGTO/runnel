using System.Globalization;
using System.Text;

namespace Runnel.Diff;

// Writes the chosen lines of a diff as a patch for `git apply`.
internal static class Patch
{
    private sealed record Line(char Mark, string Text, bool IsEnded);

    // The diff has to be read as Latin-1, one letter for each byte, so that files in any encoding stay what they are.
    // Without isForFolder the patch leads from the last commit to that commit with the chosen lines. With it, it is one to be applied in reverse
    // to the folder: there the lines that are not chosen are what is already there and stays.
    public static string Build(LineChoice choice, string path, bool isForFolder)
    {
        var diff = choice.Diff;
        var (old, now) = (Quoted($"a/{path}"), Quoted($"b/{path}"));
        var patch = new StringBuilder($"diff --git {old} {now}\n--- {old}\n+++ {now}\n");
        var shift = 0;
        for (var i = 0; i < diff.Lines.Count; i++)
        {
            if (diff.Lines[i].Kind == DiffLineKind.Block)
            {
                var end = i + 1;
                while (end < diff.Lines.Count && diff.Lines[end].Kind != DiffLineKind.Block)
                {
                    end++;
                }

                shift += Append(patch, diff.TextOf(diff.Lines[i]), LinesOf(choice, i + 1, end, isForFolder), isForFolder, shift);
            }
        }

        return patch.ToString();
    }

    // What a new file with only these lines contains.
    public static string Content(LineChoice choice)
    {
        var content = new StringBuilder();
        var chosen = Enumerable.Range(0, choice.Diff.Lines.Count).Where(choice.Has).ToList();
        foreach (var i in chosen)
        {
            _ = content.Append(RawText(choice.Diff, i));
            if (i != chosen[^1] || HasBreak(choice.Diff, i))
            {
                _ = content.Append('\n');
            }
        }

        return content.ToString();
    }

    // In the way Git writes unusual names. It reads any name like that.
    public static string Quoted(string name)
    {
        var quoted = new StringBuilder("\"");
        foreach (var value in Encoding.UTF8.GetBytes(name))
        {
            _ = value switch
            {
                (byte)'"' or (byte)'\\' => quoted.Append('\\').Append((char)value),
                < 0x20 or >= 0x7F => quoted.Append('\\').Append(Convert.ToString(value, 8).PadLeft(3, '0')),
                _ => quoted.Append((char)value),
            };
        }

        return quoted.Append('"').ToString();
    }

    private static List<Line> LinesOf(LineChoice choice, int first, int end, bool isForFolder)
    {
        // Lines that aren't chosen count as unchanged when the version the patch starts from has them, and are missing when it doesn't.
        var (kept, result) = isForFolder ? (DiffLineKind.Added, '-') : (DiffLineKind.Deleted, '+');
        var lines = new List<Line>();
        for (var i = first; i < end; i++)
        {
            var kind = choice.Diff.Lines[i].Kind;
            if (kind != DiffLineKind.Remark && (kind == DiffLineKind.Unchanged || kind == kept || choice.Has(i)))
            {
                lines.Add(new Line(choice.Has(i) ? MarkOf(kind) : ' ', RawText(choice.Diff, i), HasBreak(choice.Diff, i)));
            }
        }

        // The last line of one version may have no line break. If the result goes on after it, it needs one there.
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            var line = lines[i];
            if (line.IsEnded || !lines.Skip(i + 1).Any(l => l.Mark == ' ' || l.Mark == result))
            {
                continue;
            }

            if (line.Mark == result)
            {
                lines[i] = line with { IsEnded = true };
            }
            else if (line.Mark == ' ')
            {
                lines[i] = line with { Mark = result == '+' ? '-' : '+' };
                lines.Insert(i + 1, new Line(result, line.Text, IsEnded: true));
            }
        }

        return lines;
    }

    // Returns by how many lines the new version is longer.
    private static int Append(StringBuilder patch, ReadOnlySpan<char> header, List<Line> lines, bool isForFolder, int shift)
    {
        if (lines.TrueForAll(l => l.Mark == ' '))
        {
            return 0;
        }

        var (oldNumber, oldCount, newNumber, newCount) = DiffParser.ReadHeader(header);
        // Lines before the block, of the version that is as it was.
        var oldBefore = oldCount == 0 ? oldNumber : oldNumber - 1;
        var newBefore = newCount == 0 ? newNumber : newNumber - 1;
        (oldBefore, newBefore) = isForFolder ? (newBefore - shift, newBefore) : (oldBefore, oldBefore + shift);
        var old = lines.Count(l => l.Mark != '+');
        var now = lines.Count(l => l.Mark != '-');
        _ = patch.Append(CultureInfo.InvariantCulture, $"@@ -{(old == 0 ? oldBefore : oldBefore + 1)},{old} +{(now == 0 ? newBefore : newBefore + 1)},{now} @@\n");
        foreach (var line in lines)
        {
            _ = patch.Append(line.Mark).Append(line.Text).Append('\n');
            if (!line.IsEnded)
            {
                _ = patch.Append(DiffParser.NoFinalBreak).Append('\n');
            }
        }

        return now - old;
    }

    private static char MarkOf(DiffLineKind kind) => kind == DiffLineKind.Added ? '+' : '-';

    private static bool HasBreak(FileDiff diff, int line) => line + 1 >= diff.Lines.Count || diff.Lines[line + 1].Kind != DiffLineKind.Remark;

    // With the carriage return, which the shown text leaves out.
    private static string RawText(FileDiff diff, int line)
    {
        var start = diff.Lines[line].Start;
        var end = diff.Text.IndexOf('\n', start);
        return end < 0 ? diff.Text[start..] : diff.Text[start..end];
    }
}