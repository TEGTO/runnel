namespace Runnel.Git;

// Changes that were put aside. Branch is where, or null when no branch was checked out. Name is null when nobody gave it one.
internal sealed record Stash(string Commit, string? Branch, string? Name, DateTimeOffset At)
{
    // As Desktop Plus marks them, so each program finds those of the other.
    private const string Mark = "!!GitHub_Desktop<";
    private const string NameMark = "!!Name<";
    private const string NoBranch = "(no branch)";

    // What Git gets as the message of a stash.
    public static string MessageFor(string branch, string? name = null) => $"{(name == null ? string.Empty : $"{NameMark}{Uri.EscapeDataString(name)}>")}{Mark}{branch}>";

    // The whole message, which Git otherwise writes itself.
    public string Renamed(string? name)
    {
        // Without a branch the mark would be of no use.
        var text = Branch == null ? name ?? "Stash" : MessageFor(Branch, name);
        return $"On {Branch ?? NoBranch}: {text}";
    }

    // "On <branch>: <message>" or "WIP on <branch>: <commit>".
    public static Stash Parse(string commit, string message, DateTimeOffset at)
    {
        var colon = message.IndexOf(": ", StringComparison.Ordinal);
        var isWip = message.StartsWith("WIP on ", StringComparison.Ordinal);
        if (colon < 0 || (!isWip && !message.StartsWith("On ", StringComparison.Ordinal)))
        {
            return new Stash(commit, null, message, at);
        }

        var branch = message[(isWip ? "WIP on ".Length : "On ".Length)..colon];
        var text = message[(colon + 2)..];
        var mark = text.IndexOf(Mark, StringComparison.Ordinal);
        if (mark < 0 || !text.EndsWith('>'))
        {
            return new Stash(commit, branch == NoBranch ? null : branch, isWip ? message : text, at);
        }

        var name = text[..mark];
        return new Stash(commit, text[(mark + Mark.Length)..^1], name.StartsWith(NameMark, StringComparison.Ordinal) && name.EndsWith('>') ? Uri.UnescapeDataString(name[NameMark.Length..^1]) : null, at);
    }
}