using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Branches;

// New gets what is typed in the filter. Merge is null while nothing can be merged. IsForDrop is for commits that are dragged onto a branch.
internal sealed record BranchActions(Action<Branch> Open, Action<string> New, Action? Merge, Action<Branch, Point> ShowMenu, bool IsForDrop = false);

// The list below the second button of the toolbar.
internal sealed class BranchPopup : ListPopup
{
    private const int Width = 365;
    private const int Padding = 10;
    private const int FieldHeight = 25;
    private const int NewWidth = 104;
    private const int FooterHeight = 46;
    private const int LineHeight = 30;

    private readonly PopupHost _host;
    private readonly BranchActions _actions;
    private readonly string? _current;
    private readonly int _left;

    private bool _isOverNew;

    // Left is where the button begins, at 96 dpi.
    public BranchPopup(PopupHost host, BranchList branches, string? current, bool isByName, BranchActions actions, Func<int, bool> shortcut, int left) : base(host)
    {
        (_host, _actions, _current, _left) = (host, actions, current, left);
        Picker = new BranchPicker(host, branches, current, isByName, new PickerActions(actions.Open, host.Redraw, actions.ShowMenu), key => Key(key) || shortcut(key)) { IsForDrop = actions.IsForDrop };
        if (!IsForDrop)
        {
            Picker.Filter.Focus();
        }
    }

    public BranchPicker Picker { get; }

    // Commits are dragged onto one of the branches.
    public bool IsForDrop => Picker.IsForDrop;

    // Where they would go, in words.
    public string? Target => _isOverNew ? "a new branch" : Picker.Over?.Name;

    public override bool IsInToolbar => true;

    public override InlineEdit Edit => Picker.Filter;

    public override void TextChanged()
    {
        ReturnToFilter();
        Picker.TextChanged();
    }

    public override void Draw(Canvas canvas, Rectangle window)
    {
        Begin(canvas);
        var top = Toolbar.Bottom(canvas);
        var area = new Rectangle(Math.Max(0, Math.Min(canvas.Scaled(_left), window.Right - canvas.Scaled(Width))), top, canvas.Scaled(Width), window.Bottom - top);
        canvas.Dim(Rectangle.FromLTRB(0, top, window.Right, window.Bottom));
        _ = canvas.Area(Rectangle.FromLTRB(0, top, window.Right, window.Bottom), _host.Close);
        _ = canvas.Area(new HotArea(area));
        canvas.Fill(area, canvas.Palette.Background);
        var padding = canvas.Scaled(Padding);
        var create = new Rectangle(area.Right - padding - canvas.Scaled(NewWidth), area.Top + padding, canvas.Scaled(NewWidth), canvas.Scaled(FieldHeight));
        if (IsForDrop)
        {
            create = DrawNew(canvas, area);
        }
        else
        {
            AddStop(canvas, create, () => _actions.New(Edit.Text));
            canvas.Button(create, "New branch", canvas.Palette.Secondary, () => _actions.New(Edit.Text), Icons.Plus, isIconFirst: true);
            Picker.DrawFilter(canvas, Rectangle.FromLTRB(area.Left + padding, create.Top, create.Left - padding, create.Bottom), IsInFilter);
        }

        var rows = Rectangle.FromLTRB(area.Left, create.Bottom + (IsForDrop ? 0 : padding), area.Right, area.Bottom - canvas.Scaled(FooterHeight));
        if (Picker.Rows.Count == 0)
        {
            DrawNothing(canvas, rows);
        }
        else
        {
            Picker.DrawRows(canvas, rows, Padding);
        }

        canvas.Fill(new Rectangle(area.X, rows.Bottom, area.Width, canvas.Scaled(1)), canvas.Palette.Line);
        var merge = new Rectangle(area.X + padding, rows.Bottom + canvas.Scaled(11), area.Width - (2 * padding), canvas.Scaled(FieldHeight));
        if (_actions.Merge is { } ask)
        {
            AddStop(canvas, merge, ask);
        }

        canvas.Button(merge, _current == null ? "Choose a branch to merge" : "Choose a branch to merge into ", canvas.Palette.Secondary, () => _actions.Merge?.Invoke(), Icons.Merge, isEnabled: _actions.Merge != null, isIconFirst: true, boldEnd: _current);
    }

    public override bool Key(int key)
    {
        if (key == Keyboard.Escape)
        {
            _host.Close();
            return true;
        }

        if (StopKey(key))
        {
            return true;
        }

        if (key == Keyboard.Enter && Picker.Rows.Count == 0)
        {
            _actions.New(Edit.Text);
            return true;
        }

        return Picker.Key(key);
    }

    public override RowList? Scrolled => Picker.List;

    public override void Scroll(int pixels)
    {
        Picker.Scroll(pixels);
        _host.Redraw();
    }

    protected override void Dispose(bool disposing)
    {
        Picker.Dispose();
        base.Dispose(disposing);
    }

    private Rectangle DrawNew(Canvas canvas, Rectangle area)
    {
        var row = area with { Y = area.Y + canvas.Scaled(5), Height = canvas.Scaled(LineHeight) };
        _isOverNew = canvas.Released(row, () => _actions.New(string.Empty));
        if (_isOverNew)
        {
            canvas.Fill(row, Palette.Accent);
        }

        var color = _isOverNew ? Palette.White : canvas.Palette.Text;
        var icon = row with { X = row.X + canvas.Scaled(Padding), Width = canvas.Scaled(Icons.Side) };
        canvas.Icon(Icons.Plus, icon, color);
        canvas.Fonts.Text.Draw(canvas.Dc, "New branch", Rectangle.FromLTRB(icon.Right + canvas.Scaled(5), row.Top, row.Right, row.Bottom), color, DRAW_TEXT_FORMAT.DT_LEFT);
        return row;
    }

    private void DrawNothing(Canvas canvas, Rectangle area)
    {
        var line = area with { Y = area.Y + canvas.Scaled(LineHeight), Height = canvas.Scaled(LineHeight) };
        canvas.Fonts.Bold.Draw(canvas.Dc, Edit.Text.Length == 0 ? "No branches yet" : "Sorry, I can't find that branch", line, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
        line.Y += line.Height;
        canvas.Fonts.Text.Draw(canvas.Dc, "Do you want to create a new branch instead?", line, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
        var width = canvas.Scaled(140);
        canvas.Button(new Rectangle(area.X + ((area.Width - width) / 2), line.Bottom + canvas.Scaled(Padding), width, canvas.Scaled(FieldHeight)), "Create new branch", canvas.Palette.Primary, () => _actions.New(Edit.Text));
    }
}