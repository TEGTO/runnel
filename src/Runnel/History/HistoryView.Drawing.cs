using Runnel.Changes;
using Runnel.Diff;
using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.History;

// Sizes are for 96 dpi.
internal sealed partial class HistoryView
{
    public const int RowHeight = 50;
    public const int GraphRowHeight = 28;
    public const int HeaderHeight = 38;
    private const int BranchesHeight = 26;
    private const int Padding = 10;
    private const int FilesWidth = 250;
    private const int FileHeight = 29;
    private const int FileHeader = 30;
    private const int TitleHeight = 34;
    private const int MetaHeight = 22;
    private const int MessageHeight = 80;
    private const int MessageLine = 16;
    private const int PillHeight = 16;
    private const int LaneWidth = 18;
    private const int LaneLeft = 8;
    private const int MaxLanes = 7;
    private const int DotRadius = 5;
    private const float LineWidth = 1.6f;
    private const int CurveSteps = 8;

    private Rectangle _listArea;
    private Rectangle _filesArea;
    private Rectangle _messageArea;
    // The first line of the message that is seen.
    private int _description;
    private bool _isExpanded;

    // For a frame in which nothing else has changed.
    public void DrawDiff(Canvas canvas)
    {
        canvas.Frame.Fill(DiffArea, canvas.Palette.Background);
        Diff.Draw(canvas, DiffArea);
    }

    // Changes is the number of changed files, for the tab.
    public void Draw(Canvas canvas, Rectangle area, int sidebarWidth, int changes, bool isCovered)
    {
        var line = canvas.Scaled(1);
        var side = area with { Width = canvas.Scaled(sidebarWidth) - line };
        var tabs = side with { Height = canvas.Scaled(ViewTabs.Height) };
        ViewTabs.Draw(canvas, tabs, changes, isHistory: true, actions.ChooseTab);
        var header = tabs with { Y = tabs.Bottom, Height = canvas.Scaled(HeaderHeight + (IsGraph ? BranchesHeight : 0)) };
        DrawHeader(canvas, header, isCovered);
        _listArea = Rectangle.FromLTRB(side.Left, header.Bottom, side.Right, side.Bottom);
        DrawRows(canvas);
        canvas.Fill(new Rectangle(side.Right, area.Top, line, area.Height), canvas.Palette.Line);
        DiffArea = default;
        _filesArea = default;
        _messageArea = default;
        if (Selected is { Count: > 0 } selected)
        {
            DrawCommit(canvas, selected, Rectangle.FromLTRB(side.Right + line, area.Top, area.Right, area.Bottom));
        }
        else if (!_isLoading)
        {
            canvas.Fonts.Text.Draw(canvas.Dc, "No commit selected", Rectangle.FromLTRB(side.Right + line, area.Top, area.Right, area.Bottom), canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_CENTER);
        }
    }

    private void DrawHeader(Canvas canvas, Rectangle header, bool isCovered)
    {
        var palette = canvas.Palette;
        var line = canvas.Scaled(1);
        canvas.Fill(header, palette.Header);
        canvas.Fill(new Rectangle(header.X, header.Bottom - line, header.Width, line), palette.Line);
        var kinds = new Rectangle(header.Right - canvas.Scaled(5 + ChangesView.SwitchWidth), header.Y + canvas.Scaled(8), canvas.Scaled(ChangesView.SwitchWidth), canvas.Scaled(ChangesView.SwitchHeight));
        ChangesView.DrawFilter(canvas, Rectangle.FromLTRB(header.Left + canvas.Scaled(6), header.Top + canvas.Scaled(6), kinds.Left - canvas.Scaled(5), header.Top + canvas.Scaled(33)), Search!, isCovered);
        ChangesView.DrawSwitch(canvas, kinds, (Icons.List, "Show as a list"), (Icons.Branch, "Show as a graph"), IsGraph, isGraph => SetMode(isGraph, IsAllBranches));
        if (IsGraph)
        {
            var row = Rectangle.FromLTRB(header.Left + canvas.Scaled(Padding), header.Top + canvas.Scaled(HeaderHeight - 2), header.Right - canvas.Scaled(Padding), header.Bottom - canvas.Scaled(4));
            _ = canvas.Area(row, () => SetMode(IsGraph, !IsAllBranches));
            canvas.Tick(row, "All branches", IsAllBranches ? TickState.On : TickState.Off);
        }
    }

    private void DrawRows(Canvas canvas)
    {
        Rows.Layout(_commits.Count, canvas.Scaled(IsGraph ? GraphRowHeight : RowHeight), _listArea.Height);
        if (_commits.Count == 0)
        {
            if (!_isLoading && _request != null)
            {
                var text = _listArea with { Y = _listArea.Y + canvas.Scaled(20), Height = canvas.Scaled(20) };
                canvas.Fonts.Text.Draw(canvas.Dc, _request.Search.Length > 0 ? "No results found" : "No history", text, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_CENTER);
            }

            return;
        }

        // Everything but the texts first, so that they are written out only once.
        var (first, last) = Rows.Visible;
        canvas.Clip = _listArea;
        for (var i = first; i <= last; i++)
        {
            DrawBack(canvas, i, BoundsOf(i));
        }

        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, _listArea.Left, _listArea.Top, _listArea.Right, _listArea.Bottom);
        for (var i = first; i <= last; i++)
        {
            DrawText(canvas, i, BoundsOf(i));
        }

        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        canvas.Clip = null;
        canvas.ScrollBar(Rows, _listArea, () =>
        {
            ReadMore();
            actions.Redraw();
        });
    }

    private Rectangle BoundsOf(int row) => new(_listArea.X, _listArea.Y + Rows.Top(row), _listArea.Width, Rows.RowHeight);

    private bool IsLit(Commit commit) => _marked.Contains(commit.Hash) && _hasFocus && !_isInFiles;

    private void DrawBack(Canvas canvas, int index, Rectangle row)
    {
        var (palette, commit) = (canvas.Palette, _commits[index]);
        var seen = Rectangle.Intersect(row, _listArea);
        var isMarked = _marked.Contains(commit.Hash);
        var isOver = canvas.Area(new HotArea(seen, _ =>
        {
            Click(index);
            return null;
        }, at =>
        {
            if (!_marked.Contains(commit.Hash))
            {
                Click(index);
            }

            actions.Redraw();
            actions.ShowMenu(at);
        }, Tip: IsGraph ? $"{commit.Summary}\n{commit.Author}, {Ago.Text(commit.At, DateTimeOffset.Now)}" : null));
        if (isMarked || isOver)
        {
            var chosen = IsLit(commit) ? Palette.Accent : palette.Selected;
            canvas.Frame.Fill(seen, isMarked ? chosen : palette.Hover);
        }

        var line = canvas.Scaled(1);
        canvas.Frame.Fill(Rectangle.Intersect(new Rectangle(row.X, row.Bottom - line, row.Width, line), _listArea), palette.Line);
        if (IsGraph && _request!.Search.Length == 0)
        {
            DrawLanes(canvas, _graph[index], row, IsLit(commit));
        }

        DrawPills(canvas, commit, row, textOnly: false);
    }

    private static void DrawLanes(Canvas canvas, GraphRow graph, Rectangle row, bool isLit)
    {
        var middle = row.Y + (row.Height / 2f);
        foreach (var line in graph.Above)
        {
            Draw(line, row.Top, middle);
        }

        foreach (var line in graph.Below)
        {
            Draw(line, middle, row.Bottom);
        }

        var radius = canvas.Scaled(DotRadius);
        var dot = new Rectangle((int)X(graph.Lane) - radius, (int)middle - radius, 2 * radius, 2 * radius);
        var color = isLit ? Palette.White : Palette.Lanes[graph.Color % Palette.Lanes.Count];
        canvas.RoundBox(dot, DotRadius, color, canvas.Palette.Background);

        // Those too far to the right share the last place.
        float X(int lane) => row.X + canvas.Scaled(LaneLeft + (Math.Min(lane, MaxLanes - 1) * LaneWidth));

        void Draw(GraphLine line, float top, float bottom)
        {
            var (from, to) = (X(line.From), X(line.To));
            Span<PointF> points = stackalloc PointF[CurveSteps + 1];
            var count = line.From == line.To ? 1 : CurveSteps;
            for (var i = 0; i <= count; i++)
            {
                var t = (float)i / count;
                // Straight up and down at both ends.
                points[i] = new PointF(from + ((to - from) * t * t * (3 - (2 * t))), top + ((bottom - top) * t));
            }

            Strokes.Draw(canvas.Frame.Pixels(), canvas.Frame.Size.Width, canvas.Clip!.Value, points[..(count + 1)], LineWidth * canvas.Scaled(1), Palette.Lanes[line.Color % Palette.Lanes.Count]);
        }
    }

    // Branches, tags and the mark of what was not pushed, from the right. Returns where they begin.
    private int DrawPills(Canvas canvas, Commit commit, Rectangle row, bool textOnly)
    {
        var (palette, isLit) = (canvas.Palette, IsLit(commit));
        var (back, front) = isLit ? (Palette.White, Palette.Dark.Background) : (palette.CommitBadge, palette.Text);
        var right = row.Right - canvas.Scaled(15);
        var limit = row.X + (row.Width / 2);
        if (IsUnpushed(commit) || commit.Tags.Any(actions.NewTags().Contains))
        {
            var pill = Pill(26);
            if (!textOnly)
            {
                canvas.Icon(Icons.ArrowUp, pill, front, 12);
            }
        }

        foreach (var name in commit.Tags.Concat(IsGraph ? commit.Branches : []))
        {
            var room = Math.Min(canvas.Fonts.Text.Measure(name) + 1, right - limit - canvas.Scaled(2 * 5));
            if (room < canvas.Scaled(20))
            {
                break;
            }

            var pill = new Rectangle(right - room - canvas.Scaled(10), row.Y + ((row.Height - canvas.Scaled(PillHeight)) / 2), room + canvas.Scaled(10), canvas.Scaled(PillHeight));
            Fill(pill);
            if (textOnly)
            {
                canvas.Fonts.Text.Draw(canvas.Dc, name, Rectangle.Inflate(pill, -canvas.Scaled(5), 0), front, DRAW_TEXT_FORMAT.DT_LEFT);
            }

            right = pill.Left - canvas.Scaled(5);
        }

        return right;

        Rectangle Pill(int width)
        {
            var pill = new Rectangle(right - canvas.Scaled(width), row.Y + ((row.Height - canvas.Scaled(PillHeight)) / 2), canvas.Scaled(width), canvas.Scaled(PillHeight));
            Fill(pill);
            right = pill.Left - canvas.Scaled(5);
            return pill;
        }

        void Fill(Rectangle pill)
        {
            if (!textOnly)
            {
                canvas.RoundBox(pill, PillHeight / 2f, back, back);
            }
        }
    }

    private void DrawText(Canvas canvas, int index, Rectangle row)
    {
        var (palette, commit) = (canvas.Palette, _commits[index]);
        var isLit = IsLit(commit);
        var right = DrawPills(canvas, commit, row, textOnly: true);
        var isGraphRow = IsGraph && _request!.Search.Length == 0;
        var left = row.X + canvas.Scaled(isGraphRow ? LaneLeft + (Math.Min(_graph[index].Lanes, MaxLanes) * LaneWidth) - 2 : Padding);
        var summary = IsGraph ? Rectangle.FromLTRB(left, row.Top, right, row.Bottom) : new Rectangle(left, row.Y + canvas.Scaled(5), right - left, canvas.Scaled(18));
        var quiet = isLit ? Palette.White : palette.SecondaryText;
        var text = commit.Summary.Length == 0 ? "Empty commit message" : commit.Summary;
        var isQuiet = commit.IsMerge || commit.Summary.Length == 0;
        var loud = isLit ? Palette.White : palette.Text;
        (commit.IsMerge ? canvas.Fonts.Italic : canvas.Fonts.Bold).Draw(canvas.Dc, text, summary, isQuiet ? quiet : loud, DRAW_TEXT_FORMAT.DT_LEFT);
        if (!IsGraph)
        {
            canvas.Fonts.Small.Draw(canvas.Dc, $"{commit.Author} • {Ago.Text(commit.At, DateTimeOffset.Now)}", summary with { Y = summary.Bottom + canvas.Scaled(2) }, quiet, DRAW_TEXT_FORMAT.DT_LEFT);
        }
    }

    private void DrawCommit(Canvas canvas, IReadOnlyList<Commit> selected, Rectangle area)
    {
        var (palette, line) = (canvas.Palette, canvas.Scaled(1));
        var commit = selected[0];
        var inner = Rectangle.Inflate(area, -canvas.Scaled(Padding), 0);
        var name = selected.Count == 1 ? commit.Summary : $"Showing changes from {selected.Count} commits";
        name = name.Length == 0 ? "Empty commit message" : name;
        // Up to four lines; after that only the tooltip has all of it.
        var titleWidth = inner.Width - canvas.Scaled(26);
        var needed = canvas.Fonts.Heading.HeightOf(name, titleWidth);
        var most = 4 * canvas.Fonts.Heading.LineHeight;
        var title = inner with { Height = canvas.Scaled(TitleHeight) + Math.Min(needed, most) - canvas.Fonts.Heading.LineHeight };
        // Read by now, and of these commits.
        var changes = Changes?.To == commit.Hash ? Changes : null;
        var message = selected.Count == 1 ? changes?.Message ?? string.Empty : string.Empty;
        var titleText = new Rectangle(title.X, title.Y + ((canvas.Scaled(TitleHeight) - canvas.Fonts.Heading.LineHeight) / 2), titleWidth, Math.Min(needed, most));
        _ = canvas.Area(new HotArea(titleText, Tip: needed > most ? name : null));
        canvas.Fonts.Heading.DrawLines(canvas.Dc, name, titleText, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        var bottom = DrawMessage(canvas, message, title, area.Height);
        DrawMeta(canvas, selected, changes, inner with { Y = bottom, Height = canvas.Scaled(MetaHeight) });
        var top = bottom + canvas.Scaled(MetaHeight);
        canvas.Fill(new Rectangle(area.X, top, area.Width, line), palette.Line);
        _filesArea = Rectangle.FromLTRB(area.Left, top + line, area.Left + canvas.Scaled(FilesWidth) - line, area.Bottom);
        canvas.Fill(new Rectangle(_filesArea.Right, _filesArea.Y, line, _filesArea.Height), palette.Line);
        if (Changes is not { } shown)
        {
            return;
        }

        var header = _filesArea with { Height = canvas.Scaled(FileHeader) };
        canvas.Fill(header, palette.Header);
        canvas.Fill(new Rectangle(area.X, header.Bottom - line, area.Width, line), palette.Line);
        canvas.Fonts.Text.Draw(canvas.Dc, CountOf(shown.Files.Count), Rectangle.Inflate(header, -canvas.Scaled(Padding), 0), palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        _filesArea = Rectangle.FromLTRB(_filesArea.Left, header.Bottom, _filesArea.Right, area.Bottom);
        DrawFiles(canvas, shown);
        if (SelectedFile is { } file)
        {
            var fileHeader = Rectangle.FromLTRB(_filesArea.Right + line, header.Top, area.Right, header.Bottom);
            ChangesView.DrawFileHeader(canvas, file, fileHeader);
            DiffArea = Rectangle.FromLTRB(fileHeader.Left, fileHeader.Bottom, area.Right, area.Bottom);
            Diff.Draw(canvas, DiffArea);
            _ = canvas.Area(new HotArea(DiffArea));
            canvas.ScrollTrack(Diff.Rows, DiffArea, actions.RedrawDiff);
        }
    }

    private static string CountOf(int files) => files switch
    {
        0 => "No files in commit",
        1 => "1 changed file",
        _ => $"{files} changed files",
    };

    // Returns where it ends.
    private int DrawMessage(Canvas canvas, string message, Rectangle title, int height)
    {
        if (message.Length == 0)
        {
            return title.Bottom - canvas.Scaled(4);
        }

        var padding = canvas.Scaled(5);
        var line = canvas.Scaled(MessageLine);
        var needed = canvas.Fonts.Code.HeightOf(message, title.Width - (2 * padding));
        var most = _isExpanded ? Math.Max(canvas.Scaled(MessageHeight), height / 2) : canvas.Scaled(MessageHeight);
        _messageArea = title with { Y = title.Bottom, Height = Math.Min(most, needed + (2 * padding)) };
        _description = Math.Clamp(_description, 0, Math.Max(0, (needed + (2 * padding) - _messageArea.Height + line - 1) / line));
        canvas.Fill(_messageArea, canvas.Palette.Header);
        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, _messageArea.Left, _messageArea.Top, _messageArea.Right, _messageArea.Bottom);
        canvas.Fonts.Code.DrawLines(canvas.Dc, message, new Rectangle(_messageArea.X + padding, _messageArea.Y + padding - (_description * line), _messageArea.Width - (2 * padding), needed + line), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        if (needed + (2 * padding) > canvas.Scaled(MessageHeight))
        {
            var side = canvas.Scaled(Icons.Side);
            var button = new Rectangle(title.Right - side, title.Y, side, title.Height);
            var isOver = canvas.Area(new HotArea(button, _ =>
            {
                _isExpanded = !_isExpanded;
                return null;
            }, Tip: _isExpanded ? "Show less" : "Show all of the message"));
            canvas.Icon(_isExpanded ? Icons.Up : Icons.Down, button, isOver ? canvas.Palette.Text : canvas.Palette.SecondaryText);
        }

        return _messageArea.Bottom;
    }

    private void DrawMeta(Canvas canvas, IReadOnlyList<Commit> selected, CommitChanges? changes, Rectangle row)
    {
        var (palette, font, commit) = (canvas.Palette, canvas.Fonts.Small, selected[0]);
        var right = row.Right;
        if (changes is { Files.Count: > 0 })
        {
            var (added, deleted) = ($"+{changes.Added}", $"-{changes.Deleted}");
            right -= font.Measure(deleted);
            font.Draw(canvas.Dc, deleted, row with { X = right, Width = font.Measure(deleted) + 1 }, palette.Removed, DRAW_TEXT_FORMAT.DT_LEFT);
            right -= font.Measure(added) + canvas.Scaled(5);
            font.Draw(canvas.Dc, added, row with { X = right, Width = font.Measure(added) + 1 }, palette.New, DRAW_TEXT_FORMAT.DT_LEFT);
        }

        if (selected.Count > 1)
        {
            font.Draw(canvas.Dc, string.Join(", ", selected.Select(c => c.Author).Distinct()), row with { Width = right - row.X - canvas.Scaled(Padding) }, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            return;
        }

        var side = canvas.Scaled(Icons.Side);
        var x = Write(row.X, commit.Author, $"{commit.Author} <{commit.Address}>\n{commit.At.LocalDateTime:yyyy-MM-dd HH:mm}") + canvas.Scaled(Padding);
        canvas.Icon(Icons.Commit, row with { X = x, Width = side }, palette.Text, 14);
        x = Write(x + side + canvas.Scaled(3), commit.ShortHash, commit.Hash) + canvas.Scaled(5);
        var copy = row with { X = x, Width = side };
        var isOver = canvas.Area(new HotArea(copy, _ =>
        {
            actions.Copy(commit.Hash);
            return null;
        }, Tip: "Copy the full SHA"));
        canvas.Icon(Icons.Folders, copy, isOver ? palette.Text : palette.SecondaryText, 12);
        if (commit.Tags.Count > 0)
        {
            x = copy.Right + canvas.Scaled(Padding);
            canvas.Icon(Icons.Tag, row with { X = x, Width = side }, palette.Text, 14);
            _ = Write(x + side + canvas.Scaled(3), string.Join(", ", commit.Tags), null);
        }

        int Write(int from, string text, string? tip)
        {
            var width = Math.Min(font.Measure(text) + 1, Math.Max(0, right - from - canvas.Scaled(Padding)));
            var at = row with { X = from, Width = width };
            font.Draw(canvas.Dc, text, at, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            _ = tip != null && canvas.Area(new HotArea(at, Tip: tip));
            return at.Right;
        }
    }

    private void DrawFiles(Canvas canvas, CommitChanges changes)
    {
        var (palette, line) = (canvas.Palette, canvas.Scaled(1));
        Files.Layout(changes.Files.Count, canvas.Scaled(FileHeight), _filesArea.Height);
        var (first, last) = Files.Visible;
        canvas.Clip = _filesArea;
        for (var i = first; i <= last; i++)
        {
            var (index, file) = (i, changes.Files[i]);
            var row = RowOf(i);
            var seen = Rectangle.Intersect(row, _filesArea);
            var isOver = canvas.Area(new HotArea(seen, _ =>
            {
                Choose(index);
                return null;
            }, at =>
            {
                Choose(index);
                actions.Redraw();
                actions.ShowFileMenu(file, at);
            }, Tip: file.Path.Replace('/', '\\')));
            var isLit = i == _file && _isInFiles && _hasFocus;
            if (i == _file || isOver)
            {
                var chosen = isLit ? Palette.Accent : palette.Selected;
                canvas.Frame.Fill(seen, i == _file ? chosen : palette.Hover);
            }

            canvas.Frame.Fill(Rectangle.Intersect(new Rectangle(row.X, row.Bottom - line, row.Width, line), _filesArea), palette.Line);
            var side = canvas.Scaled(Icons.Side);
            var (icon, color) = ChangesView.MarkOf(palette, file.Kind);
            canvas.Icon(icon, new Rectangle(row.Right - canvas.Scaled(Padding) - side, row.Y, side, row.Height), isLit ? Palette.White : color);
        }

        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, _filesArea.Left, _filesArea.Top, _filesArea.Right, _filesArea.Bottom);
        for (var i = first; i <= last; i++)
        {
            var row = RowOf(i);
            var isLit = i == _file && _isInFiles && _hasFocus;
            ChangesView.DrawPath(canvas, changes.Files[i], Rectangle.FromLTRB(row.Left + canvas.Scaled(Padding), row.Top, row.Right - canvas.Scaled((2 * Padding) + Icons.Side), row.Bottom), isLit ? (Palette.White, Palette.White) : (palette.Text, palette.SecondaryText));
        }

        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        canvas.Clip = null;
        canvas.ScrollBar(Files, _filesArea, actions.Redraw);

        Rectangle RowOf(int row) => new(_filesArea.X, _filesArea.Y + Files.Top(row), _filesArea.Width, Files.RowHeight);

        void Choose(int index)
        {
            (_isInFiles, _hasFocus) = (true, true);
            if (index != _file)
            {
                _file = index;
                ReadFile();
            }
        }
    }
}