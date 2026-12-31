using Runnel.Git;
using Runnel.People;
using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.History;

// Commits on their way to another place: dragged with the mouse, or moved with the arrow keys.
internal sealed partial class HistoryView
{
    // How far the mouse has to go before a click becomes dragging.
    private const int DragDistance = 5;
    private const int MarkHeight = 2;
    private const int MarkCircle = 10;
    private const int CardWidth = 300;
    // Below the mouse.
    private const int CardTop = 15;
    private const int CountSide = 18;
    private const uint CountColor = 0xFFD33241;

    private IReadOnlyList<Commit> _moved = [];
    // The one of them that the mouse has taken.
    private Commit? _grabbed;
    private bool _isByKeyboard;
    // Between the row before and this one. -1 for none.
    private int _place = -1;
    // The row whose commit the others would become a part of. -1 for none.
    private int _target = -1;

    // Dragged with the mouse.
    public bool IsDragging => _moved.Count > 0 && !_isByKeyboard;

    public IReadOnlyList<Commit> Moved => _moved;

    // What letting go does, or null for nothing.
    public string? DragHint
    {
        get
        {
            var move = _moved.Count == 1 ? "Move commit here" : "Move commits here";
            var none = _place >= 0 ? move : null;
            return _target >= 0 ? $"Squash {_moved.Count + 1} commits" : none;
        }
    }

    public bool IsOverList(Point at) => _listArea.Contains(at);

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
        var (selected, grabbed) = (Selected, _commits[row]);
        return to =>
        {
            if (_moved.Count == 0 && Math.Abs(to.X - from.X) < distance && Math.Abs(to.Y - from.Y) < distance)
            {
                return;
            }

            (_moved, _grabbed) = (selected, grabbed);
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
        Rows.ScrollNear(_listArea, at.Y, Rows.RowHeight * 3 / 5);
        ReadMore();
        var y = at.Y - _listArea.Y + (int)Rows.Y;
        var row = Math.Min(y / Rows.RowHeight, _commits.Count - 1);
        var within = y - (row * Rows.RowHeight);
        if (within < Rows.RowHeight * 3 / 10)
        {
            _place = row;
        }
        else if (within >= Rows.RowHeight * 7 / 10)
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
        if (_place >= 0)
        {
            var height = canvas.Scaled(MarkHeight);
            var circle = canvas.Scaled(MarkCircle);
            var middle = Math.Clamp(_listArea.Y + Rows.Top(_place), _listArea.Top + (circle / 2), _listArea.Bottom - (circle / 2));
            var y = middle - (height / 2);
            canvas.Fill(Rectangle.FromLTRB(_listArea.X + circle, y, _listArea.Right, y + height), Palette.Accent);
            var ring = new Rectangle(_listArea.X, middle - (circle / 2), circle, circle);
            canvas.RoundBox(ring, MarkCircle / 2f, Palette.Accent, Palette.Accent);
            canvas.RoundBox(Rectangle.Inflate(ring, -height, -height), (MarkCircle / 2f) - MarkHeight, canvas.Palette.Background, canvas.Palette.Background);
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

    // The dragged commit beside the mouse. Branch is the one they would be copied to.
    public void DrawCard(Canvas canvas, Point at, string? branch)
    {
        if (_grabbed is not { } commit)
        {
            return;
        }

        var (palette, fonts, line) = (canvas.Palette, canvas.Fonts, canvas.Scaled(1));
        var card = new Rectangle(at.X, at.Y + canvas.Scaled(CardTop), canvas.Scaled(CardWidth), canvas.Scaled(RowHeight));
        if (_moved.Count > 1)
        {
            Box(card with { X = card.X + canvas.Scaled(7), Y = card.Y + canvas.Scaled(5) });
        }

        Box(card);
        var isEmpty = commit.Summary.Length == 0;
        var inner = Rectangle.Inflate(card, -canvas.Scaled(Padding), 0);
        fonts.Bold.Draw(canvas.Dc, isEmpty ? "Empty commit message" : commit.Summary, inner with { Y = card.Y + canvas.Scaled(5), Height = canvas.Scaled(18) }, isEmpty ? palette.SecondaryText : palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var people = PeopleIn(canvas, card);
        Avatars.DrawStack(canvas, commit.People, people, textOnly: false);
        Avatars.DrawStack(canvas, commit.People, people, textOnly: true);
        fonts.Small.Draw(canvas.Dc, LineOf(commit), Rectangle.FromLTRB(people.X + canvas.Scaled(Avatars.WidthOf(commit.People.Count)), people.Y, inner.Right, people.Y + canvas.Scaled(Avatars.Side)), palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        var count = new Rectangle(card.X + canvas.Scaled(20), card.Y - canvas.Scaled(22), canvas.Scaled(CountSide), canvas.Scaled(CountSide));
        canvas.RoundBox(count, CountSide / 2f, CountColor, CountColor);
        fonts.SmallBold.Draw(canvas.Dc, $"{_moved.Count}", count, Palette.White, DRAW_TEXT_FORMAT.DT_CENTER);
        if ((branch ?? DragHint) is not { } hint)
        {
            return;
        }

        const string Before = "Copy to ";
        var before = branch == null ? 0 : canvas.Scaled(Icons.Side) + fonts.Text.Measure(Before);
        var side = canvas.Scaled(5);
        var box = new Rectangle(card.X, card.Bottom + canvas.Scaled(9), before + fonts.Text.Measure(hint) + 1 + (2 * side), canvas.Scaled(26));
        Box(box);
        if (branch != null)
        {
            canvas.Icon(Icons.Plus, box with { X = box.X + side, Width = canvas.Scaled(Icons.Side) }, palette.Link);
            fonts.Text.Draw(canvas.Dc, Before, Rectangle.FromLTRB(box.X + side + canvas.Scaled(Icons.Side), box.Top, box.Right, box.Bottom), palette.Link, DRAW_TEXT_FORMAT.DT_LEFT);
        }

        fonts.Text.Draw(canvas.Dc, hint, Rectangle.FromLTRB(box.X + side + before, box.Top, box.Right, box.Bottom), palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);

        void Box(Rectangle bounds)
        {
            canvas.Fill(bounds, palette.Line);
            canvas.Fill(Rectangle.Inflate(bounds, -line, -line), palette.Background);
        }
    }
}