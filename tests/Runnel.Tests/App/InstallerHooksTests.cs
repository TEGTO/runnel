using Runnel.App;

namespace Runnel.Tests.App;

public sealed class InstallerHooksTests
{
    [TestCase("--veloapp-install", "1.0.0")]
    [TestCase("--veloapp-updated", "1.0.0")]
    [TestCase("--veloapp-obsolete", "1.0.0")]
    [TestCase("--veloapp-uninstall", "1.0.0")]
    public void IsHook_InstallerArgument_IsTrue(string hook, string version) => Assert.That(InstallerHooks.IsHook([hook, version]), Is.True);

    [TestCase]
    [TestCase(@"C:\repo")]
    [TestCase(@"C:\repo", "--veloapp-install")]
    public void IsHook_NormalLaunch_IsFalse(params string[] args) => Assert.That(InstallerHooks.IsHook(args), Is.False);
}