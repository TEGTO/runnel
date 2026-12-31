using Runnel.Diff;
using System.Globalization;

namespace Runnel.Tests.Diff;

public sealed class DiffRowsTests
{
    // 100 lines, of which 30 became two and 60 and 61 were replaced by one.
    private const string Patch = "@@ -29,3 +29,4 @@ class A\n a\n-b\n+c\n+d\n e\n@@ -59,4 +60,3 @@\n f\n-g\n-h\n+i\n j\n";

    [Test]
    public void Build_OneColumn_HasDeletedBeforeAdded() =>
        Assert.That(Describe(Rows(Expansion.None, isSplit: false, -1)), Is.EqualTo("[@@ -29,3 +29,4 @@ class A|Up] 29/29 -30 +30 +31 31/32 [@@ -59,4 +60,3 @@|Up, Down] 59/60 -60 -61 +61 62/62"));

    [Test]
    public void Build_TwoColumns_StandBesideEachOther() =>
        Assert.That(Describe(Rows(Expansion.None, isSplit: true, 100)), Is.EqualTo("[@@ -29,3 +29,4 @@ class A|Up] 29/29=29/29 -30=+30 ·=+31 31/32=31/32 [@@ -59,4 +60,3 @@|Up, Down] 59/60=59/60 -60=+61 -61 62/62=62/62 [|Down]"));

    [Test]
    public void Build_Expanded_ShowsStepsOnBothSides()
    {
        var some = Expansion.None.With(1, Expander.Down).With(0, Expander.Up).With(0, Expander.Up).With(2, Expander.Down);

        using (Assert.EnterMultipleScope())
        {
            // Of 27 lines 7 are left, which one click shows.
            Assert.That(Headers(some), Is.EqualTo("@@ -1,51 +1,52 @@|None @@ -59,24 +60,23 @@|All |Down"));
            Assert.That(Headers(some.With(1, Expander.All)), Is.EqualTo("@@ -1,82 +1,82 @@|None |Down"));
            // The header and the three deleted lines are not in the new version.
            Assert.That(Rows(some.With(1, Expander.All).With(2, Expander.Down), false, 100), Has.Count.EqualTo(100 + 4));
        }
    }

    [Test]
    public void Build_PartlyExpanded_CountsTheLinesInTheHeader() =>
        Assert.That(Headers(Expansion.None.With(1, Expander.Up).With(0, Expander.Up)), Is.EqualTo("@@ -9,23 +9,24 @@|Up @@ -39,24 +40,23 @@|All |Down"));

    [Test]
    public void Build_Everything_HasEachLineOnce()
    {
        var rows = Rows(Expansion.All, isSplit: true, newLines: 100);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows.Select(r => r.Right?.NewNumber).OfType<int>(), Is.EqualTo(Enumerable.Range(1, 100)));
            Assert.That(rows.Select(r => r.Left?.OldNumber).OfType<int>(), Is.EqualTo(Enumerable.Range(1, 100)));
        }
    }

    [TestCase("@@ -0,0 +1,2 @@\n+a\n+b\n", 2, "[@@ -0,0 +1,2 @@|None] +1 +2")]
    [TestCase("@@ -1,2 +0,0 @@\n-a\n-b\n", -1, "[@@ -1,2 +0,0 @@|None] -1 -2")]
    [TestCase("@@ -1 +1 @@\n-a\n\\ No newline at end of file\n+b\n", 1, "[@@ -1 +1 @@|None] -1! +1")]
    public void Build_WholeFile_HasNothingToExpand(string patch, int newLines, string expected) =>
        Assert.That(Describe(DiffRows.Build(DiffParser.Parse(patch), false, Expansion.None, newLines)), Is.EqualTo(expected));

    [Test]
    public void Build_SameNumberOfLines_ArePairs()
    {
        var rows = DiffRows.Build(DiffParser.Parse("@@ -1,3 +1,3 @@\n-a\n-b\n+c\n+d\n-e\n x\n"), false, Expansion.None, -1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(DiffRows.Build(DiffParser.Parse("@@ -1,2 +1,2 @@\n-a\n-b\n+c\n+d\n"), false, Expansion.None, -1).Select(r => r.Left?.Partner), Is.EqualTo(new int?[] { null, 3, 4, 1, 2 }));
            Assert.That(rows.Select(r => r.Left?.Partner).Max(), Is.EqualTo(-1));
        }
    }

    [TestCase("var a = 1;", "var b = 1;", "4..5 4..5")]
    [TestCase("aa", "aaa", "2..2 2..3")]
    [TestCase("", "x", "0..0 0..1")]
    [TestCase("a \U0001F600 b", "a \U0001F601 b", "2..4 2..4")]
    [TestCase("\U0001F600", "\U0001FA00", "0..2 0..2")]
    public void ChangedRange_TwoLines_IsBetweenWhatIsTheSame(string old, string now, string expected)
    {
        var (before, after) = ChangedRange.Of(old, now)!.Value;

        Assert.That($"{before} {after}", Is.EqualTo(expected));
    }

    [Test]
    public void ChangedRange_LongLine_IsNotLookedFor() => Assert.That(ChangedRange.Of(new string('a', 1024), "a"), Is.Null);

    private static List<DiffRow> Rows(Expansion expansion, bool isSplit, int newLines) => DiffRows.Build(DiffParser.Parse(Patch), isSplit, expansion, newLines);

    private static string Headers(Expansion expansion) => string.Join(' ', Rows(expansion, false, 100).Where(r => r.Header != null).Select(r => $"{r.Header}|{r.Expander}"));

    private static string Describe(IEnumerable<DiffRow> rows) => string.Join(' ', rows.Select(r => r switch
    {
        { Header: not null } => $"[{r.Header}|{r.Expander}]",
        { Left: not null, Right: null } => Side(r.Left),
        _ => $"{Side(r.Left)}={Side(r.Right)}",
    }));

    private static string Side(ShownLine? line) => line switch
    {
        null => "·",
        { Kind: DiffLineKind.Added } l => $"+{l.NewNumber}{(l.HasNoBreak ? "!" : string.Empty)}",
        { Kind: DiffLineKind.Deleted } l => $"-{l.OldNumber}{(l.HasNoBreak ? "!" : string.Empty)}",
        { } l => string.Create(CultureInfo.InvariantCulture, $"{l.OldNumber}/{l.NewNumber}"),
    };
}