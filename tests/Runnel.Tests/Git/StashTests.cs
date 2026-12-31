using Runnel.Git;

namespace Runnel.Tests.Git;

public sealed class StashTests
{
    [TestCase("On main: !!GitHub_Desktop<main>", "main", null)]
    [TestCase("On main: !!Name<two%20words>!!GitHub_Desktop<main>", "main", "two words")]
    [TestCase("On feature/x: my work", "feature/x", "my work")]
    [TestCase("WIP on main: 1234567 a: b", "main", "WIP on main: 1234567 a: b")]
    [TestCase("On (no branch): by hand", null, "by hand")]
    [TestCase("whatever", null, "whatever")]
    public void Parse_Message_FindsBranchAndName(string message, string? branch, string? name)
    {
        var stash = Stash.Parse("abc", message, default);

        Assert.That((stash.Branch, stash.Name), Is.EqualTo((branch, name)));
    }

    [TestCase("feature/x", "50% <done> & Ünïcode")]
    [TestCase("feature/x", null)]
    [TestCase(null, "by hand")]
    public void Renamed_ReadAgain_HasTheNewName(string? branch, string? name)
    {
        var again = Stash.Parse("abc", new Stash("abc", branch, "old", default).Renamed(name), default);

        Assert.That((again.Branch, again.Name), Is.EqualTo((branch, name)));
    }
}