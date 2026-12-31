using Runnel.History;

namespace Runnel.Tests.History;

public sealed class CommitTitleTests
{
    [TestCase("feat: search", "", "feat", null, "search")]
    [TestCase("Fix(diff)!: no crash", "", "Fix!", "diff", "no crash")]
    [TestCase("fixup! docs: typo", "fixup! ", "docs", null, "typo")]
    [TestCase("Revert \"feat: search\"", "Revert \"", "feat", null, "search\"")]
    public void Parse_KindOfCommit_IsTakenApart(string summary, string before, string label, string? scope, string text) =>
        Assert.That(CommitTitle.Parse(summary), Is.EqualTo(new CommitTitle(before, label, scope, text)));

    [TestCase("Add a search")]
    [TestCase("Merge branch 'main'")]
    [TestCase("")]
    public void Parse_AnythingElse_IsNull(string summary) => Assert.That(CommitTitle.Parse(summary), Is.Null);

    [Test]
    public void Colors_UnknownKind_HasNone() =>
        Assert.That((CommitTitle.Parse("FEAT!: a")!.Colors != null, CommitTitle.Parse("note: a")!.Colors), Is.EqualTo((true, ((uint, uint)?)null)));
}