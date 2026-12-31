using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.History;

// Commits on their way to another place: dragged with the mouse, or moved with the arrow keys.
internal sealed partial class HistoryView
{
    // How far the mouse has to go before a click becomes dragging.
    private const int DragDistance = 5;
    private const int MarkHeight = 3;

    private IReadOnlyList<Commit> _moved = [];
    private bool _isByKeyboard;
    // Between the row before and this one. -1 for none.
    private int _place = -1;
    // The row whose commit the others would become a part of. -1 for none.
    private int _target = -1;

    // Dragged with the mouse.
    public bool IsDragging => _moved.Count > 0 && !_isByKeyboard;

    public IReadOnlyList<Commit> Moved => _moved;

    // The place is chosen with the arrow keys afterwards.
    public void StartMoving(IReadOnlyList<Commit> commits)
    {
        (_moved, _isByKeyboard) = (commits, true);
        _place = _commits.FindIndex(c => c.Hash == commits[0].Hash);
        FocusList();
        _actions.Redraw();
    }

    public void StopMoving()
    {
        if (_moved.Count > 0)
        {
            (_moved, _isByKeyboard, _place, _target) = ([], false, -1, -1);
            _actions.Redraw();
        }
    }

    // Returns what follows the mouse.
    private Action<Point> Grab(int row, Point from, int distance)
    {
        StopMoving();
        // Several are dragged together, so a click on one of them can't select it before the button is released.
        if (_marked.Count < 2 || !_marked.Contains(_commits[row].Hash) || Keyboard.IsDown(Keyboard.Shift))
        {
            Click(row);
        }

        _actions.Redraw();
        var selected = Selected;
        return to =>
        {
            if (_moved.Count == 0 && Math.Abs(to.X - from.X) < distance && Math.Abs(to.Y - from.Y) < distance)
            {
                return;
            }

            _moved = selected;
            Aim(to);
            _actions.Dragged(to);
            _actions.Redraw();
        };
    }

    // The mouse button was released. Whether something else, such as the list of branches, got them is not known here.
    private void Release(int row, Point at)
    {
        var (moved, place, target) = (_moved, _place, _target);
        StopMoving();
        if (moved.Count == 0)
        {
            Click(row);
            _actions.Redraw();
        }
        else if (target >= 0)
        {
            _actions.Squash(moved, _commits[target]);
        }
        else if (place >= 0)
        {
            _actions.Move(moved, place);
        }
        else
        {
            _actions.Dropped(moved, at);
        }
    }

    private void Aim(Point at)
    {
        (_place, _target) = (-1, -1);
        if (!_actions.CanMove() || !_listArea.Contains(at))
        {
            return;
        }

        // Towards what is not on screen.
        var edge = Rows.RowHeight / 2;
        if (at.Y < _listArea.Top + edge || at.Y > _listArea.Bottom - edge)
        {
            Rows.ScrollTo(Rows.Y + (at.Y < _listArea.Top + edge ? -edge : edge));
            ReadMore();
        }

        var y = at.Y - _listArea.Y + (int)Rows.Y;
        var row = Math.Min(y / Rows.RowHeight, _commits.Count - 1);
        var within = y - (row * Rows.RowHeight);
        if (within < Rows.RowHeight / 4)
        {
            _place = row;
        }
        else if (within > Rows.RowHeight * 3 / 4)
        {
            _place = row + 1;
        }
        else if (_moved.All(c => c.Hash != _commits[row].Hash))
        {
            _target = row;
        }
    }

    // While the place is chosen with the keyboard.
    private bool MovingKey(int key)
    {
        switch (key)
        {
            case Keyboard.Up or Keyboard.Down:
                _place = Math.Clamp(_place + (key == Keyboard.Down ? 1 : -1), 0, _commits.Count);
                Rows.Reveal(Math.Min(_place, _commits.Count - 1));
                Rows.Reveal(Math.Max(_place - 1, 0));
                ReadMore();
                return true;
            case Keyboard.Enter:
                var (moved, place) = (_moved, _place);
                StopMoving();
                _actions.Move(moved, place);
                return true;
            case Keyboard.Escape:
                StopMoving();
                return true;
            default:
                return false;
        }
    }

    // Over the rows.
    private void DrawPlace(Canvas canvas)
    {
        if (_target >= 0)
        {
            var row = Rectangle.Intersect(BoundsOf(_target), _listArea);
            var line = canvas.Scaled(2);
            canvas.Fill(row with { Height = line }, Palette.Accent);
            canvas.Fill(row with { Y = row.Bottom - line, Height = line }, Palette.Accent);
            canvas.Fill(row with { Width = line }, Palette.Accent);
            canvas.Fill(row with { X = row.Right - line, Width = line }, Palette.Accent);
        }
        else if (_place >= 0)
        {
            var height = canvas.Scaled(MarkHeight);
            var y = Math.Clamp(_listArea.Y + Rows.Top(_place) - (height / 2), _listArea.Top, _listArea.Bottom - height);
            canvas.Fill(new Rectangle(_listArea.X, y, _listArea.Width, height), Palette.Accent);
            if (_isByKeyboard)
            {
                const string Hint = "Enter: move here";
                // At the right, where a title rarely reaches.
                var width = canvas.Fonts.Text.Measure(Hint) + canvas.Scaled(16);
                var box = new Rectangle(_listArea.Right - canvas.Scaled(Padding) - width, Math.Min(y + height + canvas.Scaled(3), _listArea.Bottom - canvas.Scaled(22)), width, canvas.Scaled(20));
                canvas.RoundBox(box, 6, Palette.Accent, Palette.Accent);
                canvas.Fonts.Text.Draw(canvas.Dc, Hint, box, Palette.White, DRAW_TEXT_FORMAT.DT_CENTER);
            }
        }
    }
}