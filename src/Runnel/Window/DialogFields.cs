using Runnel.Diff;
using Runnel.Git;
using Runnel.Native;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// One row of a dialog.
internal abstract class DialogField : IDisposable
{
    protected const int LineHeight = 18;
    protected const int BoxHeight = 25;
    protected const int TickSide = Canvas.TickSide;
    protected const int HeadingHeight = 28;

    // Above a part of a page.
    protected static void DrawHeading(Canvas canvas, string text, Rectangle bounds) =>
        canvas.Fonts.Heading.Draw(canvas.Dc, text, bounds with { Height = canvas.Scaled(LineHeight) }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);

    public virtual bool CanFocus => true;

    public virtual InlineEdit? Edit => null;

    // Before it is drawn for the first time. Keys typed into an edit box go to the dialog first.
    public virtual void Attach(PopupHost host, Func<int, bool> key)
    {
    }

    public abstract int Height(Canvas canvas, int width);

    public abstract void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus);

    public virtual bool Key(int key) => false;

    // Else it is the answer of the dialog.
    public virtual bool TakesEnter => false;

    // To another place in this field, or false to leave it.
    public virtual bool MoveInside(bool isBack) => false;

    public virtual void Scroll(int pixels)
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

// Words between the other fields, which may follow what is typed there. Or paths, one on each line.
internal sealed class TextLines(Func<string> text, bool isPath = false, bool isWarning = false, bool isQuiet = false) : DialogField
{
    private const int WarningSide = 16;
    private const int WarningWidth = 21;

    public TextLines(string text, bool isPath = false, bool isWarning = false, bool isQuiet = false) : this(() => text, isPath, isWarning, isQuiet)
    {
    }

    // Small and quiet, below the field it belongs to; red when that can't be used.
    public bool IsRemark { get; init; }

    public bool IsProblem { get; init; }

    public override bool CanFocus => false;

    public override int Height(Canvas canvas, int width)
    {
        if (text().Length > 0 && (IsRemark || IsProblem))
        {
            return Math.Max(canvas.Scaled(WarningSide), RichText.HeightOf(canvas, text(), width - (IsProblem ? canvas.Scaled(WarningWidth) : 0), isSmall: true));
        }

        if (text().Length == 0)
        {
            return 0;
        }

        if (isPath)
        {
            return canvas.Fonts.Path.HeightOf(text(), width);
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

        if (IsRemark || IsProblem)
        {
            if (IsProblem)
            {
                canvas.Icon(Icons.Stop, new Rectangle(bounds.X, bounds.Y, canvas.Scaled(WarningSide), canvas.Scaled(WarningSide)), canvas.Palette.Error, 14);
                bounds = Rectangle.FromLTRB(bounds.X + canvas.Scaled(WarningWidth), bounds.Top, bounds.Right, bounds.Bottom);
            }

            var color = IsProblem ? canvas.Palette.Error : canvas.Palette.SecondaryText;
            RichText.Draw(canvas, text(), bounds, new RichStyle(color, color, IsSmall: true));
            return;
        }

        if (isPath)
        {
            DrawPaths(canvas, bounds);
            return;
        }

        if (isWarning)
        {
            canvas.Icon(Icons.Warning, bounds with { Width = canvas.Scaled(WarningSide) }, canvas.Palette.Modified, WarningSide);
            var indent = canvas.Scaled(WarningWidth);
            var height = canvas.Fonts.Text.HeightOf(text(), bounds.Width - indent);
            bounds = new Rectangle(bounds.X + indent, bounds.Y + ((bounds.Height - height) / 2), bounds.Width - indent, height);
        }

        canvas.Fonts.Text.DrawLines(canvas.Dc, text(), bounds, isQuiet ? canvas.Palette.SecondaryText : canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    // The folder stays behind the name.
    private void DrawPaths(Canvas canvas, Rectangle bounds)
    {
        var font = canvas.Fonts.Path;
        foreach (var path in text().Split('\n'))
        {
            var row = bounds with { Height = font.HeightOf(path, bounds.Width) };
            var folder = font.Measure(path) <= bounds.Width ? path[..(path.LastIndexOf('\\') + 1)] : string.Empty;
            var indent = folder.Length == 0 ? 0 : font.Measure(folder);
            font.DrawLines(canvas.Dc, folder, row, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
            font.DrawLines(canvas.Dc, path[folder.Length..], Rectangle.FromLTRB(row.Left + indent, row.Top, row.Right, row.Bottom), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            bounds.Y += row.Height;
        }
    }
}

internal sealed class HeadingField(string text) : DialogField
{
    public override bool CanFocus => false;

    public override int Height(Canvas canvas, int width) => canvas.Scaled(LineHeight);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus) => DrawHeading(canvas, text, bounds);
}

// Browse offers a button that asks for a folder; null from it changes nothing.
internal sealed class TextField(string label, string value, string hint = "", Func<string?>? browse = null, bool isSecret = false) : DialogField
{
    // As long as something else on the page asks for it.
    public Func<bool> IsShown { get; init; } = () => true;

    public override bool CanFocus => IsShown();

    private const int BrowseWidth = 70;

    private InlineEdit? _edit;
    private PopupHost? _host;
    private bool _isOnButton;

    public override InlineEdit? Edit => _edit;

    public string Value
    {
        get => _edit?.Text ?? value;
        set => _edit!.Text = value;
    }

    public override void Attach(PopupHost host, Func<int, bool> key) => (_host, _edit) = (host, new InlineEdit(host.Window, hint, key, isSecret: isSecret) { Text = value });

    public override int Height(Canvas canvas, int width) => IsShown() ? canvas.Scaled(LineHeight + 3 + BoxHeight) : 0;

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        if (!IsShown())
        {
            _edit!.Hide();
            return;
        }

        _edit!.ShowAgain();
        canvas.Fonts.Text.Draw(canvas.Dc, label, bounds with { Height = canvas.Scaled(LineHeight) }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var box = Rectangle.FromLTRB(bounds.Left, bounds.Bottom - canvas.Scaled(BoxHeight), bounds.Right, bounds.Bottom);
        if (browse != null)
        {
            var button = Rectangle.FromLTRB(box.Right - canvas.Scaled(BrowseWidth), box.Top, box.Right, box.Bottom);
            _isOnButton &= hasFocus;
            if (_isOnButton)
            {
                canvas.FocusRing(button);
            }

            canvas.Button(button, "Choose…", canvas.Palette.Secondary, Browse);
            box.Width -= button.Width + canvas.Scaled(10);
        }

        canvas.Field(box, hasFocus && !_isOnButton);
        _ = canvas.Area(box, () =>
        {
            _isOnButton = false;
            focus();
        });
        _edit!.Place(Rectangle.Inflate(box, -canvas.Scaled(5), 0), canvas.Fonts.Text);
    }

    public override bool TakesEnter => _isOnButton;

    public override bool MoveInside(bool isBack)
    {
        var wasOnButton = _isOnButton;
        _isOnButton = browse != null && !isBack && !wasOnButton;
        if (_isOnButton)
        {
            // Else what is typed would replace the path.
            _ = PInvoke.SetFocus(_host!.Window);
        }
        else if (isBack && wasOnButton)
        {
            _edit!.Focus();
        }

        return _isOnButton || (isBack && wasOnButton);
    }

    public override bool Key(int key)
    {
        if (!_isOnButton || key is not (Keyboard.Enter or Keyboard.Space))
        {
            return false;
        }

        Browse();
        return true;
    }

    private void Browse() => Value = browse!() ?? Value;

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

    // Not what the dialog asks for, so the keyboard is not there at first.
    public bool IsAside { get; init; }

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

    public void Choose(int choice) => Chosen = choice;

    public override int Height(Canvas canvas, int width) => canvas.Scaled(HeadingHeight + (choices.Count * (LineHeight + 5)) - 5);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        DrawHeading(canvas, label, bounds);
        for (var i = 0; i < choices.Count; i++)
        {
            var choice = i;
            var row = bounds with { Y = bounds.Y + canvas.Scaled(HeadingHeight + (i * (LineHeight + 5))), Height = canvas.Scaled(LineHeight) };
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

    public override void Scroll(int pixels) => _rows.ScrollTo(_rows.Y + pixels);

    private void Toggle()
    {
        if (!_off.Remove(_items[_selected]))
        {
            _ = _off.Add(_items[_selected]);
        }
    }
}

// What a program has said, line by line.
internal sealed class OutputField(string text, Action<string> copy, Action<Point, IReadOnlyList<MenuItem?>> open) : DialogField
{
    private const int MaxRows = 14;
    private const int RowHeight = 16;
    private const int Padding = 6;
    private const int ScrollBarWidth = 14;

    private readonly RowList _rows = new();
    private readonly string _text = WithoutColors(text).ReplaceLineEndings("\n");
    private List<string> _lines = [];
    private int _width;

    // For tests: the rows as they are shown.
    public IReadOnlyList<string> Lines => _lines;

    public override int Height(Canvas canvas, int width)
    {
        if (_width != width)
        {
            _width = width;
            Wrap(new CodeText(canvas.Fonts.Code.Measure("0"), canvas.Fonts.Code.Measure), width - (2 * canvas.Scaled(Padding)) - canvas.Scaled(ScrollBarWidth));
        }

        return (Math.Min(MaxRows, _lines.Count) * canvas.Scaled(RowHeight)) + (2 * canvas.Scaled(Padding));
    }

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        _ = canvas.Area(new HotArea(bounds, _ =>
        {
            focus();
            return null;
        }, at => open(at, [new("Copy", "Ctrl+C", Copy)])));
        canvas.RoundBox(bounds, 6, canvas.Palette.Field, hasFocus ? Palette.Accent : canvas.Palette.FieldBorder);
        var inner = Rectangle.Inflate(bounds, -canvas.Scaled(Padding), -canvas.Scaled(Padding));
        var height = canvas.Scaled(RowHeight);
        _rows.Layout(_lines.Count, height, inner.Height);
        var first = (int)Math.Ceiling(_rows.Y / height);
        for (var i = first; i < Math.Min(_lines.Count, first + (inner.Height / height)); i++)
        {
            canvas.Fonts.Code.DrawCode(canvas.Dc, _lines[i], new Rectangle(inner.X, inner.Y + ((i - first) * height), inner.Width, height), canvas.Palette.Text);
        }

        canvas.ScrollBar(_rows, inner, focus);
        // Also without the mouse over it: nothing else says that there is more.
        canvas.ScrollThumb(_rows, inner);
    }

    public override bool Key(int key)
    {
        if (key == 'C' && Keyboard.IsDown(Keyboard.Control))
        {
            Copy();
            return true;
        }

        double? to = key switch
        {
            Keyboard.Up => _rows.Y - _rows.RowHeight,
            Keyboard.Down => _rows.Y + _rows.RowHeight,
            Keyboard.PageUp => _rows.Y - _rows.View,
            Keyboard.PageDown => _rows.Y + _rows.View,
            Keyboard.Home => 0,
            Keyboard.End => double.MaxValue,
            _ => null,
        };
        if (to is { } y)
        {
            _rows.ScrollTo(y);
        }

        return to != null;
    }

    public override void Scroll(int pixels) => _rows.ScrollTo(_rows.Y + pixels);

    // As it was said, not as it is broken here.
    private void Copy() => copy(_text.ReplaceLineEndings("\r\n"));

    // At the last blank that fits, or within a word that is longer than a row, such as a path.
    private void Wrap(CodeText measure, int width)
    {
        _lines = [];
        foreach (var line in _text.Split('\n'))
        {
            var start = 0;
            do
            {
                var end = measure.End(line, start, width);
                var blank = end < line.Length ? line.LastIndexOf(' ', end, end - start) : -1;
                end = blank > start ? blank + 1 : end;
                _lines.Add(line[start..end]);
                start = end;
            }
            while (start < line.Length);
        }
    }

    // Many programs colour their output for a console: an escape, a bracket, numbers and one letter. A regular expression would make the program a quarter larger.
    private static string WithoutColors(string text) =>
        string.Concat(text.Split("\u001b[").Select((part, i) => i == 0 ? part : part[Math.Min(part.Length, part.AsSpan().IndexOfAnyInRange('@', '~') + 1)..]));
}

// Sentences with names that stand out, see RichText.
internal sealed class RichLines(Func<string> text, bool isCentered = false, int minLines = 0) : DialogField
{
    public RichLines(string text) : this(() => text)
    {
    }

    // Small and quiet, below what it belongs to.
    public bool IsRemark { get; init; }

    public override bool CanFocus => false;

    public override int Height(Canvas canvas, int width) => Math.Max(canvas.Scaled(minLines * LineHeight), text().Length == 0 ? 0 : RichText.HeightOf(canvas, text(), width, IsRemark));

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus) =>
        RichText.Draw(canvas, text(), bounds, new RichStyle(isCentered || IsRemark ? canvas.Palette.SecondaryText : canvas.Palette.Text, canvas.Palette.Text, IsRemark, isCentered));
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
                canvas.RoundBox(Rectangle.Inflate(row, -line, -line), 5, palette.Hover, palette.Hover);
            }

            canvas.Radio(new Point(row.X + canvas.Scaled(16), row.Y + canvas.Scaled(Padding + 4)), i == Chosen, hasFocus && i == Chosen);
            var text = Rectangle.FromLTRB(row.Left + canvas.Scaled(TextLeft), row.Top + canvas.Scaled(Padding), row.Right - canvas.Scaled(Padding), row.Top + canvas.Scaled(Padding + LineHeight));
            canvas.Fonts.Bold.Draw(canvas.Dc, options[i].Title, text, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            canvas.Fonts.Text.DrawLines(canvas.Dc, options[i].Text, Rectangle.FromLTRB(text.Left, text.Bottom, text.Right, row.Bottom), i == Chosen || isOver ? palette.Text : palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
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