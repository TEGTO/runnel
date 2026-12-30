using Runnel.Tests.Shared;

namespace Runnel.Integration.Tests;

// The Git that Runnel starts inherits this too.
[SetUpFixture]
public sealed class IsolatedGit
{
    [OneTimeSetUp]
    public void LeaveOutTheConfigurationOfTheUser()
    {
        var environment = new Dictionary<string, string?>();
        GitCommand.Isolate(environment);
        foreach (var role in new[] { "AUTHOR", "COMMITTER" })
        {
            (environment[$"GIT_{role}_NAME"], environment[$"GIT_{role}_EMAIL"]) = ("Test", "test@example.com");
        }

        foreach (var (name, value) in environment)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }
}