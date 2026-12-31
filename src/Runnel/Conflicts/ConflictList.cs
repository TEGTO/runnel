using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Conflicts;

// Resolved are the files for which one side was chosen; nothing is done with them before the operation goes on.
internal sealed record ConflictState(IReadOnlyList<Conflict> Files, IReadOnlyDictionary<string, Resolution> Resolved, Operation Operation)
{
    public int Open => Files.Count(f => !IsDone(f));

    public bool IsDone(Conflict file) => Resolved.ContainsKey(file.Path) || file is { IsManual: false, Marks: 0 };

    public static string UseText(char what, string? branch) => what == 'D' ? $"Do not include this file{After("on", branch)}" : $"Use the {Verb(what)} file{After("from", branch)}";

    // What is said below the name.
    public string TextFor(Conflict file)
    {
        if (Resolved.TryGetValue(file.Path, out var resolution))
        {
            return resolution switch
            {
                Resolution.Ours => Using(file.Ours, Operation.Ours),
                Resolution.Theirs => Using(file.Theirs, Operation.Theirs),
                _ => "Using the file as it is now",
            };
        }

        if (!file.IsManual)
        {
            return file.Marks switch
            {
                0 => "No conflicts remaining",
                1 => "1 conflict",
                _ => $"{file.Marks} conflicts",
            };
        }

        var without = (file.Ours, file.Theirs) switch
        {
            ('D', _) => Operation.Ours,
            (_, 'D') => Operation.Theirs,
            _ => null,
        };
        return without == null ? "Manual conflict" : $"File does not exist on {without}.";
    }

    private static string Using(char what, string? branch) => what == 'D' ? "Leaving out this file" : $"Using the {Verb(what)} file{After("from", branch)}";

    private static string Verb(char what) => what == 'A' ? "added" : "modified";

    private static string After(string word, string? branch) => branch == null ? string.Empty : $" {word} {branch}";
}

// ShowMenu opens the choices for a file. Editor is null when there is none.
internal sealed record ConflictActions(string? Editor, Action<Conflict> Open, Action<Conflict, Point> ShowMenu, Action<Conflict> Undo);

// The files with conflicts in their window. Sizes are for 96 dpi.
internal sealed class ConflictList(Func<ConflictState> state, ConflictActions actions) : DialogField
{
    private const int SummaryHeight = 41;
    private const int RowHeight = 56;
    private const int MaxRows = 5;
    private const int TextLeft = 26;
    private const int ButtonHeight = 21;
    private const int CircleSide = 22;

    // For tests: what is shown.
    public ConflictState State => state();

    private readonly RowList _rows = new();
    private Rectangle _menuAt;
    private int _selected;

    public override bool CanFocus => state().Files.Count > 0;

    public override int Height(Canvas canvas, int width) => canvas.Scaled(SummaryHeight + (Math.Min(MaxRows, state().Files.Count) * RowHeight));

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        var now = state();
        var summary = now.Open switch
        {
            0 => "All conflicts resolved",
            1 => "1 conflicted file",
            _ => $"{now.Open} conflicted files",
        };
        canvas.Fonts.Heading.Draw(canvas.Dc, summary, bounds with { Height = canvas.Scaled(CircleSide) }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var area = Rectangle.FromLTRB(bounds.Left, bounds.Top + canvas.Scaled(SummaryHeight), bounds.Right, bounds.Bottom);
        _rows.Layout(now.Files.Count, canvas.Scaled(RowHeight), area.Height);
        _selected = Math.Clamp(_selected, 0, Math.Max(0, now.Files.Count - 1));
        // Whole rows only, so nothing has to be cut off.
        var first = (int)Math.Ceiling(_rows.Y / _rows.RowHeight);
        for (var i = first; i < Math.Min(now.Files.Count, first + MaxRows); i++)
        {
            DrawFile(canvas, now, i, new Rectangle(area.X, area.Y + ((i - first) * _rows.RowHeight), area.Width - canvas.Scaled(now.Files.Count > MaxRows ? 14 : 2), _rows.RowHeight), hasFocus && i == _selected);
        }

        canvas.ScrollBar(_rows, area, focus);
    }

    // With a ring around a button, that is what it presses.
    public override bool TakesEnter => state() is var now && now.Files.ElementAtOrDefault(_selected) is { } file && (now.Resolved.ContainsKey(file.Path) || !now.IsDone(file));

    public override bool Key(int key)
    {
        var files = state().Files;
        switch (key)
        {
            case Keyboard.Up or Keyboard.Down when files.Count > 0:
                _selected = Math.Clamp(_selected + (key == Keyboard.Down ? 1 : -1), 0, files.Count - 1);
                _rows.Reveal(_selected);
                return true;
            case Keyboard.Space or Keyboard.Enter when _selected < files.Count:
                if (state().Resolved.ContainsKey(files[_selected].Path))
                {
                    actions.Undo(files[_selected]);
                }
                else if (!state().IsDone(files[_selected]))
                {
                    actions.ShowMenu(files[_selected], new Point(_menuAt.Left, _menuAt.Bottom));
                }

                return true;
            default:
                return false;
        }
    }

    public override void Scroll(int rows) => _rows.ScrollTo(_rows.Y + (rows * _rows.RowHeight));

    private void DrawFile(Canvas canvas, ConflictState now, int index, Rectangle row, bool hasFocus)
    {
        var (file, palette) = (now.Files[index], canvas.Palette);
        var isDone = now.IsDone(file);
        var line = canvas.Scaled(18);
        canvas.Icon(Icons.Code, new Rectangle(row.X, row.Y, canvas.Scaled(Icons.Side), line), palette.Text);
        var right = isDone ? DrawDone(canvas, now, file, row, hasFocus) : DrawButtons(canvas, file, row, hasFocus, index);
        var text = Rectangle.FromLTRB(row.Left + canvas.Scaled(TextLeft), row.Top, right - canvas.Scaled(10), row.Top + line);
        canvas.Fonts.Text.Draw(canvas.Dc, file.Path.Replace('/', '\\'), text, palette.Text, DRAW_TEXT_FORMAT.DT_PATH_ELLIPSIS);
        canvas.Fonts.Text.Draw(canvas.Dc, now.TextFor(file), text with { Y = text.Bottom }, isDone ? palette.New : palette.Conflicted, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    // Returns where the buttons begin.
    private int DrawButtons(Canvas canvas, Conflict file, Rectangle row, bool hasFocus, int index)
    {
        var top = row.Y + canvas.Scaled(7);
        var arrow = new Rectangle(row.Right - canvas.Scaled(ButtonHeight), top, canvas.Scaled(ButtonHeight), canvas.Scaled(ButtonHeight));
        // Nothing to see in an editor when Git left no marks.
        var text = file.IsManual ? "Resolve" : $"Open in {actions.Editor ?? "editor"}";
        var width = canvas.Fonts.Text.Measure(text) + canvas.Scaled(14);
        var main = arrow with { X = arrow.X - width - canvas.Scaled(2), Width = width };
        if (hasFocus)
        {
            canvas.FocusRing(Rectangle.Union(main, arrow));
            _menuAt = arrow;
        }

        canvas.Button(main, text, canvas.Palette.Secondary, () =>
        {
            _selected = index;
            if (file.IsManual)
            {
                actions.ShowMenu(file, new Point(main.Left, main.Bottom));
            }
            else
            {
                actions.Open(file);
            }
        }, isEnabled: file.IsManual || actions.Editor != null);
        canvas.Button(arrow, string.Empty, canvas.Palette.Secondary, () => actions.ShowMenu(file, new Point(arrow.Left, arrow.Bottom)));
        canvas.Icon(Icons.Down, arrow, canvas.Palette.Text, 14);
        return main.Left;
    }

    private int DrawDone(Canvas canvas, ConflictState now, Conflict file, Rectangle row, bool hasFocus)
    {
        var side = canvas.Scaled(CircleSide);
        var circle = new Rectangle(row.Right - side, row.Y + canvas.Scaled(7), side, side);
        canvas.RoundBox(circle, CircleSide / 2f, canvas.Palette.New, canvas.Palette.New);
        canvas.Icon(Icons.Tick, circle, canvas.Palette.Background, 14);
        if (!now.Resolved.ContainsKey(file.Path))
        {
            return circle.Left;
        }

        var undo = new Rectangle(circle.X - canvas.Scaled(5) - canvas.Scaled(46), circle.Y, canvas.Scaled(46), canvas.Scaled(ButtonHeight));
        if (hasFocus)
        {
            canvas.FocusRing(undo);
        }

        canvas.Button(undo, "Undo", canvas.Palette.Secondary, () => actions.Undo(file));
        return undo.Left;
    }
}