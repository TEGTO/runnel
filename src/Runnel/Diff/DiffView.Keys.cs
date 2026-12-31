using Runnel.Window;
using System.Drawing;

namespace Runnel.Diff;

// The keyboard in the diff. It goes from one place that does something to the next, and there does what the mouse does.
internal sealed partial class DiffView
{
    private const int FrameWidth = 2;

    // The visual row it is at. It may have become one where nothing can be done.
    private int _cursor = -1;
    private bool _isCursorRight;
    private Func<Point, Action<Point>?>? _press;
    private Action<Point>? _menu;

    // As of the last full frame.
    public bool HasFocus { get; private set; }

    // In a frame of the whole window, because only those know what has the keyboard.
    public void AddFocusStop(Canvas canvas) => HasFocus = _diff is { Note: null } && canvas.FocusStop(Key);

    private bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Up or Keyboard.Down:
                Move(key == Keyboard.Up ? -1 : 1);
                break;
            case Keyboard.Left or Keyboard.Right:
                _isCursorRight = key == Keyboard.Right;
                break;
            case Keyboard.PageUp or Keyboard.PageDown:
                Rows.ScrollTo(Rows.Y + (key == Keyboard.PageUp ? -Rows.View : Rows.View));
                _cursor = -1;
                break;
            case Keyboard.Home or Keyboard.End:
                Rows.ScrollTo(key == Keyboard.Home ? 0 : double.MaxValue);
                _cursor = key == Keyboard.Home ? -1 : NextPlace(Rows.Count, -1);
                break;
            case Keyboard.Space or Keyboard.Enter:
                Use(at => _ = _press?.Invoke(at), isBlock: key == Keyboard.Enter);
                break;
            case Keyboard.Menu:
            case Keyboard.F10 when Keyboard.IsDown(Keyboard.Shift):
                Use(at => _menu?.Invoke(at), isBlock: false);
                break;
            default:
                return false;
        }

        actions.RedrawDiff();
        return true;
    }

    private void Move(int step)
    {
        var next = NextPlace(Cursor(), step);
        if (next < 0)
        {
            // Nothing more to do there, but maybe to read.
            Rows.ScrollTo(Rows.Y + (step * Rows.RowHeight));
            return;
        }

        _cursor = next;
        Rows.Reveal(next);
    }

    private void Use(Action<Point> use, bool isBlock)
    {
        _cursor = Cursor();
        if (_cursor < 0)
        {
            return;
        }

        Rows.Reveal(_cursor);
        var x = FrameAt(_cursor).X;
        use(new Point(isBlock && _handle > 0 && _rows[RowOf(_cursor)].Header == null ? _handleLeft : x, _area.Y + Math.Max(0, Rows.Top(_cursor)) + 1));
    }

    // Where it is, or else the first place on screen or behind it.
    private int Cursor()
    {
        if (_cursor >= 0 && IsPlace(_cursor))
        {
            return _cursor;
        }

        var next = NextPlace(Math.Max(_cursor, Rows.Visible.First) - 1, 1);
        return next >= 0 ? next : NextPlace(Rows.Count, -1);
    }

    private int NextPlace(int from, int step)
    {
        for (var i = from + step; i >= 0 && i < Rows.Count; i += step)
        {
            if (IsPlace(i))
            {
                return i;
            }
        }

        return -1;
    }

    private bool IsPlace(int visualRow)
    {
        if (visualRow >= Rows.Count)
        {
            return false;
        }

        var row = RowOf(visualRow);
        return _rows[row].Header != null
            ? CanExpand && ExpanderIn(_rows[row], visualRow - _starts[row]) != Expander.None
            : HasTicks && visualRow == _starts[row] && (IsChange(_rows[row].Left) || IsChange(_rows[row].Right));
    }

    private static bool IsChange(ShownLine? line) => line is { Kind: DiffLineKind.Added or DiffLineKind.Deleted };

    // Around the button, or the numbers of the version it is at.
    private Rectangle FrameAt(int visualRow)
    {
        var row = _rows[RowOf(visualRow)];
        var y = _area.Y + Rows.Top(visualRow);
        if (row.Header != null)
        {
            return new Rectangle(_area.X, y, ExpanderWidth, Rows.RowHeight);
        }

        var isRight = _options.IsSplit && (_isCursorRight ? IsChange(row.Right) : !IsChange(row.Left));
        return new Rectangle(_sides[isRight ? 1 : 0].Gutter, y, _gutter, Rows.RowHeight);
    }

    private void DrawCursor(Canvas canvas)
    {
        if (!HasFocus || Cursor() is not (>= 0 and var cursor))
        {
            return;
        }

        var (frame, line, color) = (FrameAt(cursor), canvas.Scaled(FrameWidth), canvas.Palette.Text);
        Fill(canvas, frame with { Height = line }, color);
        Fill(canvas, frame with { Y = frame.Bottom - line, Height = line }, color);
        Fill(canvas, frame with { Width = line }, color);
        Fill(canvas, frame with { X = frame.Right - line, Width = line }, color);
    }
}