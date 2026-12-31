using Runnel.Diff;
using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32.Foundation;

namespace Runnel.Changes;

// What was on screen, to show again at once when the repository is opened next time.
internal sealed record ChangesState(RepositoryStatus Status, ChangedFile? Selected, FileDiff? Diff, FileChoices Choices, LastCommit? Last);

// Something to do while nothing has changed. Keys are those of its menu. Hint is a text that ends in a link.
internal sealed record Suggestion(string Title, (string Text, string Link, Action Click)? Hint, string Menu, string Keys, PointF[][] Icon, string Button, Action Run)
{
    // Why, above the keys. Such a suggestion is one of what to do next.
    public string? Text { get; init; }

    // Else found in, instead of the menu. What ends in a full stop needs no keys.
    public string? Where { get; init; }
}

// What the view can't do itself.
internal sealed record ChangesActions
{
    // The last one is whether it is wanted although it is large.
    public Action<ChangedFile, string?, bool> ReadDiff { get; init; } = (_, _, _) => { };

    public DiffActions Diff { get; init; } = new();

    public Action Redraw { get; init; } = () => { };

    public Action Commit { get; init; } = () => { };

    public Action Undo { get; init; } = () => { };

    // Of the selected files.
    public Action Discard { get; init; } = () => { };

    public Action<Point> ShowFileMenu { get; init; } = _ => { };

    public Action<Point> ShowHeaderMenu { get; init; } = _ => { };

    public Action<Point, LineChoice> ShowLinesMenu { get; init; } = (_, _) => { };

    // The history instead.
    public Action<bool> ChooseTab { get; init; } = _ => { };

    public Action<bool> SaveIsTree { get; init; } = _ => { };

    // In the editor.
    public Action<ChangedFile> Open { get; init; } = _ => { };

    // Of the files in a stash, at 96 dpi.
    public Func<int> FilesWidth { get; init; } = () => CommittedFiles.UsualWidth;

    public Action<int> ResizeFiles { get; init; } = _ => { };

    // Null when it isn't there.
    public Func<ChangedFile, Action?> Explore { get; init; } = _ => null;

    public Func<string, bool> IsTagged { get; init; } = _ => false;

    // Above the picture of who commits.
    public Action<Rectangle> ShowAuthor { get; init; } = _ => { };

    public StashActions Stashes { get; init; } = new();

    public Action<ChangedFile, CommitChanges, bool> ReadStashDiff { get; init; } = (_, _, _) => { };

    public Action<ChangedFile, Point> ShowStashFileMenu { get; init; } = (_, _) => { };

    public Action AddCoAuthor { get; init; } = () => { };

    public Func<bool> IsAddingCoAuthor { get; init; } = () => false;

    public Func<bool> WarnsOfLongSummary { get; init; } = () => true;

    public Func<IReadOnlyList<Suggestion>> Suggestions { get; init; } = () => [];
}

// The changed files with the commit below them on the left, and the changes of the selected file on the right.
internal sealed partial class ChangesView(ChangesActions actions) : IDisposable
{
    private readonly HashSet<string> _closed = new(StringComparer.Ordinal);
    // Keys of rows.
    private readonly HashSet<string> _marked = new(StringComparer.Ordinal);
    private ChangeRows _rows = ChangeRows.None;
    private RepositoryStatus? _status;
    private LastCommit? _last;
    // The row the arrow keys start at, and the one at the other end when several are chosen with Shift.
    private string? _cursor;
    private string? _anchor;
    private bool _hasFocus;
    private bool _isTree;
    private bool _isBusy;
    private Rectangle _diffArea;
    private readonly Clicks _clicks = new();

    // Where the last frame had the diff.
    public Rectangle DiffArea => OpenedStash == null ? _diffArea : _stashed.DiffArea;

    // On screen, for a menu that is opened with the keyboard.
    public Point? SelectedPlace => OpenedStash == null ? Files.PlaceOf(_rows.IndexOf(_cursor), _list) : _stashed.SelectedPlace;

    // Of the diff on screen.
    public RowList DiffRows => ShownDiff.Rows;

    public DiffView ShownDiff => OpenedStash == null ? Diff : _stashed.Diff;

    public RowList Files { get; } = new();

    public DiffView Diff { get; } = new(actions.Diff);

    public FileChoices Choices { get; private set; } = new();

    public ChangeRows Rows => _rows;

    // Only once it belongs to a window.
    public CommitPanel? Panel { get; private set; }

    public InlineEdit? Filter { get; private set; }

    // While a commit or something like it is running.
    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            _isBusy = value;
            UpdatePanel();
        }
    }

    // What it is busy with. Set before it is.
    public bool IsCommitting { get; set; }

    public bool IsTree
    {
        get => _isTree;
        set
        {
            _isTree = value;
            Rebuild();
        }
    }

    // Null while there is none, several or a folder.
    public ChangedFile? Selected => _marked.Count == 1 && _rows.IndexOf(_marked.First()) is >= 0 and var row ? _rows.Rows[row].File : null;

    public IReadOnlyList<ChangedFile> SelectedFiles => [.. _rows.Rows.Where(r => _marked.Contains(r.Key)).SelectMany(_rows.FilesOf).Distinct()];

    // The path of the selected folder.
    public string? SelectedFolder => _marked.Count == 1 && _rows.IndexOf(_marked.First()) is >= 0 and var row && _rows.Rows[row] is { File: null } folder ? folder.Folder : null;

    public RepositoryStatus? Status
    {
        get => _status;
        set
        {
            _status = value;
            Choices.Keep(value?.Files ?? []);
            Rebuild(isRead: true);
        }
    }

    // The one the branch is at, or null while it isn't known.
    public LastCommit? Last
    {
        get => _last?.Hash == _status?.Head ? _last : null;
        set
        {
            _last = value;
            UpdatePanel();
        }
    }

    // Null when there is nothing to come back to.
    public ChangesState? State => _status == null ? null : new ChangesState(_status, Selected, Diff.Diff, Choices, _last);

    public void Attach(HWND window, Func<int, bool> key)
    {
        Panel = new CommitPanel(window, key, new CommitActions(actions.Commit, actions.Undo, actions.Redraw, actions.AddCoAuthor) { IsTagged = actions.IsTagged, ShowAuthor = actions.ShowAuthor, IsAddingCoAuthor = actions.IsAddingCoAuthor, WarnsOfLongSummary = actions.WarnsOfLongSummary });
        Filter = new InlineEdit(window, "Filter", key);
        _stashed.Chosen = () => (_hasFocus, _isInStash) = (true, true);
        HideFields();
    }

    // Of another repository. Asks for nothing: what is true now is being read already.
    public void Restore(ChangesState? state)
    {
        // Clearing the filter lists the files again, and these are still the ones of the other repository.
        _status = null;
        _stash = null;
        _stashed.Show(null as CommitChanges);
        Filter?.Clear();
        (_status, _last, _hasFocus, Choices) = (state?.Status, state?.Last, false, state?.Choices ?? new FileChoices());
        _marked.Clear();
        _closed.Clear();

        _rows = ChangeRows.Build(_status?.Files ?? [], string.Empty, _isTree ? _closed : null);
        (_cursor, _anchor) = (state?.Selected?.Path, state?.Selected?.Path);
        if (_cursor != null)
        {
            _ = _marked.Add(_cursor);
        }

        // Nothing of the file before is left, such as what was expanded in it.
        SetDiff(null);
        SetDiff(state?.Diff);
        _diffArea = default;
        Files.Layout(_rows.Rows.Count, Files.RowHeight, Files.View);
        Files.ScrollTo(0);
        Diff.Rows.ScrollTo(0);
        if (_status != null)
        {
            Files.Reveal(Math.Max(0, _rows.IndexOf(_cursor)));
        }

        UpdatePanel();
    }

    // Returns whether nothing but the diff has to be drawn again.
    public bool Show(ChangedFile file, FileDiff diff)
    {
        if (file != Selected)
        {
            return true;
        }

        var before = Choices.Of(file);
        SetDiff(diff);
        return !Diff.HasOtherTools && NoticesOf(diff).Count == _notices && Choices.Of(file) == before;
    }

    public void FilterChanged() => Rebuild();

    // To its first file, from the filter.
    public void FocusList()
    {
        _hasFocus = true;
        if (_rows.IndexOf(_cursor) < 0 && FirstFile() is >= 0 and var row)
        {
            SelectOnly(row);
        }
    }

    // A text field has the keyboard now.
    public void LoseFocus() => _hasFocus = false;

    public void SelectFile(string path)
    {
        if (_rows.IndexOf(path) is >= 0 and var row)
        {
            SelectOnly(row);
            Files.Reveal(row);
        }
    }

    // Returns whether it was used.
    public bool Key(int key)
    {
        if (OpenedStash != null)
        {
            return StashKey(key);
        }

        var isShift = Keyboard.IsDown(Keyboard.Shift);
        var isControl = Keyboard.IsDown(Keyboard.Control);
        var row = _rows.IndexOf(_cursor);
        switch (key)
        {
            case var _ when Files.Step(key, row, _rows.Rows.Count) is { } next:
                _hasFocus = true;
                Select(next, isShift, isControl: false);
                Files.Reveal(next);
                return true;
            case Keyboard.Space when row >= 0:
                Toggle(row);
                return true;
            case Keyboard.Left or Keyboard.Right when row >= 0 && _isTree:
                MoveInTree(row, key == Keyboard.Right);
                return true;
            case Keyboard.Delete when row >= 0:
                actions.Discard();
                return true;
            case 'A' when isControl && _rows.Rows.Count > 0:
                _hasFocus = true;
                Mark(_rows.Rows.Select(r => r.Key));
                return true;
            default:
                return false;
        }
    }

    public Rectangle ListArea => _list;

    // Those that can be drawn without the rest.
    public IReadOnlyList<(Rectangle Area, Action<Canvas> Draw)> Lists =>
        [(_list, DrawList), (_stashArea, canvas => DrawStashes(canvas, _stashArea)), (OpenedStash == null ? default : _stashed.ListArea, _stashed.DrawList), (FileHeader, DrawHeaderOfFile)];

    // Empty unless exactly one file is selected.
    public Rectangle FileHeader { get; private set; }

    // Whether only the diff moved.
    public bool Scroll(Point at, int pixels)
    {
        if (Panel is { } panel && panel.DescriptionPlace.Contains(at))
        {
            return panel.ScrollDescription(pixels);
        }

        var list = ListAt(at);
        list?.ScrollTo(list.Y + pixels);
        return list == null || list == DiffRows;
    }

    public RowList? ListAt(Point at)
    {
        var inDiff = _diffArea.Contains(at) ? Diff.Rows : null;
        var list = OpenedStash == null ? inDiff : _stashed.ListAt(at);
        list = _stashArea.Contains(at) ? _stashRows : list;
        return _list.Contains(at) ? Files : list;
    }

    public void ScrollDiff(double y) => DiffRows.ScrollTo(y);

    // After its state was changed from outside.
    public void UpdatePanel()
    {
        var files = _status?.Files ?? [];
        var count = Choices.Count(files);
        Panel?.Update(new CommitState(count, count == 1 ? files.First(f => Choices.Of(f) != TickState.Off) : null, _status?.Branch, Last, _isBusy, IsCommitting));
    }

    // Set by hand or by another tick. Takes all selected rows along when the row is one of them.
    public void Toggle(int row)
    {
        var files = _marked.Contains(_rows.Rows[row].Key) ? SelectedFiles : [.. _rows.FilesOf(_rows.Rows[row])];
        SetChosen(files, Choices.Of(_rows.Files, _rows.Rows[row].First, _rows.Rows[row].Count) != TickState.On);
    }

    public void ToggleAll() => SetChosen(_rows.Files, Choices.Of(_rows.Files, 0, _rows.Files.Count) != TickState.On);

    public void ChooseLines(LineChoice lines)
    {
        if (Selected is { } file && !(IsCommitting && _isBusy))
        {
            Choices.Set(file, lines);
            Diff.Choice = lines;
            UpdatePanel();
            actions.Redraw();
        }
    }

    // After its files or the ticks were changed by a commit.
    public void Committed()
    {
        Choices.LeaveOutTheRest();
        RefreshDiff();
        UpdatePanel();
    }

    public void HideFields()
    {
        Filter?.Hide();
        Panel?.Summary.Hide();
        Panel?.Description.Hide();
    }

    public void Dispose()
    {
        Panel?.Dispose();
        Filter?.Dispose();
    }

    public void SetChosen(IReadOnlyList<ChangedFile> files, bool isChosen)
    {
        if (IsCommitting && _isBusy)
        {
            return;
        }

        Choices.Set(files, isChosen);
        RefreshDiff();
        UpdatePanel();
        actions.Redraw();
    }

    // After other lines were chosen.
    private void RefreshDiff()
    {
        if (!Diff.IsWaiting)
        {
            SetDiff(Diff.Diff);
        }
    }

    private void SetDiff(FileDiff? diff)
    {
        Diff.Replace(diff);
        Diff.Choice = diff != null && Selected is { } file ? ChoiceOf(file, diff) : null;
    }

    // While changes in whitespace are hidden the lines are others, so only a file that is chosen as a whole can show it.
    private LineChoice? ChoiceOf(ChangedFile file, FileDiff diff) => (diff.HasChoice, diff.HidesWhitespace, Choices.Of(file)) switch
    {
        (true, _, _) => Choices.LinesOf(file, diff),
        (_, true, TickState.On) => LineChoice.All(diff),
        (_, true, TickState.Off) => LineChoice.None(diff),
        _ => null,
    };

    // After the files, the filter or the kind of list changed. The same rows stay selected, as far as they are still there.
    private void Rebuild(bool isRead = false)
    {
        var files = _status?.Files ?? [];
        var before = Selected?.Path;
        _rows = ChangeRows.Build(files, Filter?.Text ?? string.Empty, _isTree ? _closed : null);
        Files.Layout(_rows.Rows.Count, Files.RowHeight, Files.View);
        _ = _marked.RemoveWhere(k => _rows.IndexOf(k) < 0);
        if (_marked.Count == 0)
        {
            var first = FirstFile();
            _cursor = _anchor = first < 0 ? null : _rows.Rows[first].Key;
            if (_cursor != null)
            {
                _ = _marked.Add(_cursor);
            }
        }

        UpdatePanel();
        // Its diff stays on screen until the new one is there.
        if (isRead || Selected == null || Selected.Path != before)
        {
            ReadSelected(before);
        }
    }

    private int FirstFile()
    {
        for (var i = 0; i < _rows.Rows.Count; i++)
        {
            if (_rows.Rows[i].File != null)
            {
                return i;
            }
        }

        return -1;
    }

    private void SelectOnly(int row) => Select(row, isRange: false, isControl: false);

    private void Select(int row, bool isRange, bool isControl)
    {
        var key = _rows.Rows[row].Key;
        _cursor = key;
        if (isRange && _rows.IndexOf(_anchor) is >= 0 and var from)
        {
            Mark(_rows.Rows.Skip(Math.Min(from, row)).Take(Math.Abs(from - row) + 1).Select(r => r.Key));
            return;
        }

        _anchor = key;
        if (!isControl)
        {
            Mark([key]);
        }
        else
        {
            // The last one stays.
            Mark(_marked.Contains(key) && _marked.Count > 1 ? _marked.Where(k => k != key) : _marked.Append(key));
        }
    }

    private void Mark(IEnumerable<string> keys)
    {
        var before = Selected?.Path;
        var marked = keys.ToList();
        _marked.Clear();
        _marked.UnionWith(marked);
        ReadSelected(before);
    }

    private void ReadSelected(string? before)
    {
        var file = Selected;
        if (file?.Path != before || file == null)
        {
            if (file != null)
            {
                Diff.Wait();
            }
            else
            {
                SetDiff(null);
                Diff.Rows.ScrollTo(0);
            }
        }

        if (file != null)
        {
            var head = _status!.Head;
            Diff.Read = () => actions.ReadDiff(file, head, Diff.IsForced);
            Diff.Read();
        }
        else
        {
            Diff.Read = null;
        }
    }

    private void Click(int row, Point at)
    {
        _stash = null;
        _hasFocus = true;
        Select(row, Keyboard.IsDown(Keyboard.Shift), Keyboard.IsDown(Keyboard.Control));
        if (_rows.Rows[row].File == null && _marked.Count == 1)
        {
            _ = OpenOrClose(row, isOpen: _closed.Contains(_rows.Rows[row].Folder));
        }
        else if (_clicks.Add(at) == 2 && Selected is { } file)
        {
            actions.Open(file);
        }
    }

    // Of all folders in it. The folder itself stays open.
    public void OpenContents(string folder, bool isOpen)
    {
        var all = ChangeRows.Build(_status?.Files ?? [], string.Empty, new HashSet<string>());
        _closed.ExceptWith(FoldersIn(folder));
        if (!isOpen)
        {
            _closed.UnionWith(FoldersIn(folder).Where(f => f != folder));
        }

        Rebuild();
        actions.Redraw();

        IEnumerable<string> FoldersIn(string root) => all.Rows.Where(r => r.File == null && $"{r.Folder}/".StartsWith($"{root}/", StringComparison.Ordinal)).Select(r => r.Folder);
    }

    // Opens or closes the folder. When there is nothing to open or close, goes to what is in it or to the folder around it.
    private void MoveInTree(int row, bool isInto)
    {
        if (OpenOrClose(row, isInto))
        {
            return;
        }

        var rows = _rows.Rows;
        var next = isInto && rows[row].File == null ? row + 1 : row;
        while (!isInto && next > 0 && rows[next].Depth >= rows[row].Depth)
        {
            next--;
        }

        if (next != row && (isInto || rows[next].Depth < rows[row].Depth))
        {
            _hasFocus = true;
            SelectOnly(next);
            Files.Reveal(next);
        }
    }

    // Returns whether it was not so already.
    private bool OpenOrClose(int row, bool isOpen)
    {
        var isChanged = _rows.Rows[row] is { File: null } folder && (isOpen ? _closed.Remove(folder.Folder) : _closed.Add(folder.Folder));
        if (isChanged)
        {
            Rebuild();
        }

        return isChanged;
    }
}