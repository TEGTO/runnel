namespace Runnel.App;

// Velopack's Setup.exe and Update.exe start the app with --veloapp-install, -updated, -obsolete or -uninstall and wait for
// it to exit. Answered here because Velopack's own library would add about 4 MB to the exe.
internal static class InstallerHooks
{
    public static bool IsHook(string[] args) => args.Length > 0 && args[0].StartsWith("--veloapp-", StringComparison.Ordinal);
}