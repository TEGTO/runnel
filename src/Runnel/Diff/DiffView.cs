using Runnel.Native;
using Runnel.Window;
using System.Drawing;

namespace Runnel.Diff;

// What the view can't do itself.
internal sealed record DiffActions
{
    public Func<DiffOptions> Options { get; init; } = () => new();

    public Action Redraw { get; init; } = () => { };

    public Action RedrawDiff { get; init; } = () => { };

    // Below what was clicked.
    public Action<Rectangle> ShowOptions { get; init; } = _ => { };

    public Action<Point, IReadOnlyList<MenuItem?>> ShowMenu { get; init; } = (_, _) => { };

    public Action<string> Copy { get; init; } = _ => { };

    // Asked for when the next diff may take long.
    public Action RedrawLater { get; init; } = () => { };

    // Because lines can't be chosen while some changes are hidden.
    public Action AskForWhitespace { get; init; } = () => { };
}

// The changes of one file, old and new in one column or beside each other. Sizes are for 96 dpi and scale with the window.
// Three things are counted here: lines of the diff, rows that hold one or two of them, and visual rows, of which a long line has several.
internal sealed partial class DiffView(DiffActions actions)
{
    public const int RowHeight = 20;
    private const int HandleWidth = 16;
    private const int DigitWidth = 10;
    private const int MinDigits = 3;
    private const int TickWidth = 18;
    private const int TickIcon = 12;
    private const int Padding = 10;
    private const int NumberPadding = 5;
    private const int MarkWidth = 20;

    // The numbers and the code of one version, or of both in one column.
    private readonly record struct Side(int Gutter, int Text, int TextEnd);

    // A part of a line that stands in one visual row.
    private readonly record struct Piece(int Row, bool IsRight, int Start, int End, int Y, bool IsFirst);

    // Of the diff before.
    private const int LongWait = 150;

    private readonly List<Piece> _pieces = [];
    private readonly RowList _sideways = new();
    private FileDiff? _diff;
    // Null while the diff is that of the chosen file.
    private long? _waitingSince;
    private FileContents? _contents;
    // Whether the contents belong to the diff, and not to the one before it. Those are good enough for colours.
    private bool _isCurrent;
    private Expansion _expansion = Expansion.None;
    private List<DiffRow> _rows = [];
    private int _newLines = -1;
    // The visual row each one begins at, and one more behind the last.
    private int[] _starts = [0];
    // The line that was at the top, to scroll back to it, and how far it was scrolled out.
    private (ShownLine Line, double Out)? _anchor;
    private DiffOptions _options = new();
    // Of the longest line number.
    private int _digits = MinDigits;
    private TextPainter? _font;
    private CodeText _code = new(1, _ => 1);
    // Where the last frame had it.
    private Rectangle _area;
    private readonly Side[] _sides = new Side[2];
    private int _handleLeft;
    private int _handle;
    private int _gutter;
    private int _textWidth;
    // From where the text begins to the code: the mark and what is around it.
    private int _codeIndent;

    public RowList Rows { get; } = new();

    // Null shows nothing.
    public FileDiff? Diff => _waitingSince == null ? _diff : null;

    public void Replace(FileDiff? diff)
    {
        if (_waitingSince != null)
        {
            // Nothing of the other file is taken for this one.
            _waitingSince = null;
            Set(null);
        }

        Set(diff);
    }

    private void Set(FileDiff? value)
    {
        if (value != null && _diff != null && value.Text == _diff.Text && value.Note == _diff.Note)
        {
            _diff = value;
            return;
        }

        if (value == null)
        {
            (_contents, _anchor, IsForced) = (null, null, false);
        }
        else
        {
            KeepPlace();
        }

        // The whole file stays wanted, also of the next one.
        _expansion = _expansion.IsAll ? Expansion.All : Expansion.None;
        (_diff, _isCurrent, _sidewaysAt, _cursor) = (value, false, 0, -1);
        _digits = Math.Max(MinDigits, $"{value?.Lines.TakeLast(3).Max(l => (int?)Math.Max(l.OldNumber, l.NewNumber)) ?? 0}".Length);
        Build();
    }

    // Another file was chosen. What is there stays on screen until its diff has arrived, unless that takes long, and does nothing meanwhile.
    public void Wait()
    {
        if (_diff == null)
        {
            Rows.ScrollTo(0);
            return;
        }

        (_waitingSince, IsForced) = (Environment.TickCount64, false);
        actions.RedrawLater();
    }

    public bool IsWaiting => _waitingSince != null;

    private bool IsLate => Environment.TickCount64 - _waitingSince >= LongWait;

    // Room for ticks beside the numbers, also while there are none.
    public bool HasTicks { get; init; } = true;

    // What will be committed. Null when the lines can't be chosen.
    public LineChoice? Choice { get; set; }

    // Although it is large. Until another file is shown.
    public bool IsForced { get; private set; }

    // Reads the diff again.
    public Action? Read { get; set; }

    // Null when there is no file to show.
    public Action? Explore { get; set; }

    public bool IsWholeFile => _expansion.IsAll;

    // Whether there can be lines that are left out.
    public bool HasMore => _diff is { Lines.Count: > 0, IsSubmodule: false } && DiffParser.ReadHeader(_diff.TextOf(_diff.Lines[0])) is { OldNumber: > 0, NewNumber: > 0 };

    private bool CanExpand => _isCurrent && _contents?.New != null && HasMore;

    // Returns whether they are of the diff that is shown.
    public bool Show(FileDiff diff, FileContents contents)
    {
        if (IsWaiting || !ReferenceEquals(diff, _diff))
        {
            return false;
        }

        (_contents, _isCurrent) = (contents, true);
        _scaled.Clear();
        if (_newLines != (CanExpand ? contents.New!.Count : -1))
        {
            KeepPlace();
            Build();
        }

        return true;
    }

    public void ToggleWholeFile()
    {
        KeepPlace();
        _expansion = _expansion.IsAll ? Expansion.None : Expansion.All;
        Build();
        actions.Redraw();
    }

    // Registers what can be done with the mouse. Without the two actions nothing can be chosen.
    public void AddAreas(Canvas canvas, Rectangle area, Action<LineChoice>? choose = null, Action<Point, LineChoice>? showMenu = null)
    {
        // Also without a diff: it may arrive later, and then only the diff is drawn. One without lines has its own buttons.
        if (!IsWaiting && _diff?.Note != null)
        {
            return;
        }

        (_press, _menu) = (Press, Menu);
        _ = canvas.Area(new HotArea(area, Press, Menu, Part: Part) { IsText = IsText, IsHand = at => ExpanderAt(at) != null || (Choice != null && choose != null && PlaceAt(at) != null), TipAt = TipAt, TipFor = at => new Rectangle(_area.X, _area.Y + Rows.Top(Rows.RowAt(at.Y - _area.Y) ?? 0), ExpanderWidth, Rows.RowHeight) });
        canvas.ScrollTrack(Rows, area, actions.RedrawDiff);
        AddSidewaysTrack(canvas, area);

        // A number for each place that looks different.
        int Part(Point at)
        {
            if (ExpanderAt(at) is var (row, expander))
            {
                return -2 - (row * 8) - (int)expander;
            }

            return PlaceAt(at) is var (line, isHandle, _) ? (line * 2) + Convert.ToInt32(isHandle) : -1;
        }

        Action<Point>? Press(Point at)
        {
            if (IsWaiting)
            {
                return null;
            }

            if (ExpanderAt(at) is var (row, expander))
            {
                Expand(_rows[row].Gap, expander);
                return null;
            }

            if (PlaceAt(at) is not var (line, isHandle, isRight))
            {
                return BeginSelection(at);
            }

            if (choose != null && !_options.HidesWhitespace && Choice is { } before)
            {
                return PressNumber(before, at, line, isHandle, isRight);
            }

            if (choose != null && _options.HidesWhitespace)
            {
                actions.AskForWhitespace();
            }

            return null;
        }

        Action<Point>? PressNumber(LineChoice before, Point at, int line, bool isHandle, bool isRight)
        {
            if (isHandle)
            {
                var (first, last) = before.BlockAt(line);
                choose(before.With(first, last, before.StateOf(first, last) != TickState.On));
                return null;
            }

            var isChosen = !before.Has(line);
            Follow(at);
            return Follow;

            void Follow(Point to)
            {
                if (before.Diff == _diff)
                {
                    // Beside each other, the lines of the other version aren't dragged over.
                    choose(before.With(line, LineNear(to.Y, isRight) ?? line, isChosen, _options.IsSplit ? _diff.Lines[line].Kind : null));
                }
            }
        }

        void Menu(Point at)
        {
            if (!_options.HidesWhitespace && Choice is { } choice && PlaceAt(at) is var (line, isHandle, _))
            {
                var (first, last) = isHandle ? choice.BlockAt(line) : (line, line);
                showMenu?.Invoke(at, LineChoice.Only(choice.Diff, Enumerable.Range(first, last - first + 1)));
            }
            else if (Diff != null)
            {
                actions.ShowMenu(at, TextMenu);
            }
        }
    }

    private void Expand(int gap, Expander expander)
    {
        _expansion = _expansion.With(gap, expander);
        Build();
        actions.RedrawDiff();
    }

    // Called before the rows change. Several times is as good as once.
    private void KeepPlace()
    {
        if (_anchor != null || Rows.Y <= 0)
        {
            return;
        }

        for (var row = RowOf(Rows.Visible.First); row < _rows.Count; row++)
        {
            if ((_rows[row].Right ?? _rows[row].Left) is { } line)
            {
                _anchor = (line, Math.Max(0, Rows.Y - ((double)_starts[row] * Rows.RowHeight)));
                return;
            }
        }
    }

    private void ReturnToPlace()
    {
        // The lines may not be there before the rest of the file is.
        if (_anchor is not var (line, scrolled) || (!_expansion.IsNone && !_isCurrent))
        {
            return;
        }

        _anchor = null;
        var row = _rows.FindIndex(r => IsThere(r.Left) || IsThere(r.Right));
        if (row >= 0)
        {
            Rows.ScrollTo(((double)_starts[row] * Rows.RowHeight) + Math.Min(scrolled, (double)(_starts[row + 1] - _starts[row] - 1) * Rows.RowHeight));
        }

        bool IsThere(ShownLine? other) => line.NewNumber > 0 ? other?.NewNumber >= line.NewNumber : other?.OldNumber >= line.OldNumber;
    }

    private void Build()
    {
        var expansion = Expansion.None;
        _newLines = -1;
        if (CanExpand)
        {
            (expansion, _newLines) = (_expansion, _contents!.New!.Count);
        }

        _rows = _diff == null ? [] : DiffRows.Build(_diff, _options.IsSplit, expansion, _newLines);
        _pieces.Clear();
        _selection = null;
        Wrap();
        FindAll();
        ChooseHit();
    }

    // After the rows or the width have changed.
    private void Wrap()
    {
        _starts = new int[_rows.Count + 1];
        var widest = 0;
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            var height = row.Expander == (Expander.Up | Expander.Down) ? 2 : 1;
            foreach (var isRight in new ReadOnlySpan<bool>([false, true]))
            {
                if (LineIn(row, isRight) is not { } line)
                {
                    continue;
                }

                if (_options.WrapsLines && _textWidth > 0)
                {
                    height = Math.Max(height, _code.CountRows(TextOf(line), _textWidth));
                }
                else if (!_options.WrapsLines)
                {
                    widest = Math.Max(widest, _code.WidthTo(TextOf(line)) + _code.Cell);
                }
            }

            _starts[i + 1] = _starts[i] + height;
        }

        _sideways.Layout(widest, 1, Math.Max(1, _textWidth));
        _sideways.ScrollTo(_sidewaysAt);
        Rows.Layout(_starts[^1], Rows.RowHeight, Rows.View);
        ReturnToPlace();
    }

    // Where everything goes in this frame.
    private void Place(Canvas canvas, Rectangle area)
    {
        var options = actions.Options();
        var isOther = options.IsSplit != _options.IsSplit;
        var isStale = isOther || options.WrapsLines != _options.WrapsLines || _font != canvas.Fonts.Code;
        if (isStale)
        {
            KeepPlace();
        }

        _options = options;
        if (_font != canvas.Fonts.Code)
        {
            _font = canvas.Fonts.Code;
            _code = new CodeText(_font.Measure("0"), _font.Measure);
        }

        (_area, _codeIndent) = (area, canvas.Scaled(Padding + MarkWidth));
        _handle = Choice == null ? 0 : canvas.Scaled(HandleWidth);
        var number = canvas.Scaled((_digits * DigitWidth) + NumberPadding);
        _gutter = (options.IsSplit ? number : 2 * number) + (HasTicks ? canvas.Scaled(TickWidth) : 0);
        var half = (area.Width - _handle) / 2;
        _handleLeft = options.IsSplit && HasTicks ? area.X + half : area.X;
        var right = _handleLeft + _handle;
        _sides[0] = (options.IsSplit, HasTicks) switch
        {
            (true, true) => new Side(area.X + half - _gutter, area.X, area.X + half - _gutter),
            (true, false) => new Side(area.X, area.X + _gutter, area.X + half),
            _ => new Side(right, right + _gutter, area.Right),
        };
        _sides[1] = options.IsSplit ? new Side(area.Right - half, area.Right - half + _gutter, area.Right) : default;
        // Both columns break their lines at the same place. The scroll bar covers the end.
        var column = options.IsSplit ? half : area.Width - _handle;
        var width = Math.Max(1, column - _gutter - canvas.Scaled(Padding + MarkWidth + Padding));
        if (width != _textWidth)
        {
            KeepPlace();
            (_textWidth, isStale) = (width, true);
        }

        // Before anything else: with the full height, the end could not be reached.
        LeaveRoomForBar();
        Rows.Layout(Rows.Count, canvas.Scaled(RowHeight), _area.Height);
        if (isOther)
        {
            Build();
        }
        else if (isStale)
        {
            Wrap();
        }

        LeaveRoomForBar();
        Rows.Layout(Rows.Count, Rows.RowHeight, _area.Height);

        void LeaveRoomForBar() => _area.Height = options.WrapsLines || _sideways.Count <= _sideways.View ? area.Height : Math.Max(1, area.Height - canvas.Scaled(TrackWidth));
    }

    private static ShownLine? LineIn(DiffRow row, bool isRight) => isRight ? row.Right : row.Left;

    private ReadOnlySpan<char> TextOf(ShownLine line) => line.Index >= 0 ? _diff!.TextOf(_diff.Lines[line.Index]) : _contents!.New!.Line(line.NewNumber);

    private int RowOf(int visualRow) => Array.BinarySearch(_starts, visualRow) is var found && found >= 0 ? found : ~found - 1;

    private int? RowAt(int y) => Rows.RowAt(y - _area.Y) is { } visualRow ? RowOf(visualRow) : null;

    // A line of the diff at that height or above it.
    private int? LineNear(int y, bool isRight)
    {
        var row = RowOf((int)Math.Clamp((Rows.Y + y - _area.Y) / Rows.RowHeight, 0, Math.Max(0, Rows.Count - 1)));
        while (row >= 0 && LineIn(_rows[row], isRight) is not { Index: >= 0 })
        {
            row--;
        }

        return row < 0 ? null : LineIn(_rows[row], isRight)!.Value.Index;
    }

    // Null where there is no changed line, and right of the numbers.
    private (int Line, bool IsHandle, bool IsRight)? PlaceAt(Point at)
    {
        if (IsWaiting || !_area.Contains(at) || RowAt(at.Y) is not { } row)
        {
            return null;
        }

        var (left, right) = (ChangeIn(_rows[row].Left), ChangeIn(_rows[row].Right));
        if (at.X >= _handleLeft && at.X < _handleLeft + _handle)
        {
            return (left ?? right) is { } line ? (line, true, left == null) : null;
        }

        if (IsIn(_sides[0]))
        {
            return left is { } old ? (old, false, false) : null;
        }

        return _options.IsSplit && IsIn(_sides[1]) && right is { } added ? (added, false, true) : null;

        bool IsIn(Side side) => at.X >= side.Gutter && at.X < side.Gutter + _gutter;

        static int? ChangeIn(ShownLine? line) => line is { Kind: DiffLineKind.Added or DiffLineKind.Deleted } change ? change.Index : null;
    }

    // The row with the button, and what it does.
    private (int Row, Expander Expander)? ExpanderAt(Point at)
    {
        if (IsWaiting || !CanExpand || !_area.Contains(at) || at.X >= _area.X + ExpanderWidth || Rows.RowAt(at.Y - _area.Y) is not { } visualRow)
        {
            return null;
        }

        var row = RowOf(visualRow);
        return ExpanderIn(_rows[row], visualRow - _starts[row]) is var expander and not Expander.None ? (row, expander) : null;
    }

    private int ExpanderWidth => _options.IsSplit ? _gutter : _handle + _gutter;

    // Down on top, because it belongs to the lines above.
    private static Expander ExpanderIn(DiffRow row, int visualRow)
    {
        if (row.Expander != (Expander.Up | Expander.Down))
        {
            return row.Expander;
        }

        return visualRow == 0 ? Expander.Down : Expander.Up;
    }

    private string? TipAt(Point at) => ExpanderAt(at)?.Expander switch
    {
        Expander.Up => "Expand Up",
        Expander.Down => "Expand Down",
        Expander.All => "Expand All",
        _ => null,
    };
}