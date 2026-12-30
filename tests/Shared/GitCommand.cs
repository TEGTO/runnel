using System.Diagnostics;
using System.Text;

namespace Runnel.Tests.Shared;

internal static class GitCommand
{
    // Without the user's or the machine's configuration, so tests give the same result everywhere.
    public static string Run(string folder, Action<Stream>? input, params string[] arguments)
    {
        var start = new ProcessStartInfo("git", ["-C", folder, "-c", "user.name=Test", "-c", "user.email=test@example.com", "-c", "core.autocrlf=false", .. arguments])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };
        Isolate(start.Environment);
        using var git = Process.Start(start)!;
        input?.Invoke(git.StandardInput.BaseStream);
        git.StandardInput.Close();
        var output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return git.ExitCode == 0 ? output : throw new InvalidOperationException($"git {string.Join(' ', arguments)} ended with {git.ExitCode}");
    }

    public static void Isolate(IDictionary<string, string?> environment)
    {
        environment["GIT_CONFIG_GLOBAL"] = "NUL";
        environment["GIT_CONFIG_NOSYSTEM"] = "1";
    }
}