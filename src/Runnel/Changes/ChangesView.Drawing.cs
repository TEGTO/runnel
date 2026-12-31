using Runnel.Diff;
using Runnel.Git;
using Runnel.Native;
using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Changes;

// Sizes are for 96 dpi.
internal sealed partial class ChangesView
{
    public const int RowHeight = 29;
    private const int HeaderHeight = 30;
    private const int ListHeaderHeight = 61;
    private const int NoticeHeight = 40;
    private const int Padding = 10;
    private const int TickColumn = 20;
    private const int Indent = 17;
    private const int ChevronColumn = 17;
    public const int SwitchWidth = 52;
    public const int SwitchHeight = 23;
    private const int SuggestionsWidth = 600;

    private Rectangle _list;
    private int _notices;

    // For a frame in which nothing else has changed.
    public void DrawDiff(Canvas canvas, bool isScrolled)
    {
        if (OpenedStash != null)
        {
            _stashed.DrawDiff(canvas, isScrolled);
            return;
        }

        Diff.Draw(canvas, DiffArea, isScrolled);
    }

    public void DrawList(Canvas canvas)
    {
        canvas.Fill(_list, canvas.Palette.Background);
        DrawRows(canvas);
    }

    // Covered when something lies over it.
    public void Draw(Canvas canvas, Rectangle area, int sidebarWidth, bool isCovered = false)
    {
        var palette = canvas.Palette;
        var line = canvas.Scaled(1);
        var side = area with { Width = canvas.Scaled(sidebarWidth) - line };
        var tabs = side with { Height = canvas.Scaled(RowHeight) };
        var header = tabs with { Y = tabs.Bottom, Height = canvas.Scaled(ListHeaderHeight) };
        var panel = side with { Y = side.Bottom - (Panel?.HeightFor(canvas, side.Width) ?? 0) };
        panel.Height = side.Bottom - panel.Y;
        _list = Rectangle.FromLTRB(side.Left, header.Bottom, side.Right, panel.Top - HeightOfStashes(canvas));
        var right = Rectangle.FromLTRB(side.Right + line, area.Top, area.Right, area.Bottom);
        ViewTabs.Draw(canvas, tabs, _status?.Files.Count ?? 0, isHistory: false, actions.ChooseTab);
        DrawStashes(canvas, Rectangle.FromLTRB(side.Left, _list.Bottom, side.Right, panel.Top));
        Panel?.Draw(canvas, panel, isCovered);
        // After the panel, so that Tab goes from the description to the commit button.
        DrawListHeader(canvas, header, isCovered);
        canvas.Fill(new Rectangle(side.Right, area.Top, line, area.Height), palette.Line);
        (_diffArea, FileHeader) = (default, default);
        if (_status == null)
        {
            return;
        }

        DrawRows(canvas);
        if (OpenedStash is { } stash)
        {
            DrawStash(canvas, stash, right);
        }
        else if (_status.Files.Count == 0)
        {
            DrawNoChanges(canvas, right);
        }
        else if (Selected != null)
        {
            DrawFile(canvas, right);
        }
        else if (_marked.Count > 0)
        {
            canvas.Fonts.Text.Draw(canvas.Dc, SelectedFiles.Count == 1 ? "1 file selected" : $"{SelectedFiles.Count} files selected", right, palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
        }
    }

    private void DrawFile(Canvas canvas, Rectangle area)
    {
        var header = area with { Height = canvas.Scaled(HeaderHeight) };
        FileHeader = header;
        DrawHeaderOfFile(canvas);
        _notices = NoticesOf(Diff.Diff).Count;
        _diffArea = Rectangle.FromLTRB(area.Left, DrawNotices(canvas, header, Diff.Diff), area.Right, area.Bottom);
        Diff.Draw(canvas, DiffArea);
        Diff.AddAreas(canvas, DiffArea, ChooseLines, actions.ShowLinesMenu);
    }

    private void DrawHeaderOfFile(Canvas canvas)
    {
        if (Selected is { } file)
        {
            Diff.Explore = actions.Explore(file);
            DrawFileHeader(canvas, file, FileHeader, Diff);
        }
    }

    // What to know about a file before reading it.
    public static IReadOnlyList<string> NoticesOf(FileDiff? diff) =>
    [
        .. diff?.LineEnds is { } ends ? [$"This file uses '{ends.From}' line endings, but Git is configured to convert them to '{ends.To}' the next time the file is checked out."] : Array.Empty<string>(),
        .. diff?.HasHiddenLetters == true ? ["This diff contains bidirectional Unicode text that may be interpreted or compiled differently than what appears below. To review, open the file in an editor that reveals hidden Unicode characters."] : Array.Empty<string>(),
    ];

    // Below the header. Returns where the diff begins.
    public static int DrawNotices(Canvas canvas, Rectangle header, FileDiff? diff)
    {
        var top = header.Bottom;
        foreach (var text in NoticesOf(diff))
        {
            var height = canvas.Fonts.Text.HeightOf(text, Math.Max(1, header.Width - canvas.Scaled(46 + Padding))) + canvas.Scaled(20);
            DrawNotice(canvas, new Rectangle(header.X, top, header.Width, Math.Max(canvas.Scaled(NoticeHeight), height)), text);
            top += Math.Max(canvas.Scaled(NoticeHeight), height);
        }

        return top;
    }

    private static void DrawNotice(Canvas canvas, Rectangle bounds, string text)
    {
        var line = canvas.Scaled(1);
        canvas.Fill(bounds, canvas.Palette.Notice.Background);
        canvas.Fill(new Rectangle(bounds.X, bounds.Bottom - line, bounds.Width, line), canvas.Palette.Notice.Line);
        canvas.Icon(Icons.Warning, new Rectangle(bounds.X + canvas.Scaled(20), bounds.Y, canvas.Scaled(Icons.Side), bounds.Height), canvas.Palette.Notice.Icon);
        var words = Rectangle.FromLTRB(bounds.Left + canvas.Scaled(46), bounds.Top, bounds.Right - canvas.Scaled(Padding), bounds.Bottom);
        words.Y += (words.Height - canvas.Fonts.Text.HeightOf(text, Math.Max(1, words.Width))) / 2;
        canvas.Fonts.Text.DrawLines(canvas.Dc, text, words, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    private void DrawListHeader(Canvas canvas, Rectangle header, bool isCovered)
    {
        var line = canvas.Scaled(1);
        _ = canvas.Area(new HotArea(header, Menu: actions.ShowHeaderMenu));
        canvas.Fill(header, canvas.Palette.Header);
        canvas.Fill(new Rectangle(header.X, header.Bottom - line, header.Width, line), canvas.Palette.Line);
        var kinds = new Rectangle(header.Right - canvas.Scaled(5 + SwitchWidth), header.Y + canvas.Scaled(8), canvas.Scaled(SwitchWidth), canvas.Scaled(SwitchHeight));
        if (Filter != null)
        {
            DrawFilter(canvas, Rectangle.FromLTRB(header.Left + canvas.Scaled(6), header.Top + canvas.Scaled(6), kinds.Left - canvas.Scaled(5), header.Top + canvas.Scaled(33)), Filter, isCovered);
        }

        DrawSwitch(canvas, kinds, (Icons.List, "Plain list"), (Icons.Folder, "Folder tree"), _isTree, isTree =>
        {
            IsTree = isTree;
            actions.SaveIsTree(isTree);
        });
        if (_status != null)
        {
            var (shown, all) = (_rows.Files.Count, _status.Files.Count);
            var number = shown == all ? $"{all}" : $"{shown} of {all}";
            var row = Rectangle.FromLTRB(header.Left + canvas.Scaled(Padding), header.Top + canvas.Scaled(33), header.Right - canvas.Scaled(Padding), header.Bottom - line);
            _ = canvas.Area(new HotArea(row, _ =>
            {
                ToggleAll();
                return null;
            }, Menu: actions.ShowHeaderMenu));
            canvas.Tick(row, string.Empty, Choices.Of(_rows.Files, 0, shown), isEnabled: shown > 0);
            canvas.Fonts.Text.Draw(canvas.Dc, all == 1 ? $"{number} changed file" : $"{number} changed files", Rectangle.FromLTRB(row.Left + canvas.Scaled(TickColumn), row.Top, row.Right, row.Bottom), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        }
    }

    public static void DrawFilter(Canvas canvas, Rectangle box, InlineEdit filter, bool isCovered)
    {
        canvas.Field(box, filter.HasFocus && !isCovered, isFilter: true);
        _ = canvas.Area(box, filter.Focus);
        canvas.Icon(Icons.Glass, new Rectangle(box.X + canvas.Scaled(5), box.Y, canvas.Scaled(Icons.Side), box.Height), canvas.Palette.SecondaryText, 12);
        var text = Rectangle.FromLTRB(box.Left + canvas.Scaled(23), box.Top, box.Right - canvas.Scaled(5), box.Bottom);
        if (filter.Text.Length > 0)
        {
            var clear = Rectangle.FromLTRB(box.Right - canvas.Scaled(20), box.Top, box.Right - canvas.Scaled(4), box.Bottom);
            _ = canvas.Area(clear, () =>
            {
                filter.Clear();
                filter.Focus();
            });
            canvas.Icon(Icons.Cross, clear, canvas.Palette.Text, 14);
            text.Width = clear.Left - text.Left;
        }

        filter.Place(text, canvas.Fonts.Text);
        filter.Show(canvas, isCovered);
    }

    // Between two ways to show the same.
    public static void DrawSwitch(Canvas canvas, Rectangle bounds, (PointF[][] Icon, string Tip) first, (PointF[][] Icon, string Tip) second, bool isSecond, Action<bool> choose)
    {
        var palette = canvas.Palette;
        canvas.FocusStop(bounds, () => choose(!isSecond));
        canvas.RoundBox(bounds, 6, palette.Switch.Track, palette.Line);
        var half = bounds with { Width = bounds.Width / 2 };
        Draw(half, first, isIt: false);
        Draw(half with { X = half.Right }, second, isIt: true);

        void Draw(Rectangle part, (PointF[][] Icon, string Tip) kind, bool isIt)
        {
            var isOver = canvas.Area(new HotArea(part, _ =>
            {
                choose(isIt);
                return null;
            }, Tip: kind.Tip));
            if (isIt == isSecond)
            {
                canvas.RoundBox(part, 6, palette.Switch.Chosen, palette.Switch.Edge);
            }
            else if (isOver)
            {
                canvas.RoundBox(part, 6, palette.SwitchHover, palette.SwitchHover);
            }

            canvas.Icon(kind.Icon, part, isIt == isSecond || isOver ? palette.Text : palette.SecondaryText, 14);
        }
    }

    private void DrawRows(Canvas canvas)
    {
        var rows = _rows.Rows;
        Files.Layout(rows.Count, canvas.Scaled(RowHeight), _list.Height);
        if (rows.Count == 0)
        {
            if (_status!.Files.Count > 0)
            {
                var text = _list with { Y = _list.Y + canvas.Scaled(RowHeight), Height = canvas.Scaled(RowHeight) };
                canvas.Fonts.Text.Draw(canvas.Dc, "No files match the filter", text, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_CENTER);
                var width = canvas.Scaled(90);
                canvas.Button(new Rectangle(_list.X + ((_list.Width - width) / 2), text.Bottom + canvas.Scaled(5), width, canvas.Scaled(25)), "Clear filter", canvas.Palette.Secondary, () => Filter!.Clear());
            }

            return;
        }

        // Before the first line of text, so the text isn't written out once per row.
        var (first, last) = Files.Visible;
        canvas.Clip = _list;
        for (var row = first; row <= last; row++)
        {
            DrawRow(canvas, rows[row], row, RowBounds(row));
        }

        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, _list.Left, _list.Top, _list.Right, _list.Bottom);
        for (var row = first; row <= last; row++)
        {
            DrawRowText(canvas, rows[row], NameBounds(canvas, rows[row], RowBounds(row)));
        }

        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        canvas.Clip = null;
        canvas.ScrollBar(Files, _list, actions.Redraw);
    }

    private void DrawRow(Canvas canvas, ChangeRow row, int index, Rectangle bounds)
    {
        var palette = canvas.Palette;
        var seen = Rectangle.Intersect(bounds, _list);
        var isMarked = _marked.Contains(row.Key) && OpenedStash == null;
        var isLit = isMarked && _hasFocus;
        var tick = TickBounds(canvas, row, bounds);
        var isOver = canvas.Area(new HotArea(seen, at =>
        {
            Click(index, at);
            return null;
        }, ShowMenu, Tip: row.File == null ? null : TipFor(canvas, row, NameBounds(canvas, row, bounds).Width)));
        isOver |= canvas.Area(new HotArea(Rectangle.Intersect(Rectangle.FromLTRB(tick.Left - canvas.Scaled(3), bounds.Top, tick.Right, bounds.Bottom), _list), _ =>
        {
            Toggle(index);
            _hasFocus = true;
            return null;
        }, ShowMenu));
        if (isMarked || isOver)
        {
            canvas.Frame.Fill(seen, RowColor(palette, isMarked && (isLit || !isOver), _hasFocus));
        }

        var line = canvas.Scaled(1);
        if (!_isTree)
        {
            canvas.Frame.Fill(Rectangle.Intersect(new Rectangle(bounds.X, bounds.Bottom - line, bounds.Width, line), _list), palette.Line);
        }

        for (var level = 0; level < row.Depth; level++)
        {
            canvas.Frame.Fill(Rectangle.Intersect(new Rectangle(bounds.X + canvas.Scaled(Padding + 5 + (level * Indent)), bounds.Y, line, bounds.Height), _list), Strokes.Mix(palette.Background, palette.SecondaryText, 77));
        }

        canvas.Tick(tick, string.Empty, Choices.Of(_rows.Files, row.First, row.Count), isEnabled: !(IsCommitting && _isBusy));

        if (row.File == null)
        {
            canvas.Icon(_closed.Contains(row.Folder) ? Icons.Closed : Icons.Open, new Rectangle(tick.Right, bounds.Y, canvas.Scaled(12), bounds.Height), isLit ? Palette.White : palette.SecondaryText, 14);
            return;
        }

        var side = canvas.Scaled(Icons.Side);
        var (icon, color) = MarkOf(palette, row.File.Kind);
        var mark = new Rectangle(bounds.Right - canvas.Scaled(Padding) - side, bounds.Y, side, bounds.Height);
        canvas.Icon(icon, mark, isLit ? Palette.White : color);
        _ = canvas.Area(new HotArea(Rectangle.Intersect(mark, _list), at =>
        {
            Click(index, at);
            return null;
        }, ShowMenu, Tip: NameOf(row.File.Kind)));

        void ShowMenu(Point at)
        {
            _stash = null;
            if (!_marked.Contains(row.Key))
            {
                _hasFocus = true;
                SelectOnly(index);
            }

            actions.Redraw();
            actions.ShowFileMenu(at);
        }
    }

    private void DrawRowText(Canvas canvas, ChangeRow row, Rectangle bounds)
    {
        var isLit = _marked.Contains(row.Key) && _hasFocus && OpenedStash == null;
        var colors = isLit ? (Palette.White, Palette.White) : (canvas.Palette.Text, canvas.Palette.SecondaryText);
        if (row.File != null && !_isTree)
        {
            DrawPath(canvas, row.File, bounds, colors, Filter?.Text ?? string.Empty);
            return;
        }

        if (row.File == null)
        {
            var count = $"{row.Count}";
            var width = canvas.Fonts.Small.Measure(count) + canvas.Scaled(1);
            canvas.Fonts.Small.Draw(canvas.Dc, count, Rectangle.FromLTRB(bounds.Right - width, bounds.Top, bounds.Right, bounds.Bottom), colors.Item2, DRAW_TEXT_FORMAT.DT_LEFT);
            bounds.Width -= width + canvas.Scaled(5);
        }

        // What was looked for may begin in a folder above.
        var path = row.File?.Path.TrimEnd('/') ?? row.Folder;
        DrawName(canvas, row.Name, bounds, colors, '/', NameFilter.Within(MarksIn(path, Filter!.Text), path.Length - row.Name.Length, path.Length));
    }

    private static Rectangle TickBounds(Canvas canvas, ChangeRow row, Rectangle bounds) =>
        bounds with { X = bounds.X + canvas.Scaled(Padding + (row.Depth * Indent)), Width = canvas.Scaled(TickColumn) };

    private static Rectangle NameBounds(Canvas canvas, ChangeRow row, Rectangle bounds) =>
        Rectangle.FromLTRB(TickBounds(canvas, row, bounds).Right + (row.File == null ? canvas.Scaled(ChevronColumn) : 0), bounds.Top, bounds.Right - canvas.Scaled(row.File == null ? Padding : Padding + Icons.Side + 5), bounds.Bottom);

    // Only for what is shortened.
    private static string? TipFor(Canvas canvas, ChangeRow row, int width)
    {
        var (file, text) = (row.File!, canvas.Fonts.Text);
        var needed = text.Measure(row.Name) + (file.OldPath == null ? 0 : text.Measure(file.OldPath) + canvas.Scaled(Icons.Side + Padding));
        var names = file.OldPath == null ? file.Path : $"{file.OldPath} →\n{file.Path}";
        return needed <= width ? null : names.Replace('/', '\\');
    }

    private static uint RowColor(Palette palette, bool isMarked, bool hasFocus)
    {
        if (!isMarked)
        {
            return palette.Hover;
        }

        return hasFocus ? Palette.Accent : palette.Selected;
    }

    private Rectangle RowBounds(int row) => new(_list.X, _list.Y + Files.Top(row), _list.Width, Files.RowHeight);

    public static void DrawFileHeader(Canvas canvas, ChangedFile file, Rectangle header, DiffView diff)
    {
        var line = canvas.Scaled(1);
        var side = canvas.Scaled(Icons.Side);
        canvas.Fill(header, canvas.Palette.Header);
        canvas.Fill(new Rectangle(header.X, header.Bottom - line, header.Width, line), canvas.Palette.Line);
        var (icon, color) = MarkOf(canvas.Palette, file.Kind);
        canvas.Icon(icon, new Rectangle(header.Right - canvas.Scaled(Padding) - side, header.Y, side, header.Height), color);
        var right = diff.DrawTools(canvas, header, header.Right - canvas.Scaled(Padding + Icons.Side + 5)) - canvas.Scaled(Padding);
        diff.AddFocusStop(canvas);
        DrawPath(canvas, file, Rectangle.FromLTRB(header.Left + canvas.Scaled(Padding), header.Top, right, header.Bottom), (canvas.Palette.Text, canvas.Palette.SecondaryText));
    }

    public static void DrawPath(Canvas canvas, ChangedFile file, Rectangle bounds, (uint Name, uint Folder) colors, string filter = "")
    {
        if (file.OldPath == null)
        {
            DrawName(canvas, file.Path.Replace('/', '\\'), bounds, colors, '\\', MarksIn(file.Path, filter));
            return;
        }

        var text = canvas.Fonts.Text;
        var arrow = canvas.Scaled(Icons.Side + Padding);
        var width = Math.Min(text.Measure(file.OldPath), (bounds.Width - arrow) / 2);
        text.Draw(canvas.Dc, file.OldPath, bounds with { Width = width }, colors.Name, DRAW_TEXT_FORMAT.DT_PATH_ELLIPSIS);
        canvas.Icon(Icons.Arrow, new Rectangle(bounds.X + width, bounds.Y, arrow, bounds.Height), colors.Name, 14);
        text.Draw(canvas.Dc, file.Path, Rectangle.FromLTRB(bounds.X + width + arrow, bounds.Top, bounds.Right, bounds.Bottom), colors.Name, DRAW_TEXT_FORMAT.DT_PATH_ELLIPSIS);
    }

    // The folder is shortened first, because the name says more. When the name alone is too long, the middle of everything goes, so its end can be read.
    private static void DrawName(Canvas canvas, string path, Rectangle bounds, (uint Name, uint Folder) colors, char separator, List<Range> marks)
    {
        var text = canvas.Fonts.Text;
        var nameStart = path.TrimEnd(separator).LastIndexOf(separator) + 1;
        if (NameFilter.Measure(canvas, path[nameStart..], NameFilter.Within(marks, nameStart, path.Length)) > bounds.Width)
        {
            (path, marks) = (WithoutMiddle(text, path, bounds.Width), []);
        }

        var slash = path.TrimEnd(separator).LastIndexOf(separator) + 1;
        var (name, inName) = (path[slash..], NameFilter.Within(marks, slash, path.Length));
        if (slash > 0)
        {
            var (folder, inFolder) = (path[..slash], NameFilter.Within(marks, 0, slash));
            var room = Math.Max(0, bounds.Width - NameFilter.Measure(canvas, name, inName));
            if (NameFilter.Measure(canvas, folder, inFolder) > room)
            {
                // Its last letters go, not the separator.
                var end = folder.Length - 1;
                while (end > 0 && NameFilter.Measure(canvas, $"{folder[..end]}…{separator}", NameFilter.Within(inFolder, 0, end)) > room)
                {
                    end--;
                }

                inFolder = NameFilter.Within(inFolder, 0, end);
                folder = end == 0 ? string.Empty : $"{folder[..end]}…{separator}";
            }

            var width = NameFilter.Measure(canvas, folder, inFolder);
            NameFilter.Draw(canvas, folder, inFolder, bounds with { Width = width + 1 }, colors.Folder);
            bounds = Rectangle.FromLTRB(bounds.X + width, bounds.Top, bounds.Right, bounds.Bottom);
        }

        NameFilter.Draw(canvas, name, inName, bounds, colors.Name);
    }

    // The list is filtered by the text itself, never by its letters in order.
    private static List<Range> MarksIn(string path, string filter) =>
        filter.Trim().Replace('\\', '/') is var wanted && path.Contains(wanted, StringComparison.OrdinalIgnoreCase) ? NameFilter.Marks(path, wanted) : [];

    private static string WithoutMiddle(TextPainter text, string path, int width)
    {
        // So many letters fit, and so many don't.
        var (fits, tooMany) = (0, path.Length);
        while (tooMany - fits > 1)
        {
            var middle = (fits + tooMany) / 2;
            (fits, tooMany) = text.Measure(Shortened(middle)) <= width ? (middle, tooMany) : (fits, middle);
        }

        return Shortened(fits);

        string Shortened(int letters) => $"{path[..((letters + 1) / 2)]}…{path[^(letters / 2)..]}";
    }

    private void DrawNoChanges(Canvas canvas, Rectangle area)
    {
        var palette = canvas.Palette;
        var width = Math.Min(canvas.Scaled(SuggestionsWidth), area.Width - canvas.Scaled(2 * Padding));
        var left = area.X + ((area.Width - width) / 2);
        var title = new Rectangle(left, area.Top + canvas.Scaled(41), width, canvas.Scaled(45));
        canvas.Fonts.Large.Draw(canvas.Dc, "No local changes", title, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        canvas.Fonts.Text.DrawLines(canvas.Dc, "There are no uncommitted changes in this repository. Here are some friendly suggestions for what to do next.", new Rectangle(left, title.Bottom + canvas.Scaled(1), width - canvas.Scaled(100), canvas.Scaled(36)), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var top = title.Bottom + canvas.Scaled(65);
        foreach (var next in actions.Suggestions().Where(s => s.Text != null))
        {
            var room = width - canvas.Scaled(40) - canvas.Fonts.Text.Measure(next.Button) - canvas.Scaled(Icons.Side + 3 + 21 + 20);
            var card = new Rectangle(left, top, width, canvas.Scaled(81) + RichText.HeightOf(canvas, next.Text!, room));
            canvas.RoundBox(card, 6, palette.Tip.Background, palette.Tip.Line);
            DrawSuggestion(canvas, Rectangle.Inflate(card, -canvas.Scaled(20), -canvas.Scaled(20)), next, room);
            top = card.Bottom + canvas.Scaled(Padding);
        }

        var suggestions = actions.Suggestions().Where(s => s.Text == null).ToList();
        var heights = suggestions.ConvertAll(s => canvas.Scaled(s.Hint == null ? 78 : 100));
        canvas.RoundBox(new Rectangle(left, top, width, heights.Sum()), 6, canvas.Palette.Background, canvas.Palette.Line);
        for (var i = 0; i < suggestions.Count; i++)
        {
            var card = new Rectangle(left, top, width, heights[i]);
            if (i > 0)
            {
                canvas.Fill(card with { Height = canvas.Scaled(1) }, canvas.Palette.Line);
            }

            DrawSuggestion(canvas, Rectangle.Inflate(card, -canvas.Scaled(20), -canvas.Scaled(20)), suggestions[i]);
            top = card.Bottom;
        }
    }

    private static void DrawSuggestion(Canvas canvas, Rectangle bounds, Suggestion suggestion, int room = 0)
    {
        var text = canvas.Fonts.Text;
        var row = bounds with { Height = canvas.Scaled(19) };
        canvas.Fonts.Bold.Draw(canvas.Dc, suggestion.Title, row, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        row.Y += row.Height;
        if (suggestion.Text is { } why)
        {
            var height = RichText.HeightOf(canvas, why, room);
            RichText.Draw(canvas, why, row with { Width = room, Height = height }, new RichStyle(canvas.Palette.Text, canvas.Palette.Text));
            row.Y += height + canvas.Scaled(4);
        }
        else if (suggestion.Hint is var (hint, link, click))
        {
            text.Draw(canvas.Dc, hint, row, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            canvas.Link(row with { X = row.X + text.Measure(hint), Width = text.Measure(link) + 1 }, link, click);
            row.Y += canvas.Scaled(22);
        }

        var x = Write(row.X, suggestion.Where ?? $"{suggestion.Menu} menu or ");
        // The one for stashes only says where they are.
        foreach (var key in suggestion.Where?.EndsWith('.') == true ? [] : suggestion.Keys.Split('+'))
        {
            if (x > row.X && key != suggestion.Keys.Split('+')[0])
            {
                x = Write(x + canvas.Scaled(2), "+") + canvas.Scaled(2);
            }

            var box = new Rectangle(x, row.Y + canvas.Scaled(1), text.Measure(key) + canvas.Scaled(6), row.Height - canvas.Scaled(2));
            canvas.RoundBox(box, 4, suggestion.Text == null ? canvas.Palette.Background : canvas.Palette.Tip.Background, canvas.Palette.FieldBorder);
            text.Draw(canvas.Dc, key, box, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
            x = box.Right;
        }

        var width = text.Measure(suggestion.Button) + canvas.Scaled(Icons.Side + 3 + 21);
        var button = new Rectangle(bounds.Right - width, bounds.Y + ((bounds.Height - canvas.Scaled(25)) / 2), width, canvas.Scaled(25));
        canvas.FocusStop(button, suggestion.Run);
        canvas.Button(button, suggestion.Button, suggestion.Text == null ? canvas.Palette.Secondary : canvas.Palette.Primary, suggestion.Run, suggestion.Icon, isIconFirst: true);

        int Write(int from, string words)
        {
            text.Draw(canvas.Dc, words, row with { X = from }, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
            return from + text.Measure(words);
        }
    }

    // For the tip of the mark.
    public static string NameOf(ChangeKind kind) => kind switch
    {
        ChangeKind.New => "New",
        ChangeKind.Deleted => "Deleted",
        ChangeKind.Renamed => "Renamed",
        ChangeKind.Conflicted => "Conflicted",
        ChangeKind.Modified or _ => "Modified",
    };

    public static (PointF[][] Icon, uint Color) MarkOf(Palette palette, ChangeKind kind) => kind switch
    {
        ChangeKind.New => (Icons.New, palette.New),
        ChangeKind.Deleted => (Icons.Deleted, palette.Removed),
        ChangeKind.Renamed => (Icons.Renamed, palette.Renamed),
        ChangeKind.Conflicted => (Icons.Warning, palette.Conflicted),
        ChangeKind.Modified or _ => (Icons.Modified, palette.Modified),
    };
}