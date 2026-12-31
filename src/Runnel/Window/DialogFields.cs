using Runnel.Diff;
using Runnel.Git;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// One row of a dialog.
internal abstract class DialogField : IDisposable
{
    protected const int LineHeight = 18;
    protected const int BoxHeight = 25;
    protected const int TickSide = Canvas.TickSide;

    public virtual bool CanFocus => true;

    public virtual InlineEdit? Edit => null;

    // Before it is drawn for the first time. Keys typed into an edit box go to the dialog first.
    public virtual void Attach(PopupHost host, Func<int, bool> key)
    {
    }

    public abstract int Height(Canvas canvas, int width);

    public abstract void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus);

    public virtual bool Key(int key) => false;

    public virtual void Scroll(int rows)
    {
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
    }
}

// Words between the other fields, which may follow what is typed there. A path stands in the code font on its own background.
internal sealed class TextLines(Func<string> text, bool isPath = false, bool isWarning = false, bool isQuiet = false) : DialogField
{
    private const int WarningSide = 16;
    private const int WarningWidth = 21;

    public TextLines(string text, bool isPath = false, bool isWarning = false, bool isQuiet = false) : this(() => text, isPath, isWarning, isQuiet)
    {
    }

    public override bool CanFocus => false;

    public override int Height(Canvas canvas, int width)
    {
        if (text().Length == 0)
        {
            return 0;
        }

        if (isPath)
        {
            return canvas.Fonts.Code.HeightOf(text(), width - canvas.Scaled(6)) + canvas.Scaled(6);
        }

        return isWarning
            ? Math.Max(canvas.Scaled(WarningSide), canvas.Fonts.Text.HeightOf(text(), width - canvas.Scaled(WarningWidth)))
            : canvas.Fonts.Text.HeightOf(text(), width);
    }

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        if (text().Length == 0)
        {
            return;
        }

        if (isPath)
        {
            canvas.RoundBox(bounds, 6, canvas.Palette.PathBackground, canvas.Palette.PathBackground);
            bounds.Inflate(-canvas.Scaled(3), -canvas.Scaled(3));
        }

        if (isWarning)
        {
            canvas.Icon(Icons.Warning, bounds with { Width = canvas.Scaled(WarningSide) }, canvas.Palette.Modified, WarningSide);
            var indent = canvas.Scaled(WarningWidth);
            var height = canvas.Fonts.Text.HeightOf(text(), bounds.Width - indent);
            bounds = new Rectangle(bounds.X + indent, bounds.Y + ((bounds.Height - height) / 2), bounds.Width - indent, height);
        }

        (isPath ? canvas.Fonts.Code : canvas.Fonts.Text).DrawLines(canvas.Dc, text(), bounds, isQuiet ? canvas.Palette.SecondaryText : canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }
}

// Browse offers a button that asks for a folder; null from it changes nothing.
internal sealed class TextField(string label, string value, string hint = "", Func<string?>? browse = null, bool isSecret = false) : DialogField
{
    private const int BrowseWidth = 70;

    private InlineEdit? _edit;

    public override InlineEdit? Edit => _edit;

    public string Value
    {
        get => _edit?.Text ?? value;
        set => _edit!.Text = value;
    }

    public override void Attach(PopupHost host, Func<int, bool> key) => _edit = new InlineEdit(host.Window, hint, key, isSecret: isSecret) { Text = value };

    public override int Height(Canvas canvas, int width) => canvas.Scaled(LineHeight + 3 + BoxHeight);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        canvas.Fonts.Text.Draw(canvas.Dc, label, bounds with { Height = canvas.Scaled(LineHeight) }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var box = Rectangle.FromLTRB(bounds.Left, bounds.Bottom - canvas.Scaled(BoxHeight), bounds.Right, bounds.Bottom);
        if (browse != null)
        {
            var button = Rectangle.FromLTRB(box.Right - canvas.Scaled(BrowseWidth), box.Top, box.Right, box.Bottom);
            canvas.Button(button, "Choose…", canvas.Palette.Secondary, () => Value = browse() ?? Value);
            box.Width -= button.Width + canvas.Scaled(10);
        }

        canvas.Field(box, hasFocus);
        _ = canvas.Area(box, focus);
        _edit!.Place(Rectangle.Inflate(box, -canvas.Scaled(5), 0), canvas.Fonts.Text);
    }

    protected override void Dispose(bool disposing)
    {
        _edit?.Dispose();
        base.Dispose(disposing);
    }
}

// Several lines, where Enter begins a new one.
internal sealed class TextArea(string label, string value) : DialogField
{
    private const int AreaHeight = 140;

    private InlineEdit? _edit;

    public override InlineEdit? Edit => _edit;

    public string Value
    {
        get => _edit?.Text ?? value;
        set => _edit!.Text = value;
    }

    public override void Attach(PopupHost host, Func<int, bool> key) =>
        _edit = new InlineEdit(host.Window, string.Empty, k => (k != Keyboard.Enter || Keyboard.IsDown(Keyboard.Control)) && key(k), isMultiLine: true) { Text = value };

    public override int Height(Canvas canvas, int width) => canvas.Scaled(LineHeight + 3 + AreaHeight);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        canvas.Fonts.Text.Draw(canvas.Dc, label, bounds with { Height = canvas.Scaled(LineHeight) }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var box = Rectangle.FromLTRB(bounds.Left, bounds.Bottom - canvas.Scaled(AreaHeight), bounds.Right, bounds.Bottom);
        canvas.Field(box, hasFocus);
        _ = canvas.Area(box, focus);
        _edit!.Place(Rectangle.Inflate(box, -canvas.Scaled(5), -canvas.Scaled(5)), canvas.Fonts.Text);
    }

    protected override void Dispose(bool disposing)
    {
        _edit?.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class TickField(string label, bool isOn = false) : DialogField
{
    public bool IsOn { get; private set; } = isOn;

    public override int Height(Canvas canvas, int width) => canvas.Scaled(LineHeight);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        _ = canvas.Area(bounds, () =>
        {
            focus();
            IsOn = !IsOn;
        });
        canvas.Tick(bounds, label, IsOn ? TickState.On : TickState.Off, hasFocus);
    }

    public override bool Key(int key)
    {
        IsOn ^= key == Keyboard.Space;
        return key == Keyboard.Space;
    }
}

// One of several.
internal sealed class ChoiceField(string label, IReadOnlyList<string> choices, int chosen) : DialogField
{
    public int Chosen { get; private set; } = chosen;

    public override int Height(Canvas canvas, int width) => canvas.Scaled(LineHeight + 5 + (choices.Count * (LineHeight + 5)));

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        canvas.Fonts.Bold.Draw(canvas.Dc, label, bounds with { Height = canvas.Scaled(LineHeight) }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        for (var i = 0; i < choices.Count; i++)
        {
            var choice = i;
            var row = bounds with { Y = bounds.Y + canvas.Scaled((i + 1) * (LineHeight + 5)), Height = canvas.Scaled(LineHeight) };
            _ = canvas.Area(row, () =>
            {
                focus();
                Chosen = choice;
            });
            var dot = canvas.Radio(new Point(row.X, row.Y + ((row.Height - canvas.Scaled(TickSide)) / 2)), i == Chosen, hasFocus && i == Chosen);
            canvas.Fonts.Text.Draw(canvas.Dc, choices[i], row with { X = dot.Right + canvas.Scaled(5) }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        }
    }

    public override bool Key(int key)
    {
        Chosen = key switch
        {
            Keyboard.Up => Math.Max(0, Chosen - 1),
            Keyboard.Down => Math.Min(choices.Count - 1, Chosen + 1),
            _ => Chosen,
        };
        return key is Keyboard.Up or Keyboard.Down;
    }
}

// Any number of many, all of them at first. The empty text is shown while there are none.
internal sealed class TickList(string emptyText) : DialogField
{
    private const int MaxRows = 12;
    private const int RowHeight = 24;

    private readonly HashSet<string> _off = [];
    private readonly RowList _rows = new();
    private IReadOnlyList<string> _items = [];
    private string _empty = emptyText;
    private int _selected;

    public IReadOnlyList<string> Chosen => [.. _items.Where(i => !_off.Contains(i))];

    public void Show(IReadOnlyList<string> items, string empty) => (_items, _empty) = (items, empty);

    public override int Height(Canvas canvas, int width) => canvas.Scaled(MaxRows * RowHeight);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        canvas.RoundBox(bounds, 6, canvas.Palette.Field, hasFocus ? Palette.Accent : canvas.Palette.FieldBorder);
        var inner = Rectangle.Inflate(bounds, -canvas.Scaled(6), -canvas.Scaled(6));
        if (_items.Count == 0)
        {
            canvas.Fonts.Text.Draw(canvas.Dc, _empty, inner, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_CENTER);
            return;
        }

        // Whole rows only, so nothing has to be cut off.
        var height = canvas.Scaled(RowHeight);
        inner.Height -= inner.Height % height;
        _rows.Layout(_items.Count, height, inner.Height);
        var first = (int)Math.Ceiling(_rows.Y / height);
        for (var i = first; i < Math.Min(_items.Count, first + (inner.Height / height)); i++)
        {
            var index = i;
            var row = new Rectangle(inner.X, inner.Y + ((i - first) * height), inner.Width - canvas.Scaled(10), height);
            _ = canvas.Area(row, () =>
            {
                focus();
                _selected = index;
                Toggle();
            });
            canvas.Tick(row, _items[i], _off.Contains(_items[i]) ? TickState.Off : TickState.On, hasFocus && i == _selected);
        }

        canvas.ScrollBar(_rows, inner, focus);
    }

    public override bool Key(int key)
    {
        if (key is Keyboard.Up or Keyboard.Down && _items.Count > 0)
        {
            _selected = Math.Clamp(_selected + (key == Keyboard.Down ? 1 : -1), 0, _items.Count - 1);
            _rows.Reveal(_selected);
        }
        else if (key == Keyboard.Space && _items.Count > 0)
        {
            Toggle();
        }
        else
        {
            return false;
        }

        return true;
    }

    public override void Scroll(int rows) => _rows.ScrollTo(_rows.Y + (rows * _rows.RowHeight));

    private void Toggle()
    {
        if (!_off.Remove(_items[_selected]))
        {
            _ = _off.Add(_items[_selected]);
        }
    }
}

// What a program has said, line by line.
internal sealed class OutputField(string text) : DialogField
{
    private const int MaxRows = 14;
    private const int RowHeight = 16;
    private const int Padding = 6;

    private readonly RowList _rows = new();
    private readonly string[] _lines = WithoutColors(text).ReplaceLineEndings("\n").Split('\n');

    public override int Height(Canvas canvas, int width) => (Math.Min(MaxRows, _lines.Length) * canvas.Scaled(RowHeight)) + (2 * canvas.Scaled(Padding));

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        _ = canvas.Area(bounds, focus);
        canvas.RoundBox(bounds, 6, canvas.Palette.Field, hasFocus ? Palette.Accent : canvas.Palette.FieldBorder);
        var inner = Rectangle.Inflate(bounds, -canvas.Scaled(Padding), -canvas.Scaled(Padding));
        var height = canvas.Scaled(RowHeight);
        _rows.Layout(_lines.Length, height, inner.Height);
        var first = (int)Math.Ceiling(_rows.Y / height);
        for (var i = first; i < Math.Min(_lines.Length, first + (inner.Height / height)); i++)
        {
            canvas.Fonts.Code.DrawCode(canvas.Dc, _lines[i], new Rectangle(inner.X, inner.Y + ((i - first) * height), inner.Width, height), canvas.Palette.Text);
        }

        canvas.ScrollBar(_rows, inner, focus);
    }

    public override bool Key(int key)
    {
        if (key is not (Keyboard.Up or Keyboard.Down))
        {
            return false;
        }

        Scroll(key == Keyboard.Down ? 1 : -1);
        return true;
    }

    public override void Scroll(int rows) => _rows.ScrollTo(_rows.Y + (rows * _rows.RowHeight));

    // Many programs colour their output for a console: an escape, a bracket, numbers and one letter. A regular expression would make the program a quarter larger.
    private static string WithoutColors(string text) =>
        string.Concat(text.Split("\u001b[").Select((part, i) => i == 0 ? part : part[Math.Min(part.Length, part.AsSpan().IndexOfAnyInRange('@', '~') + 1)..]));
}

// Sentences with names in bold, see RichText.
internal sealed class RichLines(Func<string> text, bool isCentered = false, int minLines = 0) : DialogField
{
    public RichLines(string text) : this(() => text)
    {
    }

    public override bool CanFocus => false;

    public override int Height(Canvas canvas, int width) => Math.Max(canvas.Scaled(minLines * LineHeight), text().Length == 0 ? 0 : RichText.HeightOf(canvas, text(), width));

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus) =>
        RichText.Draw(canvas, text(), bounds, isCentered ? canvas.Palette.SecondaryText : canvas.Palette.Text, canvas.Palette.Text, isCentered);
}

// One of several that need a sentence each.
internal sealed class OptionField(string label, IReadOnlyList<(string Title, string Text)> options, int chosen = 0) : DialogField
{
    private const int Padding = 11;
    private const int TextLeft = 39;

    public int Chosen { get; private set; } = chosen;

    public override int Height(Canvas canvas, int width) => (label.Length == 0 ? 0 : canvas.Fonts.Text.HeightOf(label, width) + canvas.Scaled(8)) + options.Sum(o => HeightOf(canvas, o.Text, width));

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        var palette = canvas.Palette;
        var box = bounds;
        if (label.Length > 0)
        {
            var height = canvas.Fonts.Text.HeightOf(label, bounds.Width);
            canvas.Fonts.Text.DrawLines(canvas.Dc, label, bounds with { Height = height }, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            box = Rectangle.FromLTRB(bounds.Left, bounds.Top + height + canvas.Scaled(8), bounds.Right, bounds.Bottom);
        }

        canvas.RoundBox(box, 6, palette.Background, hasFocus ? Palette.Accent : palette.Line);
        var line = canvas.Scaled(1);
        var row = box;
        for (var i = 0; i < options.Count; i++)
        {
            var option = i;
            row.Height = HeightOf(canvas, options[i].Text, box.Width);
            var isOver = canvas.Area(row, () =>
            {
                focus();
                Chosen = option;
            });
            if (i == Chosen || isOver)
            {
                canvas.RoundBox(Rectangle.Inflate(row, -line, -line), 5, palette.Header, palette.Header);
            }

            canvas.Radio(new Point(row.X + canvas.Scaled(16), row.Y + canvas.Scaled(Padding + 4)), i == Chosen, hasFocus && i == Chosen);
            var text = Rectangle.FromLTRB(row.Left + canvas.Scaled(TextLeft), row.Top + canvas.Scaled(Padding), row.Right - canvas.Scaled(Padding), row.Top + canvas.Scaled(Padding + LineHeight));
            canvas.Fonts.Bold.Draw(canvas.Dc, options[i].Title, text, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            canvas.Fonts.Text.DrawLines(canvas.Dc, options[i].Text, Rectangle.FromLTRB(text.Left, text.Bottom, text.Right, row.Bottom), i == Chosen ? palette.Text : palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
            row.Y = row.Bottom;
            if (i < options.Count - 1)
            {
                canvas.Fill(new Rectangle(row.X + line, row.Y - line, row.Width - (2 * line), line), palette.Line);
            }
        }
    }

    public override bool Key(int key)
    {
        Chosen = key switch
        {
            Keyboard.Up => Math.Max(0, Chosen - 1),
            Keyboard.Down => Math.Min(options.Count - 1, Chosen + 1),
            _ => Chosen,
        };
        return key is Keyboard.Up or Keyboard.Down;
    }

    private static int HeightOf(Canvas canvas, string text, int width) => canvas.Scaled((2 * Padding) + LineHeight) + canvas.Fonts.Text.HeightOf(text, width - canvas.Scaled(TextLeft + Padding));
}

// How far something is, with what is being done now below it.
internal sealed class ProgressField(Func<GitProgress> progress) : DialogField
{
    private const int BarHeight = 10;

    public override bool CanFocus => false;

    public override int Height(Canvas canvas, int width) => canvas.Scaled(BarHeight + 8 + LineHeight);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        var bar = bounds with { Height = canvas.Scaled(BarHeight) };
        canvas.Fill(bar, canvas.Palette.Header);
        canvas.Fill(bar with { Width = (int)(bar.Width * (progress().Share ?? 0)) }, canvas.Palette.Text);
        canvas.Fonts.Text.Draw(canvas.Dc, progress().Text, bounds with { Y = bar.Bottom + canvas.Scaled(8), Height = canvas.Scaled(LineHeight) }, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
    }
}