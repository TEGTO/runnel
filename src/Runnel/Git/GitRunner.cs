using Runnel.Native;
using System.Diagnostics.CodeAnalysis;
using System.ComponentModel;
using System.Text;

namespace Runnel.Git;

// IsCut: there was more than asked for, and Git was stopped.
internal sealed record GitOutput(int ExitCode, string Text, string Error, bool IsCut);

internal class GitException : Exception
{
    public GitException(string message)
        : base(message)
    {
    }

    public GitException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

// Answers Git's questions: a program that gets the question, and the variable that tells it where to ask.
internal sealed record Questioner(string Program, string Variable, string Address);

internal sealed class GitRunner(GitExecutable git, Questioner? questioner = null)
{
    private const int BufferBytes = 64 * 1024;

    public string Program => git.FilePath;

    private readonly (string Name, string? Value)[] _variables = VariablesFor(git, questioner);

    private readonly string _environment = ChildProcess.Environment(VariablesFor(git, questioner));

    // Starting a process blocks for a while, so never call this on the window's thread without Task.Run. The output is read as UTF-8 unless told otherwise.
    // With a report, cancelling also stops what Git has started itself.
    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters", Justification = "All but three are optional and named by their callers.")]
    public async Task<GitOutput> RunAsync(string folder, IReadOnlyList<string> arguments, int maxBytes, CancellationToken cancel, byte[]? input = null, Encoding? encoding = null, Action<GitProgress>? report = null, (string, string?)[]? variables = null)
    {
        cancel.ThrowIfCancellationRequested();
        using var process = Start(folder, arguments, isGroup: report != null, variables);
        await using var stopping = cancel.Register(process.Stop);
        // Beside the output: Git would wait forever once one of the pipes is full.
        var error = Task.Run(async () => report == null ? (await ReadAsync(process.Error, int.MaxValue, Encoding.UTF8)).Text : await ReadProgressAsync(process.Error, report), CancellationToken.None);
        var writing = Task.Run(() => WriteAsync(process.Input, input ?? []), CancellationToken.None);
        var (text, isCut) = await ReadAsync(process.Output, maxBytes, encoding ?? Encoding.UTF8);
        if (isCut)
        {
            process.Stop();
        }

        var errorText = await error;
        await writing;
        var exitCode = process.WaitForExit();
        cancel.ThrowIfCancellationRequested();
        return new GitOutput(exitCode, text, errorText, isCut);
    }

    // Passes on what stands between NULs as soon as it arrives. Git is stopped when that returns false.
    public async Task<GitOutput> StreamAsync(string folder, IReadOnlyList<string> arguments, Func<string, bool> next, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        using var process = Start(folder, arguments, isGroup: false);
        await using var stopping = cancel.Register(process.Stop);
        process.Input.Close();
        var error = Task.Run(() => ReadAsync(process.Error, int.MaxValue, Encoding.UTF8), CancellationToken.None);
        using var reader = new StreamReader(process.Output, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, BufferBytes);
        var (buffer, rest) = (new char[BufferBytes], new StringBuilder());
        var isWanted = true;
        int read;
        while (isWanted && (read = await reader.ReadAsync(buffer, CancellationToken.None)) > 0)
        {
            var start = 0;
            int end;
            while (isWanted && (end = Array.IndexOf(buffer, '\0', start, read - start)) >= 0)
            {
                isWanted = next(rest.Append(buffer, start, end - start).ToString());
                _ = rest.Clear();
                start = end + 1;
            }

            _ = rest.Append(buffer, start, read - start);
        }

        if (!isWanted)
        {
            process.Stop();
        }
        else if (rest.Length > 0)
        {
            // The last one has no NUL behind it.
            _ = next(rest.ToString());
        }

        var (errorText, _) = await error;
        var exitCode = process.WaitForExit();
        cancel.ThrowIfCancellationRequested();
        return new GitOutput(exitCode, string.Empty, errorText, !isWanted);
    }

    // In English, because some of what Git says decides what Runnel offers. Without the setting Git leaves out paths of more than 260 letters.
    // ":" is an editor that changes nothing: a merge or rebase would otherwise wait for one that nobody sees. The one for a rebase is a setting, so that a command can have another.
    private static (string Name, string? Value)[] VariablesFor(GitExecutable git, Questioner? questioner) =>
    [
        ("PATH", git.SearchPath), ("GIT_TERMINAL_PROMPT", "0"), ("LANGUAGE", "en"), ("GIT_EDITOR", ":"), ("GIT_SEQUENCE_EDITOR", null),
        ("GIT_CONFIG_COUNT", "2"), ("GIT_CONFIG_KEY_0", "core.longpaths"), ("GIT_CONFIG_VALUE_0", "true"), ("GIT_CONFIG_KEY_1", "sequence.editor"), ("GIT_CONFIG_VALUE_1", ":"),
        // SSH asks on the console unless told otherwise, and there is none. Before version 8.4 it wanted a DISPLAY too.
        .. questioner == null ? [] : new (string, string?)[] { ("GIT_ASKPASS", questioner.Program), ("SSH_ASKPASS", questioner.Program), ("SSH_ASKPASS_REQUIRE", "force"), ("DISPLAY", ":0"), (questioner.Variable, questioner.Address) },
    ];

    private ChildProcess Start(string folder, IReadOnlyList<string> arguments, bool isGroup, (string, string?)[]? variables = null)
    {
        try
        {
            return ChildProcess.Start(git.FilePath, arguments, folder, variables == null ? _environment : ChildProcess.Environment([.. _variables, .. variables]), isGroup);
        }
        catch (Win32Exception ex)
        {
            throw new GitException($"Git could not be started: {ex.Message}", ex);
        }
    }

    private static async Task WriteAsync(Stream input, byte[] content)
    {
        await using (input)
        {
            try
            {
                await input.WriteAsync(content);
            }
            catch (IOException)
            {
                // Git ended without reading all of it, and says why itself.
            }
        }
    }

    // Git writes its progress over itself: such a line ends with a carriage return alone. Returns the other ones.
    private static async Task<string> ReadProgressAsync(Stream output, Action<GitProgress> report)
    {
        using var reader = new StreamReader(output, Encoding.UTF8);
        var (all, line) = (new StringBuilder(), new StringBuilder());
        var buffer = new char[1024];
        int read;
        while ((read = await reader.ReadAsync(buffer)) > 0)
        {
            foreach (var letter in buffer.AsSpan(0, read))
            {
                if (letter is not ('\r' or '\n'))
                {
                    _ = line.Append(letter);
                    continue;
                }

                var progress = GitProgress.Parse(line.ToString());
                if (progress != null)
                {
                    report(progress);
                }
                else if (line.Length > 0)
                {
                    _ = all.Append(line).Append('\n');
                }

                _ = line.Clear();
            }
        }

        return all.Append(line).ToString();
    }

    private static async Task<(string Text, bool IsCut)> ReadAsync(Stream output, int maxBytes, Encoding encoding)
    {
        using var bytes = new MemoryStream();
        var buffer = new byte[BufferBytes];
        int read;
        while ((read = await output.ReadAsync(buffer)) > 0)
        {
            await bytes.WriteAsync(buffer.AsMemory(0, read));
            if (bytes.Length > maxBytes)
            {
                return (string.Empty, true);
            }
        }

        return (encoding.GetString(bytes.GetBuffer(), 0, (int)bytes.Length), false);
    }
}