using System.Diagnostics;

namespace Runnel.Tests.Shared;

internal static class RunnelProcess
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    // RUNNEL_HOME keeps it away from the settings and the window of the user's own copy.
    public static Process Start(string exe, TempFolder home, params string[] arguments)
    {
        var start = new ProcessStartInfo(exe, arguments);
        start.Environment["RUNNEL_HOME"] = home.Path;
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