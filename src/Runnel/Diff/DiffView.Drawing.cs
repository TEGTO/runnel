using Runnel.Native;
using Runnel.Syntax;
using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Diff;

internal sealed partial class DiffView
{
    private (bool HasLines, bool HasMore, bool IsWhole) _drawnTools;
    private const int ThumbLength = 24;
    private const int TrackWidth = 10;
    private const int ThumbWidth = 4;
    private const int ToolWidth = 30;
    // No window is wide enough for more, and minified files have lines of megabytes.
    private const int MaxLetters = 2048;
    private const string NoBreak = "No newline at end of file";

    private int _sidewaysAt;

    // The last frame: where it is, how far it was scrolled, what the mouse was over, and what lies below the thumbs.
    private (DibSurface? Frame, Rectangle Area, (int First, int Last) Lit, int? Expander, int? Cursor) _drawn;
    private double _drawnY;
    private uint[] _underThumbs = [];

    // Only scrolled: the rows are there already, and writing them takes longer than a frame may.
    public void Draw(Canvas canvas, Rectangle area, bool isScrolled = false)
    {
        Place(canvas, area);
        var before = _drawn;
        _drawn = default;
        if (_diff == null || (IsWaiting && IsLate))
        {
            canvas.Fill(area, canvas.Palette.Background);
            return;
        }

        if (_diff.Note != null)
        {
            canvas.Fill(area, canvas.Palette.Background);
            DrawNote(canvas, area);
            return;
        }

        var (first, last) = Rows.Visible;
        FindPieces(first, last);
        _drawn = (canvas.Frame, area, LitLines(canvas), HoveredExpander(canvas), HasFocus ? Cursor() : null);
        var by = _drawnY - Rows.Y;
        if (isScrolled && before == _drawn && Math.Abs(by) < _area.Height && double.IsInteger(by) && double.IsInteger(Rows.Y))
        {
            CopyUnderThumbs(canvas, area, isBack: true);
            canvas.Frame.MoveRows(_area, (int)by);
            (first, last) = by < 0 ? (Math.Max(first, (int)(_drawnY + Rows.View) / Rows.RowHeight), last) : (first, Math.Min(last, (int)(_drawnY - 1) / Rows.RowHeight));
        }
        else
        {
            canvas.Fill(area, canvas.Palette.Background);
        }

        _drawnY = Rows.Y;
        DrawRows(canvas, first, last);
        CopyUnderThumbs(canvas, area, isBack: false);
        canvas.ScrollThumb(Rows, area);
        DrawSidewaysThumb(canvas, area);
    }

    private void DrawRows(Canvas canvas, int first, int last)
    {
        // The first row may be scrolled halfway out.
        var rows = Rectangle.Intersect(_area, Rectangle.FromLTRB(_area.Left, _area.Top + Rows.Top(first), _area.Right, _area.Top + Rows.Top(last + 1)));
        canvas.Fill(rows, canvas.Palette.Background);
        canvas.Clip = rows;
        DrawBacks(canvas, first, last);
        canvas.Clip = null;
        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, rows.Left, rows.Top, rows.Right, rows.Bottom);
        DrawTexts(canvas, first, last);
        _ = PInvoke.RestoreDC(canvas.Dc, -1);
    }

    private bool IsIn(Piece piece, int first, int last) => piece.Y >= _area.Y + Rows.Top(first) && piece.Y <= _area.Y + Rows.Top(last);

    // They stay where they are while the rows move.
    private void CopyUnderThumbs(Canvas canvas, Rectangle area, bool isBack)
    {
        _ = PInvoke.GdiFlush();
        var width = canvas.Scaled(TrackWidth);
        var (right, bottom) = (area with { X = area.Right - width, Width = width }, area with { Y = area.Bottom - width, Height = width });
        var size = (right.Width * right.Height) + (bottom.Width * bottom.Height);
        if (_underThumbs.Length != size)
        {
            _underThumbs = new uint[size];
        }

        var at = 0;
        foreach (var part in new[] { right, bottom })
        {
            for (var y = part.Top; y < part.Bottom; y++, at += part.Width)
            {
                var row = canvas.Frame.Pixels().Slice((y * canvas.Frame.Size.Width) + part.Left, part.Width);
                var kept = _underThumbs.AsSpan(at, part.Width);
                if (isBack)
                {
                    kept.CopyTo(row);
                }
                else
                {
                    row.CopyTo(kept);
                }
            }
        }
    }

    // They are outside of the area that is drawn when only the diff has changed.
    public bool HasOtherTools => _drawnTools != Tools;

    private (bool HasLines, bool HasMore, bool IsWhole) Tools => (_diff?.Note == null, _diff == null || HasMore, IsWholeFile);

    // The buttons in the header of the file, up to the right end. Returns where they begin.
    public int DrawTools(Canvas canvas, Rectangle header, int right)
    {
        _drawnTools = Tools;
        var width = canvas.Scaled(ToolWidth);
        var gear = new Rectangle(right - width, header.Y, width, header.Height);
        var palette = canvas.Palette;
        var color = Tool(gear, () => actions.ShowOptions(gear), "Diff options") ? palette.SecondaryText : palette.Text;
        var side = canvas.Scaled(Icons.Side);
        canvas.Icon(Icons.Gear, gear with { Width = side }, color);
        canvas.Icon(Icons.Down, gear with { X = gear.X + side - canvas.Scaled(1), Width = side }, color, 14);
        // Its header is drawn before the diff arrives, but once more when there are no lines in it.
        if (_diff?.Note != null)
        {
            return gear.X;
        }

        var whole = new Rectangle(gear.X - width + canvas.Scaled(5), header.Y, side, header.Height);
        // Of a new file everything is there already.
        var hasMore = _drawnTools.HasMore;
        color = (hasMore, IsWholeFile) switch
        {
            (false, _) => Strokes.Mix(palette.Header, palette.SecondaryText, 140),
            (_, true) => palette.Tick.Fill,
            _ => palette.Text,
        };
        if (hasMore && Tool(whole, ToggleWholeFile, IsWholeFile ? "Show compact diff" : "Show whole file"))
        {
            color = palette.SecondaryText;
        }

        canvas.Icon(IsWholeFile ? Icons.Fold : Icons.Unfold, whole, color);
        return whole.X;

        bool Tool(Rectangle bounds, Action click, string tip)
        {
            canvas.FocusStop(Rectangle.Inflate(bounds, 0, -canvas.Scaled(6)), click);
            return canvas.Area(new HotArea(bounds, _ =>
            {
                click();
                return null;
            }, Tip: tip));
        }
    }

    // What of which line stands in the visual rows on screen.
    private void FindPieces(int first, int last)
    {
        _pieces.Clear();
        for (var row = first <= last ? RowOf(first) : _rows.Count; row < _rows.Count && _starts[row] <= last; row++)
        {
            Add(row, false);
            Add(row, true);
        }

        void Add(int row, bool isRight)
        {
            if (LineIn(_rows[row], isRight) is not { } line)
            {
                return;
            }

            var text = TextOf(line);
            var y = _area.Y + Rows.Top(_starts[row]);
            if (!_options.WrapsLines)
            {
                _pieces.Add(new Piece(row, isRight, 0, text.Length, y, true));
                return;
            }

            var start = 0;
            for (var i = _starts[row]; i <= last && (i == _starts[row] || start < text.Length); i++)
            {
                var end = _code.End(text, start, _textWidth);
                if (i >= first)
                {
                    _pieces.Add(new Piece(row, isRight, start, end, y + ((i - _starts[row]) * Rows.RowHeight), i == _starts[row]));
                }

                start = end;
            }
        }
    }

    private static LineColors ColorsOf(Palette palette, DiffLineKind kind) => kind switch
    {
        DiffLineKind.Added => palette.Added,
        DiffLineKind.Deleted => palette.Deleted,
        DiffLineKind.Block => palette.Block,
        DiffLineKind.Unchanged or DiffLineKind.Remark or _ => palette.Unchanged,
    };

    // Straight into the frame: nothing was drawn there before, and this runs for every line of every scrolled frame.
    private void DrawBacks(Canvas canvas, int first, int last)
    {
        // Before the first line of text, so the text isn't written out once per row.
        var lit = LitLines(canvas);
        var expander = HoveredExpander(canvas);
        for (var i = first; i <= last; i++)
        {
            var row = RowOf(i);
            var bounds = new Rectangle(_area.X, _area.Y + Rows.Top(i), _area.Width, Rows.RowHeight);
            if (_rows[row].Header != null)
            {
                DrawHeaderBack(canvas, _rows[row], i - _starts[row], bounds, i == expander);
                continue;
            }

            DrawSideBack(canvas, _rows[row].Left, _sides[0], bounds, i == _starts[row], lit);
            if (_options.IsSplit)
            {
                DrawSideBack(canvas, _rows[row].Right, _sides[1], bounds, i == _starts[row], lit);
            }

            if (_handle > 0)
            {
                DrawHandle(canvas, _rows[row], bounds, i == _starts[row]);
            }
        }

        foreach (var piece in _pieces.Where(p => IsIn(p, first, last)))
        {
            DrawMarks(canvas, piece);
        }

        DrawCursor(canvas);
    }

    private int? HoveredExpander(Canvas canvas) => canvas.Mouse is { } over && ExpanderAt(over) != null ? Rows.RowAt(over.Y - _area.Y) : null;

    // Those that a click would change.
    private (int First, int Last) LitLines(Canvas canvas)
    {
        var hovered = canvas.Mouse is { } mouse && Choice != null ? PlaceAt(mouse) : null;
        return hovered is (var at, true, _) ? Choice!.BlockAt(at) : (hovered?.Line ?? -2, hovered?.Line ?? -2);
    }

    private void Fill(Canvas canvas, Rectangle part, uint color) => canvas.Frame.Fill(Rectangle.Intersect(part, _area), color);

    private void DrawHeaderBack(Canvas canvas, DiffRow row, int visualRow, Rectangle bounds, bool isHovered)
    {
        var colors = canvas.Palette.Block;
        var button = bounds with { Width = ExpanderWidth };
        Fill(canvas, bounds, colors.Background);
        Fill(canvas, button, isHovered ? canvas.Palette.Chosen.Hover : colors.Gutter);
        var line = canvas.Scaled(1);
        if (!isHovered)
        {
            Fill(canvas, new Rectangle(button.Right - line, bounds.Y, line, bounds.Height), colors.Edge);
        }

        var icon = ExpanderIn(row, visualRow) switch
        {
            Expander.Up => Icons.ExpandUp,
            Expander.Down => Icons.ExpandDown,
            Expander.All => Icons.Unfold,
            _ => null,
        };
        if (icon != null && CanExpand)
        {
            canvas.Icon(icon, button, isHovered ? canvas.Palette.Chosen.Text : canvas.Palette.BlockText, 14);
        }
    }

    private void DrawSideBack(Canvas canvas, ShownLine? shown, Side side, Rectangle bounds, bool isFirst, (int First, int Last) lit)
    {
        var palette = canvas.Palette;
        var numbers = new Rectangle(side.Gutter, bounds.Y, _gutter, bounds.Height);
        var code = Rectangle.FromLTRB(side.Text, bounds.Top, side.TextEnd, bounds.Bottom);
        if (shown is not { } line)
        {
            Fill(canvas, numbers, palette.EmptySide.Gutter);
            Fill(canvas, code, palette.EmptySide.Background);
            return;
        }

        var colors = ColorsOf(palette, line.Kind);
        var isChosen = line.Index >= 0 && Choice?.Has(line.Index) == true;
        var isLit = line.Index >= lit.First && line.Index <= lit.Last;
        var (gutter, edge) = (isChosen, isLit) switch
        {
            (true, true) => (palette.Chosen.Hover, Palette.ChosenHoverEdge),
            (true, false) => (palette.Chosen.Gutter, palette.Chosen.Edge),
            (false, true) => (colors.Hover, colors.HoverEdge),
            _ => (colors.Gutter, colors.Edge),
        };
        var one = canvas.Scaled(1);
        Fill(canvas, numbers, gutter);
        if (!_options.IsSplit)
        {
            Fill(canvas, new Rectangle(numbers.Right - NumberWidth(canvas) - one, bounds.Y, one, bounds.Height), edge);
            Fill(canvas, new Rectangle(numbers.Right - one, bounds.Y, one, bounds.Height), edge);
        }

        Fill(canvas, code, colors.Background);
        if (isChosen && isFirst)
        {
            canvas.Icon(Icons.Tick, numbers with { Width = canvas.Scaled(MarkWidth) }, palette.Chosen.Text, TickIcon);
        }
    }

    private void DrawHandle(Canvas canvas, DiffRow row, Rectangle bounds, bool isFirst)
    {
        var palette = canvas.Palette;
        var handle = bounds with { X = _handleLeft, Width = _handle };
        var line = row.Left is { Kind: not DiffLineKind.Unchanged } left ? left : row.Right;
        if (line is not { Kind: DiffLineKind.Added or DiffLineKind.Deleted, Index: var index })
        {
            Fill(canvas, handle, palette.Unchanged.Edge);
            return;
        }

        var (start, end) = Choice!.BlockAt(index);
        var state = Choice.StateOf(start, end);
        Fill(canvas, handle, state == TickState.Off ? palette.EmptyHandle : palette.Chosen.Edge);
        if (isFirst && index == start && end > start && state != TickState.Off)
        {
            canvas.Icon(state == TickState.On ? Icons.Tick : Icons.Dash, handle, Palette.White, TickIcon);
        }
    }

    // Behind parts of the text: what has changed within the line, what was searched for and what is selected.
    private void DrawMarks(Canvas canvas, Piece piece)
    {
        var line = LineIn(_rows[piece.Row], piece.IsRight)!.Value;
        var text = TextOf(line);
        var palette = canvas.Palette;
        if (ChangedIn(line, text) is { } changed)
        {
            Mark(text, changed.Start.Value, changed.End.Value, ColorsOf(palette, line.Kind).Inner, 3, 13);
        }

        if (_query.Length > 0)
        {
            var isCurrentLine = _hit >= 0 && _hits[_hit].Row == piece.Row && _hits[_hit].IsRight == piece.IsRight;
            for (var at = NextHit(text, 0); at >= 0; at = NextHit(text, at + _query.Length))
            {
                Mark(text, at, at + _query.Length, isCurrentLine && _hits[_hit].Start == at ? Palette.CurrentMatch : palette.Match);
            }
        }

        if (SelectedIn(piece) is var (from, to))
        {
            Mark(text, from, to, palette.SelectedText);
        }

        foreach (var token in TokensOf(line, text))
        {
            if (token.Kind == TokenKind.Link)
            {
                Mark(text, token.Start, token.Start + token.Length, palette.ColorOf(TokenKind.Link) ?? palette.Text, canvas.Unscaled((Rows.RowHeight + _font!.LineHeight) / 2) - 2, 1);
            }
        }

        if (line.HasNoBreak && piece.End == text.Length)
        {
            canvas.Icon(Icons.NoBreak, new Rectangle(XOf(piece, text, text.Length) + canvas.Scaled(4), piece.Y, canvas.Scaled(Icons.Side), Rows.RowHeight), palette.Removed, 14);
        }

        void Mark(ReadOnlySpan<char> code, int start, int end, uint color, float top = 0, float height = RowHeight)
        {
            (start, end) = (Math.Max(start, piece.Start), Math.Min(end, piece.End));
            if (start >= end)
            {
                return;
            }

            var box = Rectangle.FromLTRB(XOf(piece, code, start), piece.Y, XOf(piece, code, end), piece.Y + Rows.RowHeight);
            box = box with { Y = piece.Y + canvas.Scaled(top), Height = canvas.Scaled(height) };

            Fill(canvas, Rectangle.Intersect(box, CodeBox(piece)), color);
        }
    }

    private int NumberWidth(Canvas canvas) => canvas.Scaled((_digits * DigitWidth) + NumberPadding);

    // Without the mark before the code.
    private Rectangle CodeBox(Piece piece)
    {
        var side = _sides[piece.IsRight ? 1 : 0];
        return Rectangle.FromLTRB(side.Text + _codeIndent, piece.Y, side.TextEnd, piece.Y + Rows.RowHeight);
    }

    private int XOf(Piece piece, ReadOnlySpan<char> text, int place) =>
        CodeBox(piece).X - (int)_sideways.Y + _code.WidthTo(text[piece.Start..place]);

    // Of what stood there before or stands there now, only what is different.
    private Range? ChangedIn(ShownLine line, ReadOnlySpan<char> text)
    {
        if (line.Partner < 0)
        {
            return null;
        }

        var other = _diff!.TextOf(_diff.Lines[line.Partner]);
        return line.Kind == DiffLineKind.Deleted ? ChangedRange.Of(text, other)?.Old : ChangedRange.Of(other, text)?.New;
    }

    // Empty while the contents are being read, and where they are not those of this diff.
    private ReadOnlySpan<Token> TokensOf(ShownLine line, ReadOnlySpan<char> text)
    {
        var (colors, number) = line.Kind == DiffLineKind.Deleted ? (_contents?.Old, line.OldNumber) : (_contents?.New, line.NewNumber);
        return colors != null && number <= colors.Count && colors.Line(number).SequenceEqual(text) ? colors.Tokens(number) : [];
    }

    private void DrawTexts(Canvas canvas, int first, int last)
    {
        for (var row = first <= last ? RowOf(first) : _rows.Count; row < _rows.Count && _starts[row] <= last; row++)
        {
            if (_rows[row].Header is { } header)
            {
                var left = _area.X + ExpanderWidth + canvas.Scaled(Padding + (_options.IsSplit ? 0 : MarkWidth));
                canvas.Fonts.Code.DrawCode(canvas.Dc, header, Rectangle.FromLTRB(left, _area.Y + Rows.Top(_starts[row]), _area.Right, _area.Y + Rows.Top(_starts[row + 1])), canvas.Palette.BlockText);
            }
        }

        var lit = LitLines(canvas);
        var before = _font!.Select(canvas.Dc);
        foreach (var piece in _pieces.Where(p => IsIn(p, first, last)))
        {
            DrawPiece(canvas, piece, lit);
        }

        TextPainter.Unselect(canvas.Dc, before);
        foreach (var piece in _pieces.Where(p => IsIn(p, first, last)))
        {
            var line = LineIn(_rows[piece.Row], piece.IsRight)!.Value;
            if (line.HasNoBreak && TextOf(line) is var text && piece.End == text.Length)
            {
                var box = CodeBox(piece);
                canvas.Fonts.Italic.Draw(canvas.Dc, NoBreak, box with { X = XOf(piece, text, text.Length) + canvas.Scaled(4 + Icons.Side + 2) }, canvas.Palette.DiffQuiet, DRAW_TEXT_FORMAT.DT_LEFT);
            }
        }
    }

    private void DrawPiece(Canvas canvas, Piece piece, (int First, int Last) lit)
    {
        var palette = canvas.Palette;
        var line = LineIn(_rows[piece.Row], piece.IsRight)!.Value;
        var side = _sides[piece.IsRight ? 1 : 0];
        var colors = ColorsOf(palette, line.Kind);
        var plain = colors.Text == 0 ? palette.Text : colors.Text;
        var top = piece.Y + ((Rows.RowHeight - _font!.LineHeight) / 2);
        var box = CodeBox(piece);
        if (piece.IsFirst)
        {
            DrawNumbers(canvas, line, side, top, line.Index >= lit.First && line.Index <= lit.Last);
            if (line.Kind != DiffLineKind.Unchanged)
            {
                TextPainter.Put(canvas.Dc, line.Kind == DiffLineKind.Added ? "+" : "-", new Point(side.Text + canvas.Scaled(Padding), top), _area, plain);
            }
        }

        var text = TextOf(line);
        var tokens = TokensOf(line, text);
        var (changedFrom, changedTo) = ChangedIn(line, text) is { } range ? (range.Start.Value, range.End.Value) : (int.MaxValue, int.MaxValue);
        var (foundFrom, foundTo) = _hit >= 0 && _hits[_hit] is var hit && hit.Row == piece.Row && hit.IsRight == piece.IsRight ? (hit.Start, hit.Start + _query.Length) : (int.MaxValue, int.MaxValue);
        var (at, x) = _options.WrapsLines ? (piece.Start, 0) : _code.Skip(text, (int)_sideways.Y);
        var end = Math.Min(piece.End, at + MaxLetters);
        var next = FirstEndingAfter(tokens, at);
        while (at < end)
        {
            while (next < tokens.Length && tokens[next].Start + tokens[next].Length <= at)
            {
                next++;
            }

            var (stop, color) = (end, plain);
            if (at >= foundFrom && at < foundTo)
            {
                (stop, color) = (foundTo, Palette.White);
            }
            else if (at >= changedFrom && at < changedTo)
            {
                (stop, color) = (changedTo, colors.InnerText);
            }
            else
            {
                if (next < tokens.Length)
                {
                    var isIn = tokens[next].Start <= at;
                    stop = isIn ? tokens[next].Start + tokens[next].Length : tokens[next].Start;
                    color = isIn ? palette.ColorOf(tokens[next].Kind) ?? plain : plain;
                }

                stop = at < changedFrom ? Math.Min(stop, changedFrom) : stop;
            }

            stop = at < foundFrom ? Math.Min(stop, foundFrom) : stop;
            stop = Math.Min(stop, end);
            x = DrawRun(canvas, text[at..stop], x, new Point(box.X - (int)_sideways.Y, top), box, color);
            at = stop;
        }
    }

    private static int FirstEndingAfter(ReadOnlySpan<Token> tokens, int place)
    {
        var (low, high) = (0, tokens.Length);
        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = tokens[middle].Start + tokens[middle].Length <= place ? (middle + 1, high) : (low, middle);
        }

        return low;
    }

    // X counts from the beginning of the row, for tabs. Returns where the next one goes.
    private int DrawRun(Canvas canvas, ReadOnlySpan<char> text, int x, Point origin, Rectangle clip, uint color)
    {
        while (text.Length > 0)
        {
            var (count, width) = _code.Run(text, x);
            if (text[0] != '\t')
            {
                TextPainter.Put(canvas.Dc, text[..count], origin with { X = origin.X + x }, clip, color);
            }

            x += width;
            text = text[count..];
        }

        return x;
    }

    private void DrawNumbers(Canvas canvas, ShownLine line, Side side, int top, bool isLit)
    {
        var rest = isLit ? canvas.Palette.Text : canvas.Palette.LineNumber;
        var color = line.Index >= 0 && Choice?.Has(line.Index) == true ? canvas.Palette.Chosen.Text : rest;
        var right = side.Gutter + _gutter - canvas.Scaled(NumberPadding);
        if (_options.IsSplit)
        {
            Number(side == _sides[1] ? line.NewNumber : line.OldNumber, right);
            return;
        }

        Number(line.OldNumber, right - NumberWidth(canvas));
        Number(line.NewNumber, right);

        void Number(int number, int end)
        {
            Span<char> digits = stackalloc char[11];
            if (number > 0 && number.TryFormat(digits, out var count, provider: System.Globalization.CultureInfo.InvariantCulture))
            {
                TextPainter.Put(canvas.Dc, digits[..count], new Point(end - (count * _code.Cell), top), _area, color);
            }
        }
    }

    private static Rectangle SidewaysTrack(Canvas canvas, Rectangle area) => new(area.X, area.Bottom - canvas.Scaled(TrackWidth), area.Width - canvas.Scaled(TrackWidth), canvas.Scaled(TrackWidth));

    // As long as the track, although the code is narrower: it moves both versions.
    private ScrollBar SidewaysBar(Canvas canvas, Rectangle track) => new(track.Width, _sideways.View, _sideways.Count, _sideways.Y, canvas.Scaled(ThumbLength));

    private void DrawSidewaysThumb(Canvas canvas, Rectangle area)
    {
        var track = SidewaysTrack(canvas, area);
        var bar = SidewaysBar(canvas, track);
        if (!_options.WrapsLines && bar.Needed)
        {
            var isOver = canvas.Held == _sideways || (canvas.Mouse is { } at && track.Contains(at));
            var height = canvas.Scaled(isOver ? 2 * ThumbWidth : ThumbWidth);
            var color = isOver ? canvas.Palette.ThumbHover : canvas.Palette.Thumb;
            canvas.RoundBox(new Rectangle(track.X + bar.ThumbStart, track.Y + ((track.Height - height) / 2), bar.ThumbLength, height), isOver ? ThumbWidth : ThumbWidth / 2, color, color);
        }
    }

    private void AddSidewaysTrack(Canvas canvas, Rectangle area)
    {
        if (_options.WrapsLines)
        {
            return;
        }

        var track = SidewaysTrack(canvas, area);
        _ = canvas.Area(new HotArea(track, at =>
        {
            var now = SidewaysBar(canvas, track);
            if (!now.Needed)
            {
                return null;
            }

            var x = at.X - track.X;
            var grip = x >= now.ThumbStart && x < now.ThumbStart + now.ThumbLength ? x - now.ThumbStart : now.ThumbLength / 2;
            Follow(at);
            return Follow;

            void Follow(Point to) => ScrollSideways(now.PositionFor(to.X - track.X - grip) - _sideways.Y);
        })
        { Scrolled = _sideways });
    }

    public bool CanScrollSideways => !_options.WrapsLines && _sideways.CanScroll;

    public void ScrollSideways(double by)
    {
        _sideways.ScrollTo(_sideways.Y + by);
        _sidewaysAt = (int)_sideways.Y;
        actions.RedrawDiff();
    }
}