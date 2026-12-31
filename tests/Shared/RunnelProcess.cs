using System.Diagnostics;

namespace Runnel.Tests.Shared;

internal static class RunnelProcess
{
    // Of whoever commits in it.
    public const string Address = "test@example.com";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    // RUNNEL_HOME keeps it away from the settings and the window of the user's own copy. Pictures of people are looked up only if the test has chosen so itself, and never those of the user.
    public static Process Start(string exe, TempFolder home, params string[] arguments)
    {
        var start = new ProcessStartInfo(exe, arguments);
        start.Environment["RUNNEL_HOME"] = home.Path;
        (start.Environment["GIT_AUTHOR_NAME"], start.Environment["GIT_AUTHOR_EMAIL"]) = ("Test", Address);
        var settings = Path.Combine(home.Path, "settings.json");
        if (!File.Exists(settings))
        {
            File.WriteAllText(settings, "{ \"Pictures\": \"None\" }");
        }

        return Process.Start(start)!;
    }

    public static async Task<int> ExitCodeAsync(Process app)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        try
        {
            await app.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            app.Kill();
            throw;
        }

        return app.ExitCode;
    }
}