using Runnel.Git;

namespace Runnel.History;

// A line in one half of a row, from the lane at its top to the one at its bottom. Color counts the lines of the whole graph.
internal readonly record struct GraphLine(int From, int To, int Color);

// Above are the lines from the top of the row to its middle, Below those from there to its bottom. Lanes is how many are in use beside each other.
internal sealed record GraphRow(int Lane, int Color, GraphLine[] Above, GraphLine[] Below, int Lanes);

// Works out the lines beside the commits, one after another, so more can be added at the end.
internal sealed class CommitGraph
{
    // What each lane waits for, or null when it is free.
    private readonly List<(string Hash, int Color)?> _lanes = [];
    private int _colors;

    public GraphRow Add(Commit commit)
    {
        var above = new List<GraphLine>();
        var lane = _lanes.FindIndex(l => l?.Hash == commit.Hash);
        var before = Used;
        if (lane < 0)
        {
            // Nothing leads to it: the tip of a branch.
            lane = Free();
            _lanes[lane] = (commit.Hash, _colors++);
        }
        else
        {
            for (var i = 0; i < before; i++)
            {
                if (_lanes[i] is var (hash, color))
                {
                    above.Add(new GraphLine(i, hash == commit.Hash ? lane : i, color));
                }
            }
        }

        if (above.Count == 0)
        {
            above.AddRange(Enumerable.Range(0, before).Where(i => _lanes[i] != null && i != lane).Select(i => new GraphLine(i, i, _lanes[i]!.Value.Color)));
        }

        var own = _lanes[lane]!.Value.Color;
        for (var i = 0; i < _lanes.Count; i++)
        {
            _lanes[i] = _lanes[i]?.Hash == commit.Hash ? null : _lanes[i];
        }

        var below = Enumerable.Range(0, _lanes.Count).Where(i => _lanes[i] != null).Select(i => new GraphLine(i, i, _lanes[i]!.Value.Color)).ToList();
        for (var p = 0; p < commit.Parents.Count; p++)
        {
            var parent = commit.Parents[p];
            // To the first one it goes straight down, even beside others that wait for the same: they come together there, and the main line stays on the left.
            var to = p == 0 ? lane : _lanes.FindIndex(l => l?.Hash == parent);
            to = to < 0 ? Free() : to;
            _lanes[to] ??= (parent, p == 0 ? own : _colors++);
            below.Add(new GraphLine(lane, to, _lanes[to]!.Value.Color));
        }

        return new GraphRow(lane, own, [.. above], [.. below], Math.Max(Math.Max(before, Used), lane + 1));
    }

    private int Used => _lanes.FindLastIndex(l => l != null) + 1;

    private int Free()
    {
        var free = _lanes.FindIndex(l => l == null);
        if (free < 0)
        {
            _lanes.Add(null);
            free = _lanes.Count - 1;
        }

        return free;
    }
}