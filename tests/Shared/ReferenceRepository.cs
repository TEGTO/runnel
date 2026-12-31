using System.Globalization;
using System.Text;

namespace Runnel.Tests.Shared;

// The repository the budgets are measured with: 6,500 commits, 5,200 files, 100 branches, and 60 changed files in its folder.
internal static class ReferenceRepository
{
    public const int Authors = 12;
    public const int ChangedFiles = 60;
    private const int Commits = 6500;
    private const int Files = 5200;
    private const int Branches = 100;
    private const int LinesPerFile = 60;
    private const string Finished = "runnel-reference";

    public static string Create(string folder)
    {
        // Written last, so a copy that was not finished is noticed.
        var mark = Path.Combine(folder, ".git", Finished);
        if (File.Exists(mark))
        {
            return folder;
        }

        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
        {
            throw new InvalidOperationException($"{folder} is in use or was not finished: remove it first.");
        }

        _ = Directory.CreateDirectory(folder);
        _ = GitCommand.Run(folder, null, "init", "-q", "-b", "main");
        _ = GitCommand.Run(folder, null, "config", "core.autocrlf", "false");
        _ = GitCommand.Run(folder, WriteHistory, "fast-import", "--quiet");
        _ = GitCommand.Run(folder, null, "reset", "-q", "--hard", "main");
        Change(folder);
        File.WriteAllText(mark, string.Empty);
        return folder;
    }

    private static string PathOf(int file) => string.Create(CultureInfo.InvariantCulture, $"src/Module{file % 40:00}/Feature{file % 13:00}/Service{file:0000}.cs");

    private static string Content(int file, int version)
    {
        var text = new StringBuilder();
        for (var line = 0; line < LinesPerFile; line++)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"        var value{line} = Compute({file}, {line}, version: {(line % 9 == version % 9 ? version : 0)});\n");
        }

        return text.ToString();
    }

    private static void WriteHistory(Stream output)
    {
        using var writer = new StreamWriter(output, new UTF8Encoding(false), leaveOpen: true) { NewLine = "\n" };
        for (var commit = 0; commit < Commits; commit++)
        {
            Write(writer, $"commit refs/heads/main\nmark :{commit + 1}\ncommitter Author {commit % Authors} <author{commit % Authors}@example.com> {1700000000 + (commit * 3600)} +0000\n");
            WriteData(writer, $"feat: change number {commit}\n\nWhy it was made.\n");
            if (commit > 0)
            {
                Write(writer, $"from :{commit}\n");
            }

            // The first commit has all files, each later one changes three.
            for (var i = 0; i < (commit == 0 ? Files : 3); i++)
            {
                var file = commit == 0 ? i : ((commit * 7) + (i * 1303)) % Files;
                Write(writer, $"M 100644 inline {PathOf(file)}\n");
                WriteData(writer, Content(file, commit));
            }
        }

        for (var branch = 0; branch < Branches; branch++)
        {
            Write(writer, $"reset refs/heads/feature/task-{branch}\nfrom :{Commits - (branch * 20)}\n\n");
        }
    }

    // All contents are ASCII, so letters and bytes are the same number.
    private static void WriteData(StreamWriter writer, string data) => Write(writer, $"data {data.Length}\n{data}\n");

    private static void Write(StreamWriter writer, FormattableString text) => writer.Write(text.ToString(CultureInfo.InvariantCulture));

    private static void Change(string folder)
    {
        for (var i = 0; i < ChangedFiles; i++)
        {
            var path = Path.Combine(folder, PathOf(i * 61));
            switch (i % 6)
            {
                case 0:
                    File.WriteAllText(Path.Combine(folder, $"new file {i}.txt"), string.Concat(Enumerable.Repeat(Content(i, i), 40)));
                    break;
                case 1:
                    File.Delete(path);
                    break;
                default:
                    File.AppendAllText(path, "        // changed\n");
                    break;
            }
        }
    }
}