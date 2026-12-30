using Runnel.Diff;
using Runnel.Git;

namespace Runnel.Changes;

// The ticks: what of the changed files will be committed.
internal sealed class FileChoices
{
    // By path. Null: nothing of it. Files that are not in here are taken completely.
    private readonly Dictionary<string, LineChoice?> _limited = new(StringComparer.Ordinal);

    public TickState Of(ChangedFile file)
    {
        if (!_limited.TryGetValue(file.Path, out var lines))
        {
            return TickState.On;
        }

        return lines == null ? TickState.Off : TickState.Some;
    }

    public TickState Of(IReadOnlyList<ChangedFile> files, int first, int count)
    {
        if (_limited.Count == 0)
        {
            return TickState.On;
        }

        var (some, all) = (false, true);
        for (var i = first; i < first + count; i++)
        {
            var state = Of(files[i]);
            some |= state != TickState.Off;
            all &= state == TickState.On;
        }

        if (all)
        {
            return TickState.On;
        }

        return some ? TickState.Some : TickState.Off;
    }

    // Which lines of it, seen in the diff as it is now.
    public LineChoice LinesOf(ChangedFile file, FileDiff diff)
    {
        if (!_limited.TryGetValue(file.Path, out var lines))
        {
            return LineChoice.All(diff);
        }

        if (lines == null)
        {
            return LineChoice.None(diff);
        }

        Set(file, lines.MovedTo(diff));
        return _limited.TryGetValue(file.Path, out var moved) && moved != null ? moved : LinesOf(file, diff);
    }

    public void Set(IEnumerable<ChangedFile> files, bool isChosen)
    {
        foreach (var file in files)
        {
            _ = _limited.Remove(file.Path);
            if (!isChosen)
            {
                _limited[file.Path] = null;
            }
        }
    }

    public void Set(ChangedFile file, LineChoice lines)
    {
        if (lines.State == TickState.Some)
        {
            _limited[file.Path] = lines;
        }
        else
        {
            Set([file], lines.State == TickState.On);
        }
    }

    // Of the files there are now.
    public void Keep(IReadOnlyList<ChangedFile> files)
    {
        if (_limited.Count > 0)
        {
            var paths = files.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
            foreach (var gone in _limited.Keys.Where(p => !paths.Contains(p)).ToList())
            {
                _ = _limited.Remove(gone);
            }
        }
    }

    // After a commit: of files that were taken partly, nothing that is left was meant.
    public void LeaveOutTheRest()
    {
        foreach (var path in _limited.Keys.ToList())
        {
            _limited[path] = null;
        }
    }

    public int Count(IReadOnlyList<ChangedFile> files) => files.Count - _limited.Count(l => l.Value == null);

    public IReadOnlyList<ChosenFile> Chosen(IReadOnlyList<ChangedFile> files) => [.. files.Where(f => Of(f) != TickState.Off).Select(f => new ChosenFile(f, _limited.GetValueOrDefault(f.Path)))];
}