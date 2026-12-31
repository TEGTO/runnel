using Runnel.Native;
using Runnel.Window;
using System.Drawing;
using System.Text;

namespace Runnel.Diff;

// Selecting, copying and searching.
internal sealed partial class DiffView
{
    private static readonly long DoubleClick = TimeSpan.FromMilliseconds(500).Ticks;

    // Stays in the version it was begun in. From is where it began, which may be behind the other end.
    private (bool IsRight, (int Row, int Place) From, (int Row, int Place) To)? _selection;
    private (Point At, long When) _pressed;
    private string _query = string.Empty;
    private readonly List<(int Row, bool IsRight, int Start)> _hits = [];
    private int _hit = -1;

    // Whether the last click was into the text.
    public bool IsActive { get; private set; }

    public bool HasSelection => _selection is { } selected && selected.From != selected.To;

    public bool HasText => _diff is { Note: null, Lines.Count: > 0 };

    // Without the marks, and without what stands between the blocks.
    public string SelectedText
    {
        get
        {
            var text = new StringBuilder();
            if (Selected is var (isRight, from, to))
            {
                for (var row = from.Row; row <= to.Row; row++)
                {
                    if (LineIn(_rows[row], isRight) is { } line)
                    {
                        var all = TextOf(line);
                        var start = row == from.Row ? from.Place : 0;
                        _ = text.Append(all[start..(row == to.Row ? to.Place : all.Length)]).Append(row == to.Row ? string.Empty : "\r\n");
                    }
                }
            }

            return text.ToString();
        }
    }

    // In the order of the text.
    private (bool IsRight, (int Row, int Place) From, (int Row, int Place) To)? Selected =>
        _selection is not var (isRight, from, to) || from.CompareTo(to) <= 0 ? _selection : (isRight, to, from);

    private IReadOnlyList<MenuItem?> TextMenu =>
    [
        new("Copy", "Ctrl+C", HasSelection ? CopySelection : null),
        new("Select all", "Ctrl+A", HasText ? SelectAll : null),
        null,
        new(_expansion.IsNone ? "Expand whole file" : "Collapse expanded lines", string.Empty, CanExpand ? ExpandOrCollapse : null),
    ];

    public void CopySelection() => actions.Copy(SelectedText);

    public void SelectAll()
    {
        var isRight = _options.IsSplit && (_selection?.IsRight ?? true);
        var last = _rows.FindLastIndex(r => LineIn(r, isRight) != null);
        if (last >= 0)
        {
            (_selection, IsActive) = ((isRight, (0, 0), (last, TextOf(LineIn(_rows[last], isRight)!.Value).Length)), true);
            actions.RedrawDiff();
        }
    }

    // Something else was clicked.
    public void Leave()
    {
        IsActive = false;
        if (_selection != null)
        {
            _selection = null;
            actions.RedrawDiff();
        }
    }

    // Shows where the text is from now on. Empty when nothing is searched for any more.
    public void Find(string text)
    {
        _query = text;
        FindAll();
        var top = RowOf(Math.Max(0, Rows.Visible.First));
        _hit = _hits.Count == 0 ? -1 : Math.Max(0, _hits.FindIndex(h => h.Row >= top));
        RevealHit();
    }

    // Which one of how many is shown, or null while nothing is searched for.
    public string? Found => (_query.Length, _hits.Count) switch
    {
        (0, _) => null,
        (_, 0) => "No results",
        _ => $"{_hit + 1} of {_hits.Count}",
    };

    // After the last one comes the first.
    public void FindNext(bool isBack)
    {
        if (_hits.Count > 0)
        {
            _hit = (_hit + (isBack ? _hits.Count - 1 : 1)) % _hits.Count;
            RevealHit();
        }
    }

    private void ExpandOrCollapse()
    {
        KeepPlace();
        _expansion = _expansion.IsNone ? Expansion.All : Expansion.None;
        Build();
        actions.Redraw();
    }

    private void FindAll()
    {
        _hits.Clear();
        for (var row = 0; row < _rows.Count && _query.Length > 0; row++)
        {
            // What stands on both sides is found once.
            var (left, right) = (_rows[row].Left, _rows[row].Right);
            Add(row, false, left is { Kind: DiffLineKind.Unchanged } && right != null ? null : left);
            Add(row, true, right);
        }

        void Add(int row, bool isRight, ShownLine? line)
        {
            var text = line is { } shown ? TextOf(shown) : default;
            for (var at = NextHit(text, 0); at >= 0; at = NextHit(text, at + _query.Length))
            {
                _hits.Add((row, isRight, at));
            }
        }
    }

    private int NextHit(ReadOnlySpan<char> text, int from) => text[from..].IndexOf(_query, StringComparison.OrdinalIgnoreCase) is >= 0 and var found ? from + found : -1;

    // In the middle, unless it can be seen already.
    private void RevealHit()
    {
        if (_hit >= 0)
        {
            var (row, isRight, start) = _hits[_hit];
            var text = TextOf(LineIn(_rows[row], isRight)!.Value);
            var visualRow = _starts[row] + (_options.WrapsLines ? _code.CountRows(text[..Math.Min(text.Length, start + 1)], _textWidth) - 1 : 0);
            var (first, last) = Rows.Visible;
            if (visualRow <= first || visualRow >= last)
            {
                Rows.ScrollTo(((visualRow + 0.5) * Rows.RowHeight) - (Rows.View / 2.0));
            }

            var x = _code.WidthTo(text[..start]);
            if (!_options.WrapsLines && (x < _sideways.Y || x + (_query.Length * _code.Cell) > _sideways.Y + _textWidth))
            {
                ScrollSideways(x - (_textWidth / 2) - _sideways.Y);
            }
        }

        actions.RedrawDiff();
    }

    private bool IsText(Point at) => _diff != null && _area.Contains(at) && ExpanderAt(at) == null && SideAt(at.X) != null;

    // Null over the numbers.
    private bool? SideAt(int x)
    {
        if (x >= _sides[0].Text && x < _sides[0].TextEnd)
        {
            return false;
        }

        return _options.IsSplit && x >= _sides[1].Text && x < _sides[1].TextEnd ? true : null;
    }

    // The nearest letter in a version, or null when nothing of it is on screen.
    private (int Row, int Place)? LetterAt(Point at, bool isRight)
    {
        Piece? nearest = null;
        foreach (var piece in _pieces)
        {
            if (piece.IsRight == isRight && (nearest == null || piece.Y <= at.Y))
            {
                nearest = piece;
            }
        }

        if (nearest is not { } found)
        {
            return null;
        }

        var text = TextOf(LineIn(_rows[found.Row], isRight)!.Value);
        var side = _sides[isRight ? 1 : 0];
        return (found.Row, found.Start + _code.PlaceAt(text[found.Start..found.End], at.X - side.Text - _codeIndent + (int)_sideways.Y));
    }

    private Action<Point>? BeginSelection(Point at)
    {
        if (SideAt(at.X) is not { } isRight || LetterAt(at, isRight) is not { } from)
        {
            return null;
        }

        IsActive = true;
        var isDouble = DateTime.UtcNow.Ticks - _pressed.When < DoubleClick && Math.Abs(at.X - _pressed.At.X) + Math.Abs(at.Y - _pressed.At.Y) < 5;
        _pressed = (at, DateTime.UtcNow.Ticks);
        if (isDouble)
        {
            var (start, end) = WordAt(TextOf(LineIn(_rows[from.Row], isRight)!.Value), from.Place);
            _selection = (isRight, (from.Row, start), (from.Row, end));
            actions.RedrawDiff();
            return null;
        }

        var begin = Keyboard.IsDown(Keyboard.Shift) && _selection is { } before && before.IsRight == isRight ? before.From : from;
        _selection = (isRight, begin, from);
        actions.RedrawDiff();
        var rows = _rows;
        return to =>
        {
            // The rows may be others by now.
            if (rows != _rows)
            {
                return;
            }

            if (to.Y < _area.Top || to.Y >= _area.Bottom)
            {
                Rows.ScrollTo(Rows.Y + (to.Y < _area.Top ? -Rows.RowHeight : Rows.RowHeight));
            }

            _selection = (isRight, begin, LetterAt(to, isRight) ?? begin);
            actions.RedrawDiff();
        };
    }

    // Letters, digits and "_" belong together. Anything else stands alone.
    private static (int Start, int End) WordAt(ReadOnlySpan<char> text, int place)
    {
        var (start, end) = (place, place);
        while (start > 0 && IsWord(text[start - 1]))
        {
            start--;
        }

        while (end < text.Length && IsWord(text[end]))
        {
            end++;
        }

        return start == end ? (start, Math.Min(text.Length, end + 1)) : (start, end);

        static bool IsWord(char letter) => char.IsLetterOrDigit(letter) || letter == '_';
    }

    private (int From, int To)? SelectedIn(Piece piece)
    {
        if (Selected is not var (isRight, from, to) || isRight != piece.IsRight || piece.Row < from.Row || piece.Row > to.Row)
        {
            return null;
        }

        return (piece.Row == from.Row ? from.Place : 0, piece.Row == to.Row ? to.Place : int.MaxValue);
    }
}