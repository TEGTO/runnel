using Runnel.Repositories;

namespace Runnel.Tests.Repositories;

public sealed class NewRepositoryTests
{
    [TestCase(" my new?repo ", "my new-repo")]
    [TestCase(@"a/b\c:d", "a-b-c-d")]
    [TestCase("ünï.app", "ünï.app")]
    [TestCase("...", "")]
    [TestCase("  ", "")]
    public void NameFor_TypedName_IsWhatWindowsAllows(string typed, string expected) => Assert.That(NewRepository.NameFor(typed), Is.EqualTo(expected));
}