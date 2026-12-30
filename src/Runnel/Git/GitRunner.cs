using Runnel.Native;
using System.ComponentModel;
using System.Text;

namespace Runnel.Git;

// IsCut: there was more than asked for, and Git was stopped.
internal sealed record GitOutput(int ExitCode, string Text, string Error, bool IsCut);

internal sealed class GitException : Exception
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

internal sealed class GitRunner(GitExecutable git)
{
    private const int BufferBytes = 64 * 1024;

    private readonly string _environment = ChildProcess.Environment(("PATH", git.SearchPath), ("GIT_TERMINAL_PROMPT", "0"));

    // Starting a process blocks for a while, so never call this on the window's thread without Task.Run.
    public async Task<GitOutput> RunAsync(string folder, IReadOnlyList<string> arguments, int maxBytes, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        using var process = Start(folder, arguments);
        await using var stopping = cancel.Register(process.Stop);
        // Read beside the output: Git would wait forever once either pipe is full.
        var error = Task.Run(() => ReadAsync(process.Error, int.MaxValue), CancellationToken.None);
        var (text, isCut) = await ReadAsync(process.Output, maxBytes);
        if (isCut)
        {
            process.Stop();
        }

        var (errorText, _) = await error;
        var exitCode = process.WaitForExit();
        cancel.ThrowIfCancellationRequested();
        return new GitOutput(exitCode, text, errorText, isCut);
    }

    private ChildProcess Start(string folder, IReadOnlyList<string> arguments)
    {
        try
        {
            return ChildProcess.Start(git.FilePath, arguments, folder, _environment);
        }
        catch (Win32Exception ex)
        {
            throw new GitException($"Git could not be started: {ex.Message}", ex);
        }
    }

    private static async Task<(string Text, bool IsCut)> ReadAsync(Stream output, int maxBytes)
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

        return (Encoding.UTF8.GetString(bytes.GetBuffer(), 0, (int)bytes.Length), false);
    }
}