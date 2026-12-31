using Runnel.Native;

namespace Runnel.App;

internal enum Terminal
{
    PowerShell,
    CommandPrompt,
    GitBash,
    WindowsTerminal,
}

internal static class Terminals
{
    private const int MaxParents = 3;

    private static readonly string WindowsTerminal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");

    // The first two come with Windows.
    public static IReadOnlyList<Terminal> Find(string? git) =>
        [.. Enum.GetValues<Terminal>().Where(t => t switch { Terminal.GitBash => BashOf(git) != null, Terminal.WindowsTerminal => File.Exists(WindowsTerminal), _ => true })];

    public static string NameOf(Terminal terminal) => terminal switch
    {
        Terminal.CommandPrompt => "Command Prompt",
        Terminal.GitBash => "Git Bash",
        Terminal.WindowsTerminal => "Windows Terminal",
        _ => "PowerShell",
    };

    public static void Open(Terminal terminal, string folder, string? git)
    {
        if (terminal == Terminal.WindowsTerminal)
        {
            // It would open the folder of its own profile, and takes a semicolon in a path for the end of it.
            Shell.RunIn(folder, WindowsTerminal, "-d", ".");
        }
        else
        {
            Shell.Open(terminal switch { Terminal.CommandPrompt => "cmd.exe", Terminal.GitBash when BashOf(git) is { } bash => bash, _ => "powershell.exe" }, folder);
        }
    }

    // Git is in one of the folders below the one with the terminal.
    public static string? BashOf(string? git)
    {
        var folder = Path.GetDirectoryName(git);
        for (var i = 0; i < MaxParents && folder != null; i++)
        {
            folder = Path.GetDirectoryName(folder);
            if (folder != null && Path.Combine(folder, "git-bash.exe") is var bash && File.Exists(bash))
            {
                return bash;
            }
        }

        return null;
    }
}