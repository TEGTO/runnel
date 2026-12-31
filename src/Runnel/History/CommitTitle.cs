using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Runnel.History;

// The first line of a commit that says what kind it is, like "feat(diff)!: search". Label is as it was written, and Before is what stands in front of it.
internal sealed partial record CommitTitle(string Before, string Label, string? Scope, string Text)
{
    private const uint Dark = 0xFF1F2328;
    private const uint Light = 0xFFFFFFFF;

    private static readonly FrozenDictionary<string, (uint Back, uint Front)> Known = new Dictionary<string, (uint, uint)>(StringComparer.OrdinalIgnoreCase)
    {
        ["feat"] = (0xFFA2EFDE, Dark),
        ["feature"] = (0xFFA2EFDE, Dark),
        ["fix"] = (0xFFCD1831, Light),
        ["fixes"] = (0xFFCD1831, Light),
        ["hotfix"] = (0xFFCD1831, Light),
        ["docs"] = (0xFF0570BD, Light),
        ["doc"] = (0xFF0570BD, Light),
        ["documentation"] = (0xFF0570BD, Light),
        ["build"] = (0xFFD04111, Light),
        ["ci"] = (0xFFD04111, Light),
        ["refactor"] = (0xFF03717B, Light),
        ["test"] = (0xFF0C7F14, Light),
        ["release"] = (0xFFD4D641, Dark),
        ["chore"] = (0xFFD4D4D4, Dark),
        ["temp"] = (0xFFD4D4D4, Dark),
        ["tmp"] = (0xFFD4D4D4, Dark),
        ["wip"] = (0xFFD4D4D4, Dark),
        ["revert"] = (0xFFF5B1B0, Dark),
        ["style"] = (0xFFD4C5F9, Dark),
        ["spelling"] = (0xFFD4C5F9, Dark),
        ["security"] = (0xFFB60205, Light),
        ["perf"] = (0xFFFDD741, Dark),
        ["performance"] = (0xFFFDD741, Dark),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    // Null for a word that is not one of the usual ones.
    public (uint Back, uint Front)? Colors => Known.TryGetValue(Label.TrimEnd('!'), out var colors) ? colors : null;

    // Null when it doesn't say.
    public static CommitTitle? Parse(string summary)
    {
        var match = Kind().Match(summary);
        if (!match.Success)
        {
            return null;
        }

        var scope = match.Groups[3];
        return new CommitTitle(match.Groups[1].Value, match.Groups[2].Value + match.Groups[4].Value, scope.Success ? scope.Value : null, summary[match.Length..]);
    }

    [GeneratedRegex(@"^\s*((?:(?:fixup|squash|amend)!\s+)*(?:(?:Merge|Revert|Reapply)\s+""?)?)\s*(\w+)(?:\((.+?)\))?(!)?: *", RegexOptions.CultureInvariant)]
    private static partial Regex Kind();
}