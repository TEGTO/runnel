namespace Runnel.Diff;

// Which of the unchanged lines that Git left out are shown: per gap how many after the block above it and before the block below it. Gaps are counted from the one before the first block.
internal sealed class Expansion(bool isAll, IReadOnlyDictionary<int, (int Down, int Up)> gaps)
{
    // With one click.
    public const int Step = 20;

    public static Expansion None { get; } = new(false, new Dictionary<int, (int, int)>());

    public static Expansion All { get; } = new(true, new Dictionary<int, (int, int)>());

    public bool IsAll => isAll;

    public bool IsNone => !isAll && gaps.Count == 0;

    public (int Down, int Up) Of(int gap, int hidden)
    {
        if (isAll)
        {
            return (0, hidden);
        }

        var (down, up) = gaps.GetValueOrDefault(gap);
        down = Math.Min(down, hidden);
        return (down, Math.Min(up, hidden - down));
    }

    public Expansion With(int gap, Expander direction)
    {
        var (down, up) = gaps.GetValueOrDefault(gap);
        var changed = gaps.ToDictionary();
        changed[gap] = direction == Expander.Up ? (down, up + Step) : (down + Step, up);
        return new(isAll, changed);
    }
}