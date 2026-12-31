namespace Runnel.Diff;

// What is different in the middle of two versions of a line: everything between the common beginning and the common end.
internal static class ChangedRange
{
    // Nobody reads longer ones, and they take a while.
    private const int MaxLetters = 1024;

    public static (Range Old, Range New)? Of(ReadOnlySpan<char> old, ReadOnlySpan<char> now)
    {
        if (old.Length >= MaxLetters || now.Length >= MaxLetters)
        {
            return null;
        }

        var start = old.CommonPrefixLength(now);
        // Not between the two halves of a letter such as an emoji.
        if (start > 0 && char.IsHighSurrogate(old[start - 1]))
        {
            start--;
        }

        var (oldEnd, newEnd) = (old.Length, now.Length);
        while (oldEnd > start && newEnd > start && old[oldEnd - 1] == now[newEnd - 1])
        {
            oldEnd--;
            newEnd--;
        }

        if (oldEnd < old.Length && char.IsLowSurrogate(old[oldEnd]))
        {
            (oldEnd, newEnd) = (oldEnd + 1, newEnd + 1);
        }

        return (start..oldEnd, start..newEnd);
    }
}