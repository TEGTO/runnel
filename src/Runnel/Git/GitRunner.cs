using Runnel.Native;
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

internal sealed class GitRunner(GitExecutable git)
{
    private const int BufferBytes = 64 * 1024;

    // In English, because some of what Git says decides what Runnel offers. Without the setting Git leaves out paths of more than 260 letters.
    private readonly string _environment = ChildProcess.Environment(("PATH", git.SearchPath), ("GIT_TERMINAL_PROMPT", "0"), ("LANGUAGE", "en"),
        ("GIT_CONFIG_COUNT", "1"), ("GIT_CONFIG_KEY_0", "core.longpaths"), ("GIT_CONFIG_VALUE_0", "true"));

    // Starting a process blocks for a while, so never call this on the window's thread without Task.Run. The output is read as UTF-8 unless told otherwise.
    public async Task<GitOutput> RunAsync(string folder, IReadOnlyList<string> arguments, int maxBytes, CancellationToken cancel, byte[]? input = null, Encoding? encoding = null)
    {
        cancel.ThrowIfCancellationRequested();
        using var process = Start(folder, arguments);
        await using var stopping = cancel.Register(process.Stop);
        // Beside the output: Git would wait forever once one of the pipes is full.
        var error = Task.Run(() => ReadAsync(process.Error, int.MaxValue, Encoding.UTF8), CancellationToken.None);
        var writing = Task.Run(() => WriteAsync(process.Input, input ?? []), CancellationToken.None);
        var (text, isCut) = await ReadAsync(process.Output, maxBytes, encoding ?? Encoding.UTF8);
        if (isCut)
        {
            process.Stop();
        }

        var (errorText, _) = await error;
        await writing;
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