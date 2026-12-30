using Runnel.Diff;
using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32.Foundation;

namespace Runnel.History;

// What the view can't do itself.
internal sealed record HistoryActions
{
    public Action<HistoryRequest> Read { get; init; } = _ => { };

    public Action<Commit, Commit> ReadChanges { get; init; } = (_, _) => { };

    public Action<ChangedFile, CommitChanges> ReadDiff { get; init; } = (_, _) => { };

    public Action Redraw { get; init; } = () => { };

    public Action RedrawDiff { get; init; } = () => { };

    public Action<bool> ChooseTab { get; init; } = _ => { };

    // Of the selected commits, the newest first.
    public Action<Point> ShowMenu { get; init; } = _ => { };

    public Action<ChangedFile, Point> ShowFileMenu { get; init; } = (_, _) => { };

    // Tags that go with the next push.
    public Func<IReadOnlyList<string>> NewTags { get; init; } = () => [];

    public Action<string> Copy { get; init; } = _ => { };

    // Graph instead of a list, and all branches instead of the current one.
    public Action<bool, bool> SaveMode { get; init; } = (_, _) => { };
}

// The commits on the left; the selected ones with their files and the changes of a file on the right.
internal sealed partial class HistoryView(HistoryActions actions) : IDisposable
{
    private const int FirstBatch = 300;
    private const int MaxFound = 1000;

    private readonly List<Commit> _commits = [];
    private readonly List<GraphRow> _graph = [];
    private readonly HashSet<string> _marked = new(StringComparer.Ordinal);
    private CommitGraph _lanes = new();
    private HashSet<string> _unpushed = [];
    private HistoryRequest? _request;
    // Of the branches and tags that were there when it was read.
    private int? _fingerprint;
    // The rows on screen are still those of the request before.
    private bool _isOutdated;
    private bool _hasMore;
    private bool _isLoading;
    private int _cursor = -1;
    private int _anchor = -1;
    // The commits at these two, to find them again after the list was read anew.
    private (string? Cursor, string? Anchor) _ends;
    private int _file = -1;
    private bool _isInFiles;
    private bool _hasFocus = true;

    public RowList Rows { get; } = new();

    public RowList Files { get; } = new();

    public DiffView Diff { get; } = new() { HasTicks = false };

    public InlineEdit? Search { get; private set; }

    public bool IsGraph { get; private set; }

    public bool IsAllBranches { get; private set; }

    // Without one nothing can be pushed, so nothing is marked as not pushed.
    public bool HasRemote { get; set; }

    public IReadOnlyList<Commit> Commits => _commits;

    // In the order of the list. More than one only when they stand below each other.
    public IReadOnlyList<Commit> Selected => [.. _commits.Where(c => _marked.Contains(c.Hash))];

    // Of the selected commits, or null while they are being read.
    public CommitChanges? Changes { get; private set; }

    public ChangedFile? SelectedFile => Changes != null && _file >= 0 && _file < Changes.Files.Count ? Changes.Files[_file] : null;

    public Rectangle DiffArea { get; private set; }

    public bool IsUnpushed(Commit commit) => HasRemote && _unpushed.Contains(commit.Hash);

    public void Attach(HWND window, Func<int, bool> key, bool isGraph, bool isAllBranches)
    {
        (IsGraph, IsAllBranches) = (isGraph, isAllBranches);
        Search = new InlineEdit(window, "Search commits", key);
        Search.Hide();
    }

    // For another repository.
    public void Clear()
    {
        _request = null;
        Search?.Clear();
        (_fingerprint, _isOutdated, _hasMore, _isLoading, _description) = (null, false, false, false, 0);
        ForgetRows();
        _marked.Clear();
        (_cursor, _anchor, Changes, _file) = (-1, -1, null, -1);
        Diff.Diff = null;
        Rows.ScrollTo(0);
    }

    // Of a repository without commits.
    public void ShowNothing()
    {
        Clear();
        _request = new HistoryRequest(IsAllBranches, IsGraph, string.Empty, 0, 0);
    }

    // Reads only when something has moved since the last time.
    public void Refresh(int fingerprint)
    {
        if (fingerprint != _fingerprint)
        {
            _fingerprint = fingerprint;
            Read();
        }
    }

    public void SetMode(bool isGraph, bool isAllBranches)
    {
        if ((isGraph, isAllBranches) != (IsGraph, IsAllBranches))
        {
            (IsGraph, IsAllBranches) = (isGraph, isAllBranches);
            actions.SaveMode(isGraph, isAllBranches);
            Rows.ScrollTo(0);
            Read();
        }
    }

    public void SearchChanged()
    {
        if (_fingerprint != null)
        {
            Rows.ScrollTo(0);
            Read();
        }
    }

    public void Add(HistoryRead read)
    {
        // The very same one: another with the same values may have been stopped halfway.
        if (!ReferenceEquals(read.Request, _request))
        {
            return;
        }

        if (_isOutdated)
        {
            ForgetRows();
        }

        foreach (var commit in read.Commits)
        {
            _commits.Add(commit);
            _graph.Add(_lanes.Add(commit));
        }

        if (read.IsLast)
        {
            (_isLoading, _hasMore, _unpushed) = (false, read.HasMore, read.Unpushed ?? _unpushed);
        }

        Rows.Layout(_commits.Count, Rows.RowHeight, Rows.View);
        // More at the end changes nothing for those above.
        if (read.Request.Skip == 0)
        {
            KeepSelection(read.IsLast);
        }
    }

    public void Show(CommitRead read)
    {
        var selected = Selected;
        if (selected.Count == 0 || read.Newest.Hash != selected[0].Hash || read.Oldest.Hash != selected[^1].Hash)
        {
            return;
        }

        var path = SelectedFile?.Path;
        Changes = read.Changes;
        _file = Math.Max(0, read.Changes.Files.ToList().FindIndex(f => f.Path == path));
        ReadFile();
    }

    // Returns whether it was the one that is selected.
    public bool Show(DiffRead read)
    {
        if (read.To != Changes?.To || read.File != SelectedFile)
        {
            return false;
        }

        // Nothing in it can be chosen: it is committed already.
        Diff.Diff = read.Diff with { HasChoice = false };
        return true;
    }

    public void FocusList()
    {
        (_hasFocus, _isInFiles) = (true, false);
        if (_cursor < 0 && _commits.Count > 0)
        {
            Select(0, isRange: false);
        }
    }

    public void LoseFocus() => _hasFocus = false;

    // Returns whether it was used.
    public bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Up or Keyboard.Down when _isInFiles && Changes is { Files.Count: > 0 } changes:
                _file = Math.Clamp(_file + (key == Keyboard.Down ? 1 : -1), 0, changes.Files.Count - 1);
                Files.Reveal(_file);
                ReadFile();
                return true;
            case Keyboard.Up or Keyboard.Down when !_isInFiles && _commits.Count > 0:
                var next = Math.Clamp(_cursor + (key == Keyboard.Down ? 1 : -1), 0, _commits.Count - 1);
                Select(next, Keyboard.IsDown(Keyboard.Shift));
                Rows.Reveal(next);
                ReadMore();
                return true;
            case Keyboard.Right when !_isInFiles && Changes is { Files.Count: > 0 }:
                (_isInFiles, _hasFocus) = (true, true);
                return true;
            case Keyboard.Left when _isInFiles:
                _isInFiles = false;
                return true;
            default:
                return false;
        }
    }

    // Whether only the diff moved.
    public bool Scroll(Point at, int rows)
    {
        if (_messageArea.Contains(at))
        {
            _description = Math.Max(0, _description + rows);
            return false;
        }

        var list = _filesArea.Contains(at) ? Files : Diff.Rows;
        list = _listArea.Contains(at) ? Rows : list;
        // A commit is as high as several lines.
        list.ScrollTo(list.Y + (rows * list.RowHeight / (list == Rows ? 2 : 1)));
        ReadMore();
        return list == Diff.Rows;
    }

    public void ScrollDiff(double y) => Diff.Rows.ScrollTo(y);

    public void Dispose() => Search?.Dispose();

    // From the start, and as much as is there already.
    private void Read()
    {
        var search = Search?.Text.Trim() ?? string.Empty;
        _isOutdated = true;
        Ask(new HistoryRequest(IsAllBranches && IsGraph, IsGraph && search.Length == 0, search, 0, search.Length > 0 ? MaxFound : Math.Max(FirstBatch, _commits.Count)));
    }

    // Twice as many each time, because Git has to pass over those it has told already.
    private void ReadMore()
    {
        if (_hasMore && !_isLoading && !_isOutdated && Rows.Visible.Last > _commits.Count - (FirstBatch / 2))
        {
            Ask(_request! with { Skip = _commits.Count, Count = Math.Max(FirstBatch, _commits.Count) });
        }
    }

    private void Ask(HistoryRequest request)
    {
        // Another one also when it asks for the same, so that parts of the old one are not taken for it.
        _request = request with { };
        _isLoading = true;
        actions.Read(_request);
    }

    private void ForgetRows()
    {
        _commits.Clear();
        _graph.Clear();
        (_lanes, _isOutdated) = (new CommitGraph(), false);
        Rows.Layout(0, Rows.RowHeight, Rows.View);
    }

    // The same commits stay selected, as far as they are still there.
    private void KeepSelection(bool isLast)
    {
        var index = _commits.FindIndex(c => _marked.Contains(c.Hash));
        if (index >= 0)
        {
            (_cursor, _anchor) = (_commits.FindIndex(c => c.Hash == _ends.Cursor), _commits.FindIndex(c => c.Hash == _ends.Anchor));
            (_cursor, _anchor) = (_cursor < 0 ? index : _cursor, _anchor < 0 ? index : _anchor);
            if (isLast && _marked.RemoveWhere(h => _commits.TrueForAll(c => c.Hash != h)) > 0)
            {
                // Some of them were rewritten, so what the others have changed together is something else.
                ReadSelected();
            }
        }
        else if (_commits.Count > 0 && (isLast || _marked.Count == 0))
        {
            Select(0, isRange: false);
        }
        else if (_commits.Count == 0 && isLast)
        {
            _marked.Clear();
            (_cursor, _anchor, Changes, Diff.Diff) = (-1, -1, null, null);
        }
    }

    private void Select(int row, bool isRange)
    {
        _cursor = row;
        _anchor = isRange && _anchor >= 0 ? _anchor : row;
        _ends = (_commits[_cursor].Hash, _commits[_anchor].Hash);
        var before = string.Join(' ', Selected.Select(c => c.Hash));
        _marked.Clear();
        _marked.UnionWith(_commits.Skip(Math.Min(_anchor, row)).Take(Math.Abs(_anchor - row) + 1).Select(c => c.Hash));
        if (string.Join(' ', Selected.Select(c => c.Hash)) != before)
        {
            ReadSelected();
        }
    }

    // The old files stay on screen until the new ones are there; the title is right at once.
    private void ReadSelected()
    {
        _description = 0;
        var selected = Selected;
        actions.ReadChanges(selected[^1], selected[0]);
    }

    private void ReadFile()
    {
        Diff.Diff = null;
        Diff.Rows.ScrollTo(0);
        if (SelectedFile is { } file)
        {
            actions.ReadDiff(file, Changes!);
        }
    }

    private void Click(int row)
    {
        (_hasFocus, _isInFiles) = (true, false);
        Select(row, Keyboard.IsDown(Keyboard.Shift));
    }
}