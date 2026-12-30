using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// Asks for input or an answer. A dangerous one has Cancel as its main button.
internal sealed class Dialog : Popup
{
    private const int HeaderHeight = 51;
    private const int Padding = 20;
    private const int Gap = 10;
    private const int ButtonWidth = 120;
    private const int ButtonHeight = 25;
    private const int FooterHeight = 66;
    private const int LinkHeight = 18;
    // Room for the ring around it.
    private const int LinkGap = 3;
    private const int WarningSide = 24;
    private const int WarningWidth = 34;
    private const float Shade = 0.4f;

    private readonly PopupHost _host;
    private readonly string _title;
    private readonly string _answer;
    private readonly int _width;
    private readonly bool _isDangerous;
    private readonly Action _submit;
    private readonly IReadOnlyList<DialogField> _fields;
    private (string Text, Action Click)? _wayOut;
    // Of the fields that can have the keyboard, then the two buttons.
    private int _focus;

    public Dialog(PopupHost host, string title, IReadOnlyList<DialogField> fields, string answer, Action submit, int width = 400, bool isDangerous = false)
    {
        (_host, _title, _fields, _answer, _submit, _width, _isDangerous) = (host, title, fields, answer, submit, width, isDangerous);
        foreach (var field in fields)
        {
            field.Attach(host, Key);
        }

        // Enter must not do something dangerous at once.
        SetFocus(isDangerous && Focusable.Count == 0 ? CancelStop : 0);
    }

    public override bool IsDialog => true;

    // For tests, like the fields.
    public string Title => _title;

    public override InlineEdit? Edit => Focused?.Edit;

    public override InlineEdit? EditOf(HWND window) => _fields.FirstOrDefault(f => f.Edit?.Handle == window)?.Edit;

    public IReadOnlyList<DialogField> Fields => _fields;

    // Said below the fields, with what else can be done about it.
    public string? Error { get; private set; }

    // Whether there is enough to give the answer.
    public Func<bool> IsReady { get; set; } = () => true;

    // After typing.
    public Action Changed { get; set; } = () => { };

    // Without it there is nothing to decide.
    public bool HasCancel { get; set; } = true;

    public PointF[][]? AnswerIcon { get; set; }

    public string CancelText { get; set; } = "Cancel";

    // For a second button that does more than closing it. Escape and the cross only close.
    public Action? Cancel { get; set; }

    // Escape and the cross go back too, instead of closing everything.
    public bool IsCancelOnly { get; set; }

    // However it was closed, also after the answer.
    public Action Closed { get; set; } = () => { };

    // Nobody types into it, so a question of Git may lie over it.
    public bool IsWaiting { get; set; }

    // At 96 dpi, for a long answer.
    public int AnswerWidth { get; set; } = ButtonWidth;

    // While something is being done the answer can't be given again.
    public bool IsBusy { get; private set; }

    private List<DialogField> Focusable => [.. _fields.Where(f => f.CanFocus)];

    private DialogField? Focused => Focusable.ElementAtOrDefault(_focus);

    private bool IsLinkFocused => _wayOut != null && _focus == Focusable.Count;

    private int AnswerStop => Focusable.Count + (_wayOut == null ? 0 : 1);

    private int CancelStop => AnswerStop + 1;

    public bool IsAnswerFocused => _focus == AnswerStop;

    private bool IsCancelFocused => _focus == CancelStop;

    public void Fail(string error, (string Text, Action Click)? wayOut = null)
    {
        (Error, IsBusy, _wayOut) = (error, false, wayOut);
        _host.Redraw();
    }

    public void Wait()
    {
        (Error, IsBusy) = (null, true);
        _host.Redraw();
    }

    public override void Draw(Canvas canvas, Rectangle window)
    {
        canvas.Dim(window, Shade);
        _ = canvas.Area(new HotArea(window));
        var padding = canvas.Scaled(Padding);
        var gap = canvas.Scaled(Gap);
        var indent = _isDangerous ? canvas.Scaled(WarningWidth) : 0;
        var inner = canvas.Scaled(_width) - (2 * padding) - indent;
        var heights = _fields.Select(f => f.Height(canvas, inner)).ToList();
        var iconWidth = canvas.Scaled(Icons.Side + 5);
        var linkHeight = _wayOut == null ? 0 : canvas.Scaled(LinkHeight + LinkGap);
        var errorHeight = Error == null ? 0 : canvas.Fonts.Small.HeightOf(Error, inner - iconWidth) + linkHeight + gap;
        var height = canvas.Scaled(HeaderHeight + FooterHeight) + (2 * padding) + heights.Sum() + (gap * (heights.Count(h => h > 0) - 1)) + errorHeight;
        var box = new Rectangle(window.X + ((window.Width - canvas.Scaled(_width)) / 2), window.Y + ((window.Height - height) / 2), canvas.Scaled(_width), height);
        canvas.RoundBox(box, 6, canvas.Palette.Background, canvas.Palette.Line);
        DrawHeader(canvas, box with { Height = canvas.Scaled(HeaderHeight) });

        var top = box.Top + canvas.Scaled(HeaderHeight) + padding;
        var left = box.X + padding + indent;
        if (_isDangerous)
        {
            canvas.Icon(Icons.Warning, new Rectangle(box.X + padding, top, canvas.Scaled(WarningSide), canvas.Scaled(WarningSide)), canvas.Palette.Modified, WarningSide);
        }

        for (var i = 0; i < _fields.Count; i++)
        {
            var field = _fields[i];
            field.Draw(canvas, new Rectangle(left, top, inner, heights[i]), field == Focused, () => FocusOn(field));
            top += heights[i] == 0 ? 0 : heights[i] + gap;
        }

        if (Error != null)
        {
            var error = new Rectangle(left + iconWidth, top, inner - iconWidth, errorHeight - gap - linkHeight);
            canvas.Icon(Icons.Stop, new Rectangle(left, top, canvas.Scaled(Icons.Side), canvas.Scaled(Icons.Side)), canvas.Palette.Error);
            canvas.Fonts.Small.DrawLines(canvas.Dc, Error, error, canvas.Palette.Error, DRAW_TEXT_FORMAT.DT_LEFT);
            if (_wayOut is { } way)
            {
                var link = new Rectangle(error.X, error.Bottom + canvas.Scaled(LinkGap), canvas.Fonts.Text.Measure(way.Text) + 1, canvas.Scaled(LinkHeight));
                if (IsLinkFocused)
                {
                    canvas.FocusRing(link);
                }

                canvas.Link(link, way.Text, way.Click);
            }
        }

        var line = canvas.Scaled(1);
        canvas.Fill(new Rectangle(box.X + line, box.Bottom - canvas.Scaled(FooterHeight), box.Width - (2 * line), line), canvas.Palette.Line);
        DrawFooter(canvas, Rectangle.FromLTRB(box.Left + padding, box.Bottom - canvas.Scaled(FooterHeight), box.Right - padding, box.Bottom));
    }

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Escape:
                Dismiss();
                return true;
            case Keyboard.Tab:
                var count = AnswerStop + (HasCancel ? 2 : 1);
                SetFocus((_focus + (Keyboard.IsDown(Keyboard.Shift) ? count - 1 : 1)) % count);
                return true;
            case Keyboard.Enter or Keyboard.Space when IsLinkFocused:
                _wayOut!.Value.Click();
                return true;
            case Keyboard.Enter or Keyboard.Space when IsCancelFocused:
                (Cancel ?? _host.Close)();
                return true;
            case Keyboard.Enter when _isDangerous && !IsAnswerFocused:
                Dismiss();
                return true;
            case Keyboard.Enter:
            case Keyboard.Space when IsAnswerFocused:
                Submit();
                return true;
            default:
                var isTaken = Focused?.Key(key) == true;
                _host.Redraw();
                return isTaken;
        }
    }

    public override void Scroll(int rows)
    {
        foreach (var field in _fields)
        {
            field.Scroll(rows);
        }

        _host.Redraw();
    }

    public override void TextChanged()
    {
        (Error, _wayOut) = (null, null);
        Changed();
        _host.Redraw();
    }

    protected override void Dispose(bool disposing)
    {
        foreach (var field in _fields)
        {
            field.Dispose();
        }

        Closed();

        base.Dispose(disposing);
    }

    private void DrawHeader(Canvas canvas, Rectangle header)
    {
        var padding = canvas.Scaled(Padding);
        canvas.Fonts.Heading.Draw(canvas.Dc, _title, Rectangle.FromLTRB(header.Left + padding, header.Top, header.Right - (2 * padding), header.Bottom), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var line = canvas.Scaled(1);
        canvas.Fill(new Rectangle(header.X + line, header.Bottom - line, header.Width - (2 * line), line), canvas.Palette.Line);
        var cross = new Rectangle(header.Right - canvas.Scaled(27), header.Top + ((header.Height - canvas.Scaled(16)) / 2), canvas.Scaled(16), canvas.Scaled(16));
        canvas.Icon(Icons.Cross, cross, canvas.Area(cross, Dismiss) ? canvas.Palette.Text : canvas.Palette.SecondaryText);
    }

    private void DrawFooter(Canvas canvas, Rectangle footer)
    {
        var (width, height) = (canvas.Scaled(ButtonWidth), canvas.Scaled(ButtonHeight));
        var cancel = new Rectangle(footer.Right - width, footer.Bottom - canvas.Scaled(Padding) - height, width, height);
        var answerWidth = canvas.Scaled(AnswerWidth);
        var answer = cancel with { X = (HasCancel ? cancel.X - canvas.Scaled(5) : cancel.Right) - answerWidth, Width = answerWidth };
        if (IsAnswerFocused || IsCancelFocused)
        {
            canvas.FocusRing(IsAnswerFocused ? answer : cancel);
        }

        var palette = canvas.Palette;
        canvas.Button(answer, IsBusy ? "Working…" : _answer, _isDangerous ? palette.Destructive : palette.Primary, Submit, AnswerIcon, IsReady() && !IsBusy, isIconFirst: true);
        if (HasCancel)
        {
            canvas.Button(cancel, CancelText, _isDangerous ? palette.Primary : palette.Secondary, Cancel ?? _host.Close);
        }
    }

    private void Dismiss() => (IsCancelOnly && Cancel != null ? Cancel : _host.Close)();

    private void Submit()
    {
        if (!IsBusy && IsReady())
        {
            _submit();
        }
    }

    private void FocusOn(DialogField field) => SetFocus(Focusable.IndexOf(field));

    private void SetFocus(int index)
    {
        _focus = index;
        if (Focused?.Edit is { } edit)
        {
            edit.Focus();
        }
        else
        {
            _ = PInvoke.SetFocus(_host.Window);
        }

        _host.Redraw();
    }
}