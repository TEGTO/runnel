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
    private const int WarningWidth = 44;
    // Of a dialog with pages, whatever is on them.
    private const int PageHeight = 488;
    private const int TabsTop = 13;
    public const float Shade = 0.4f;

    private readonly PopupHost _host;
    private readonly string _title;
    private readonly string _answer;
    private readonly int _width;
    private readonly bool _isDangerous;
    private readonly Action _submit;
    private readonly IReadOnlyList<DialogField> _all;
    // With several pages. It stands beside their fields and gets the keyboard before them.
    private readonly PageTabs? _tabs;
    private (string Text, Action Click)? _wayOut;
    // Of the fields that can have the keyboard, then the two buttons.
    private int _focus;

    public Dialog(PopupHost host, string title, IReadOnlyList<DialogField> fields, string answer, Action submit, int width = 400, bool isDangerous = false)
    {
        (_host, _title, _answer, _submit, _width, _isDangerous) = (host, title, answer, submit, width, isDangerous);
        _tabs = fields is [PageTabs tabs] ? tabs : null;
        _all = _tabs == null ? fields : [_tabs, .. _tabs.Pages.SelectMany(p => p.Fields)];
        foreach (var field in _all)
        {
            field.Attach(host, Key);
        }

        // Enter must not do something dangerous at once.
        SetFocus(isDangerous && Focusable.TrueForAll(f => f is TickField { IsAside: true }) ? CancelStop : 0);
    }

    public override bool IsDialog => true;

    // For tests, like the fields.
    public string Title => _title;

    public override InlineEdit? Edit => Focused?.Edit;

    public override InlineEdit? EditOf(HWND window) => _all.FirstOrDefault(f => f.Edit?.Handle == window)?.Edit;

    // Where it was drawn.
    public Rectangle Box { get; private set; }

    // Those that are seen.
    public IEnumerable<InlineEdit> Edits => Fields.Select(f => f.Edit).OfType<InlineEdit>().Where(e => e.IsShown);

    // Of the page that is open.
    public IReadOnlyList<DialogField> Fields => _tabs?.Fields ?? _all;

    // For tests: null with a single page.
    public PageTabs? Tabs => _tabs;

    // Said above the fields, with what else can be done about it.
    public string? Error { get; private set; }

    // Whether there is enough to give the answer.
    public Func<bool> IsReady { get; set; } = () => true;

    // After typing.
    public Action Changed { get; set; } = () => { };

    // It tells of something that went wrong.
    public bool IsProblem { get; set; }

    // Without it only what is in it says what it is about.
    public bool HasHeader { get; set; } = true;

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

    // By a click beside it, like by the cross.
    public bool ClosesOutside { get; set; } = true;

    // At 96 dpi, for a long answer.
    public int AnswerWidth { get; set; } = ButtonWidth;

    // While something is being done the answer can't be given again.
    public bool IsBusy { get; private set; }

    private List<DialogField> Focusable => [.. _tabs == null ? [] : new[] { _tabs }, .. Fields.Where(f => f.CanFocus)];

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
        _ = canvas.Area(window, () =>
        {
            if (ClosesOutside && !IsWaiting)
            {
                Dismiss();
            }
        });
        var padding = canvas.Scaled(Padding);
        var gap = canvas.Scaled(Gap);
        var indent = canvas.Scaled((_isDangerous || IsProblem ? WarningWidth : 0) + (_tabs == null ? 0 : PageTabs.Width + 1));
        var inner = canvas.Scaled(_width) - (2 * padding) - indent;
        var heights = Fields.Select(f => f.Height(canvas, inner)).ToList();
        var headerHeight = HasHeader ? canvas.Scaled(HeaderHeight) : 0;
        var iconWidth = canvas.Scaled(Icons.Side + 10);
        var linkHeight = _wayOut == null ? 0 : canvas.Scaled(LinkHeight + LinkGap);
        var errorWidth = canvas.Scaled(_width) - (2 * gap) - iconWidth;
        var errorHeight = Error == null ? 0 : canvas.Fonts.Text.HeightOf(Error, errorWidth) + linkHeight + (2 * gap);
        var height = headerHeight + canvas.Scaled(FooterHeight) + (2 * padding) + (_tabs == null ? HeightOf(heights, gap) : canvas.Scaled(PageHeight)) + errorHeight;
        var box = new Rectangle(window.X + ((window.Width - canvas.Scaled(_width)) / 2), window.Y + ((window.Height - height) / 2), canvas.Scaled(_width), height);
        Box = box;
        _ = canvas.Area(new HotArea(box));
        canvas.Panel(box);
        if (HasHeader)
        {
            DrawHeader(canvas, box with { Height = headerHeight });
        }

        if (Error != null)
        {
            DrawError(canvas, new Rectangle(box.X, box.Y + headerHeight, box.Width, errorHeight), Rectangle.FromLTRB(box.X + gap + iconWidth, box.Y + headerHeight + gap, box.Right - gap, box.Y + headerHeight + errorHeight - gap - linkHeight));
        }

        var top = box.Top + headerHeight + errorHeight + padding;
        var left = box.X + padding + indent;
        if (_isDangerous || IsProblem)
        {
            canvas.Icon(IsProblem ? Icons.Stop : Icons.Warning, new Rectangle(box.X + padding, top, canvas.Scaled(WarningSide), canvas.Scaled(WarningSide)), IsProblem ? canvas.Palette.Error : canvas.Palette.Modified, WarningSide);
        }

        if (_tabs != null)
        {
            var column = new Rectangle(box.X + padding, top - padding + canvas.Scaled(TabsTop), canvas.Scaled(PageTabs.TabWidth), 0);
            _tabs.Draw(canvas, column, _tabs == Focused, () => FocusOn(_tabs));
            canvas.Fill(Rectangle.FromLTRB(box.X + canvas.Scaled(PageTabs.Width), top - padding, box.X + canvas.Scaled(PageTabs.Width + 1), box.Bottom - canvas.Scaled(FooterHeight)), canvas.Palette.Line);
        }

        for (var i = 0; i < Fields.Count; i++)
        {
            var field = Fields[i];
            field.Draw(canvas, new Rectangle(left, top, inner, heights[i]), field == Focused, () => FocusOn(field));
            top += heights[i] == 0 ? 0 : heights[i] + gap;
        }

        var line = canvas.Scaled(1);
        canvas.Fill(new Rectangle(box.X + line, box.Bottom - canvas.Scaled(FooterHeight), box.Width - (2 * line), line), canvas.Palette.Line);
        DrawFooter(canvas, Rectangle.FromLTRB(box.Left + padding, box.Bottom - canvas.Scaled(FooterHeight), box.Right - padding, box.Bottom));
    }

    public override bool IsAlone(Rectangle place) => Box.Contains(place);

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Escape:
                Dismiss();
                return true;
            case Keyboard.Tab when Focused?.MoveInside(Keyboard.IsDown(Keyboard.Shift)) == true:
                _host.Redraw();
                return true;
            case Keyboard.Tab:
                var count = AnswerStop + (HasCancel ? 2 : 1);
                SetFocus((_focus + (Keyboard.IsDown(Keyboard.Shift) ? count - 1 : 1)) % count);
                return true;
            case Keyboard.Enter or Keyboard.Space when IsLinkFocused:
                _wayOut!.Value.Click();
                return true;
            case Keyboard.Enter or Keyboard.Space when IsCancelFocused:
                GoBack();
                return true;
            case Keyboard.Enter when Focused?.TakesEnter == true:
                _ = Focused.Key(key);
                _host.Redraw();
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

    public override void Scroll(int pixels)
    {
        foreach (var field in Fields)
        {
            field.Scroll(pixels);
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
        foreach (var field in _all)
        {
            field.Dispose();
        }

        Closed();

        base.Dispose(disposing);
    }

    private static int HeightOf(IEnumerable<int> fields, int gap)
    {
        var seen = fields.Where(h => h > 0).ToList();
        return seen.Sum() + (gap * Math.Max(0, seen.Count - 1));
    }

    // From one edge to the other, below the title.
    private void DrawError(Canvas canvas, Rectangle bar, Rectangle text)
    {
        var (palette, line) = (canvas.Palette, canvas.Scaled(1));
        bar.Inflate(-line, 0);
        canvas.Fill(bar, palette.Destructive.Background);
        canvas.Fill(bar with { Height = line }, palette.Destructive.Border);
        canvas.Fill(bar with { Y = bar.Bottom - line, Height = line }, palette.Destructive.Border);
        canvas.Icon(Icons.Stop, bar with { X = bar.X + canvas.Scaled(Gap), Width = canvas.Scaled(Icons.Side) }, palette.Error);
        canvas.Fonts.Text.DrawLines(canvas.Dc, Error!, text, palette.Error, DRAW_TEXT_FORMAT.DT_LEFT);
        if (_wayOut is not { } way)
        {
            return;
        }

        var link = new Rectangle(text.X, text.Bottom + canvas.Scaled(LinkGap), canvas.Fonts.Text.Measure(way.Text) + 1, canvas.Scaled(LinkHeight));
        if (IsLinkFocused)
        {
            canvas.FocusRing(link);
        }

        canvas.Link(link, way.Text, way.Click);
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
            canvas.Button(cancel, CancelText, _isDangerous ? palette.Primary : palette.Secondary, GoBack, isEnabled: !IsBusy);
        }
    }

    private void Dismiss()
    {
        // What was begun would go on unseen.
        if (!IsBusy)
        {
            (IsCancelOnly && Cancel != null ? Cancel : _host.Close)();
        }
    }

    private void GoBack()
    {
        if (!IsBusy)
        {
            (Cancel ?? _host.Close)();
        }
    }

    private void Submit()
    {
        if (!IsBusy && IsReady())
        {
            _submit();
        }
    }

    // By a click of Windows, which the dialog itself doesn't see.
    public override void EditFocused(InlineEdit edit)
    {
        var index = Focusable.FindIndex(f => f.Edit == edit);
        _focus = index < 0 ? _focus : index;
        _host.Redraw();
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