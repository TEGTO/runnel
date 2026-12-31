using Runnel.Changes;
using Runnel.Diff;
using Runnel.Git;
using Runnel.Native;
using Runnel.People;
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
    private const int TitleHeight = 34;
    private const int MetaHeight = 22;
    private const int MessageHeight = 80;
    private const int PillHeight = 16;
    private const int TagRadius = 6;
    // From here on the graph has room for the time.
    private const int LeastForTime = 360;
    private const int LaneWidth = 18;
    private const int LaneLeft = 8;
    private const int MaxLanes = 7;
    private const int DotRadius = 5;
    private const float LineWidth = 1.6f;
    private const int CurveSteps = 8;

    private Rectangle _listArea;
    private Rectangle _messageArea;
    // The first line of the message that is seen.
    // In pixels.
    private int _description;

    // The hash that was copied just now.
    public string? Copied { get; set; }
    // The hash of the commit whose whole message is shown.
    private string? _expanded;

    // For a frame in which nothing else has changed.
    public void DrawDiff(Canvas canvas, bool isScrolled) => _files.DrawDiff(canvas, isScrolled);

    public void DrawList(Canvas canvas)
    {
        canvas.Fill(_listArea, canvas.Palette.Background);
        DrawRows(canvas);
    }

    // Changes is the number of changed files, for the tab.
    public void Draw(Canvas canvas, Rectangle area, int sidebarWidth, int changes, bool isCovered)
    {
        var line = canvas.Scaled(1);
        var side = area with { Width = canvas.Scaled(sidebarWidth) - line };
        var tabs = side with { Height = canvas.Scaled(ViewTabs.Height) };
        ViewTabs.Draw(canvas, tabs, changes, isHistory: true, _actions.ChooseTab);
        var header = tabs with { Y = tabs.Bottom, Height = canvas.Scaled(HeaderHeight + (IsGraph ? BranchesHeight : 0)) };
        DrawHeader(canvas, header, isCovered);
        _listArea = Rectangle.FromLTRB(side.Left, header.Bottom, side.Right, side.Bottom);
        DrawRows(canvas);
        canvas.Fill(new Rectangle(side.Right, area.Top, line, area.Height), canvas.Palette.Line);
        _files.Hide();
        _messageArea = default;
        if (Selected is { Count: > 0 } selected)
        {
            DrawCommit(canvas, selected, Rectangle.FromLTRB(side.Right + line, area.Top, area.Right, area.Bottom));
            if (IsDragging)
            {
                // Nothing can be let go there.
                canvas.Dim(Rectangle.FromLTRB(side.Right + line, area.Top, area.Right, area.Bottom));
            }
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
            _ = canvas.Area(row, Toggle);
            canvas.Tick(row, "All branches", IsAllBranches ? TickState.On : TickState.Off, canvas.FocusStop(Toggle));

            void Toggle() => SetMode(IsGraph, !IsAllBranches);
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
        DrawPlace(canvas);
        canvas.ScrollBar(Rows, _listArea, () =>
        {
            ReadMore();
            _actions.Redraw();
        });
    }

    private Rectangle BoundsOf(int row) => new(_listArea.X, _listArea.Y + Rows.Top(row), _listArea.Width, Rows.RowHeight);

    // While commits are dragged only the one they would become a part of.
    private bool IsLit(Commit commit) => IsDragging ? _target >= 0 && _commits[_target].Hash == commit.Hash : _marked.Contains(commit.Hash) && _hasFocus && !_isInFiles;

    private void DrawBack(Canvas canvas, int index, Rectangle row)
    {
        var (palette, commit) = (canvas.Palette, _commits[index]);
        var seen = Rectangle.Intersect(row, _listArea);
        var isMarked = _marked.Contains(commit.Hash);
        // Known only once the marks at the right are drawn.
        var summary = Rectangle.Empty;
        _ = canvas.Area(new HotArea(seen, at => Grab(index, at, canvas.Scaled(DragDistance)), at =>
        {
            if (!_marked.Contains(commit.Hash))
            {
                Click(index);
            }

            _actions.Redraw();
            _actions.ShowMenu(at);
        })
        {
            TipAt = at => TipIn(at)?.Tip,
            MadeByAt = at => PeopleArea(canvas, commit, row).Contains(at) ? new MadeBy(commit.People, commit.At) : null,
            TipFor = at => TipIn(at)?.Place ?? seen,
            Part = at => TipIn(at) is { } tip ? tip.Place.X + 1 : 0,
            Drop = at => Release(index, at),
        });
        if (IsLit(commit))
        {
            canvas.Frame.Fill(seen, Palette.Accent);
        }
        else if (isMarked)
        {
            canvas.Frame.Fill(seen, palette.Selected);
        }

        var line = canvas.Scaled(1);
        canvas.Frame.Fill(Rectangle.Intersect(new Rectangle(row.X, row.Bottom - line, row.Width, line), _listArea), palette.Line);
        if (IsGraph && _request!.Search.Length == 0)
        {
            DrawLanes(canvas, _graph[index], row, IsLit(commit));
        }

        var right = DrawPills(canvas, index, row, textOnly: false);
        summary = SummaryIn(canvas, index, row, right);
        DrawSummary(canvas, commit, summary, textOnly: false);
        if (!IsGraph)
        {
            Avatars.DrawStack(canvas, commit.People, PeopleIn(canvas, row), textOnly: false);
        }

        (string Tip, Rectangle Place)? TipIn(Point at)
        {
            if (PushMark(canvas, commit, row) is { } mark && mark.Contains(at))
            {
                return (IsUnpushed(commit) ? "This commit has not been pushed to the remote repository" : $"This commit has {Tags(commit.Tags.Count(_actions.NewTags().Contains))} to push", mark);
            }

            var people = PeopleArea(canvas, commit, row);
            if (people.Contains(at))
            {
                return (string.Empty, people);
            }

            // Their names may be cut, or only their colours be there.
            var pills = Rectangle.FromLTRB(summary.Right, row.Top, people.Left, row.Bottom);
            if (IsGraph && pills.Contains(at) && commit.Tags.Count + commit.Branches.Count > 0)
            {
                return (string.Join('\n', commit.Branches.Concat(commit.Tags)), pills);
            }

            return summary.Contains(at) && canvas.Fonts.Bold.Measure(commit.Summary) > summary.Width ? (commit.Summary, summary) : null;
        }
    }

    private static string Tags(int count) => count == 1 ? "1 tag" : $"{count} tags";

    private Rectangle? PushMark(Canvas canvas, Commit commit, Rectangle row) => IsUnpushed(commit) || commit.Tags.Any(_actions.NewTags().Contains)
        ? new Rectangle(row.Right - canvas.Scaled(15 + 26), row.Y + ((row.Height - canvas.Scaled(PillHeight)) / 2), canvas.Scaled(26), canvas.Scaled(PillHeight))
        : null;

    // With the names and the time, where they are written: all of it is about the same.
    private Rectangle PeopleArea(Canvas canvas, Commit commit, Rectangle row)
    {
        var (width, side) = (canvas.Scaled(Avatars.WidthOf(commit.People.Count)), canvas.Scaled(Avatars.Side));
        if (!IsGraph)
        {
            return new Rectangle(PeopleIn(canvas, row), new Size(width + canvas.Fonts.Small.Measure(LineOf(commit)), side));
        }

        width += row.Width > canvas.Scaled(LeastForTime) ? canvas.Fonts.Small.Measure(Ago.Text(commit.At, DateTimeOffset.Now)) + 1 + canvas.Scaled(5) : 0;
        var right = PushMark(canvas, commit, row)?.Left - canvas.Scaled(5) ?? row.Right - canvas.Scaled(15);
        return new Rectangle(right - width, row.Y + ((row.Height - side) / 2), width, side);
    }

    private Rectangle SummaryIn(Canvas canvas, int index, Rectangle row, int right)
    {
        var isGraphRow = IsGraph && _request!.Search.Length == 0;
        var left = row.X + canvas.Scaled(isGraphRow ? LaneLeft + (Math.Min(_graph[index].Lanes, MaxLanes) * LaneWidth) - 2 : Padding);
        return IsGraph ? Rectangle.FromLTRB(left, row.Top, right, row.Bottom) : new Rectangle(left, row.Y + canvas.Scaled(5), right - left, canvas.Scaled(18));
    }

    private void DrawSummary(Canvas canvas, Commit commit, Rectangle place, bool textOnly)
    {
        var (palette, fonts, isLit) = (canvas.Palette, canvas.Fonts, IsLit(commit));
        var quiet = isLit ? Palette.White : palette.SecondaryText;
        var loud = isLit ? Palette.White : palette.Text;
        var font = commit.IsMerge ? fonts.Italic : fonts.Bold;
        if (CommitTitle.Parse(commit.Summary) is not { } title)
        {
            if (textOnly)
            {
                var isEmpty = commit.Summary.Length == 0;
                font.Draw(canvas.Dc, isEmpty ? "Empty commit message" : commit.Summary, place, isEmpty || commit.IsMerge ? quiet : loud, DRAW_TEXT_FORMAT.DT_LEFT);
            }

            return;
        }

        var gap = canvas.Scaled(5);
        Write(title.Before.TrimEnd(), fonts.Text, commit.IsMerge ? quiet : loud);
        var width = fonts.SmallBold.Measure(title.Label) + (2 * gap);
        var badge = Rectangle.Intersect(new Rectangle(place.X, place.Y + ((place.Height - canvas.Scaled(PillHeight)) / 2), width, canvas.Scaled(PillHeight)), place);
        var (back, front) = title.Colors ?? (palette.CommitBadge, palette.Text);
        if (textOnly)
        {
            fonts.SmallBold.Draw(canvas.Dc, title.Label, badge with { X = badge.X + gap, Width = Math.Max(0, badge.Width - gap) }, front, DRAW_TEXT_FORMAT.DT_LEFT);
        }
        else if (badge.Width > 0)
        {
            canvas.RoundBox(badge, TagRadius, back, back);
        }

        Skip(width + gap);
        Write(title.Scope ?? string.Empty, fonts.Text, quiet);
        if (textOnly && place.Width > 0)
        {
            font.Draw(canvas.Dc, title.Text, place, commit.IsMerge ? quiet : loud, DRAW_TEXT_FORMAT.DT_LEFT);
        }

        void Write(string text, TextPainter painter, uint color)
        {
            if (text.Length > 0)
            {
                if (textOnly && place.Width > 0)
                {
                    painter.Draw(canvas.Dc, text, place, color, DRAW_TEXT_FORMAT.DT_LEFT);
                }

                Skip(painter.Measure(text) + gap);
            }
        }

        void Skip(int by) => place = Rectangle.FromLTRB(Math.Min(place.X + by, place.Right), place.Top, place.Right, place.Bottom);
    }

    private static string LineOf(Commit commit) => $"{Avatars.Names(commit.People)} • {Ago.Text(commit.At, DateTimeOffset.Now)}";

    // Beside the time, in the list.
    private static Point PeopleIn(Canvas canvas, Rectangle row) => new(row.X + canvas.Scaled(Padding), row.Y + canvas.Scaled(26));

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

    // Branches, tags, the authors in the graph and the mark of what was not pushed, from the right. Returns where they begin.
    private int DrawPills(Canvas canvas, int index, Rectangle row, bool textOnly)
    {
        var commit = _commits[index];
        var (palette, isLit) = (canvas.Palette, IsLit(commit));
        var (back, front) = (palette.CommitBadge, palette.Text);
        if (isLit)
        {
            (back, front) = (Palette.White, Palette.Dark.Background);
        }
        else if (_marked.Contains(commit.Hash))
        {
            back = palette.SelectedBadge;
        }

        var right = row.Right - canvas.Scaled(15);
        var limit = row.X + (row.Width / 2);
        if (PushMark(canvas, commit, row) is { } mark)
        {
            Fill(mark, PillHeight / 2f);
            right = mark.Left - canvas.Scaled(5);
            if (!textOnly)
            {
                canvas.Icon(Icons.ArrowUp, mark, front, 12);
            }
        }

        if (IsGraph)
        {
            var width = canvas.Scaled(Avatars.WidthOf(commit.People.Count));
            Avatars.DrawStack(canvas, commit.People, new Point(right - width, row.Y + ((row.Height - canvas.Scaled(Avatars.Side)) / 2)), textOnly);
            right -= width + canvas.Scaled(5);
            if (row.Width > canvas.Scaled(LeastForTime))
            {
                var time = Ago.Text(commit.At, DateTimeOffset.Now);
                var left = right - canvas.Fonts.Small.Measure(time) - 1;
                if (textOnly)
                {
                    canvas.Fonts.Small.Draw(canvas.Dc, time, row with { X = left, Width = right - left }, isLit ? Palette.White : palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
                }

                right = left - canvas.Scaled(5);
            }
        }
        else if (commit.Tags.Count > 1)
        {
            // The others are only hinted at behind the first one.
            Fill(new Rectangle(right - canvas.Scaled(10), row.Y + ((row.Height - canvas.Scaled(PillHeight)) / 2), canvas.Scaled(10), canvas.Scaled(PillHeight)), TagRadius);
            right -= canvas.Scaled(3);
        }

        List<string> names = IsGraph ? [.. commit.Tags, .. commit.Branches] : [.. commit.Tags.Take(1)];
        var head = _actions.Branch();
        var least = canvas.Scaled(20);
        var lane = IsGraph ? Palette.Lanes[_graph[index].Color % Palette.Lanes.Count] : 0;
        // The title comes first: then other branches are only their colour, and all tags but one an icon.
        var isTight = IsGraph && names.Sum(n => canvas.Fonts.Small.Measure(n) + canvas.Scaled((3 * 5) + 9)) > right - Math.Max(limit, SummaryIn(canvas, index, row, right).Left + canvas.Fonts.Bold.Measure(commit.Summary));
        for (var i = 0; i < names.Count; i++)
        {
            var name = names[i];
            var isBranch = IsGraph && i >= commit.Tags.Count;
            if (isTight && (isBranch ? name != head : i > 0))
            {
                if (isBranch || i == 1)
                {
                    var small = new Rectangle(right - canvas.Scaled(17), row.Y + ((row.Height - canvas.Scaled(PillHeight)) / 2), canvas.Scaled(17), canvas.Scaled(PillHeight));
                    if (small.Left < limit)
                    {
                        break;
                    }

                    Fill(small, TagRadius);
                    DrawSmall(small, isBranch);
                    right = small.Left - canvas.Scaled(5);
                }

                continue;
            }

            var font = isBranch && name == head ? canvas.Fonts.SmallBold : canvas.Fonts.Small;
            // The colour of its line, and a triangle for the current one.
            var before = canvas.Scaled((isBranch ? 9 : 0) + (isBranch && name == head ? 9 : 0));
            var needed = font.Measure(name) + 1 + before;
            var free = right - limit - canvas.Scaled(2 * 5);
            // A long name leaves some for the next one, unless nothing readable would be left of it.
            var next = i + 1 < names.Count ? Math.Min(canvas.Fonts.Small.Measure(names[i + 1]) + 1, least) + canvas.Scaled(3 * 5) : 0;
            var room = Math.Min(needed, free - next >= Math.Min(needed, least) ? free - next : free);
            // Nothing can be read of a name cut to less, but "v1" fits as it is.
            if (room < Math.Min(needed, least))
            {
                break;
            }

            var pill = new Rectangle(right - room - canvas.Scaled(10), row.Y + ((row.Height - canvas.Scaled(PillHeight)) / 2), room + canvas.Scaled(10), canvas.Scaled(PillHeight));
            if (!IsGraph && commit.Tags.Count > 1 && !textOnly)
            {
                var around = _marked.Contains(commit.Hash) ? palette.Selected : palette.Background;
                canvas.RoundBox(pill with { Width = pill.Width + canvas.Scaled(1) }, TagRadius, around, around);
            }

            Fill(pill, TagRadius);
            if (isBranch && !textOnly)
            {
                DrawBranchMark(canvas, pill, lane, name == head ? front : null);
            }

            if (textOnly)
            {
                font.Draw(canvas.Dc, name, Rectangle.FromLTRB(pill.Left + canvas.Scaled(5) + before, pill.Top, pill.Right - canvas.Scaled(5), pill.Bottom), front, DRAW_TEXT_FORMAT.DT_LEFT);
            }

            right = pill.Left - canvas.Scaled(5);
        }

        return right;

        void DrawSmall(Rectangle pill, bool isBranch)
        {
            if (textOnly)
            {
                return;
            }

            if (isBranch)
            {
                DrawBranchMark(canvas, pill, lane, null);
            }
            else
            {
                canvas.Icon(Icons.Tag, pill, front, 11);
            }
        }

        void Fill(Rectangle pill, float radius)
        {
            if (!textOnly)
            {
                canvas.RoundBox(pill, radius, back, back);
            }
        }
    }

    // Current is the colour of the triangle.
    private static void DrawBranchMark(Canvas canvas, Rectangle pill, uint lane, uint? current)
    {
        var side = canvas.Scaled(7);
        var square = new Rectangle(pill.X + canvas.Scaled(5), pill.Y + ((pill.Height - side) / 2), side, side);
        canvas.Frame.Fill(Rectangle.Intersect(square, canvas.Clip ?? square), lane);
        if (current is { } color)
        {
            canvas.Icon(Icons.ClosedGroup, new Rectangle(square.Right + canvas.Scaled(2), pill.Y, side, pill.Height), color, 14);
        }
    }

    private void DrawText(Canvas canvas, int index, Rectangle row)
    {
        var (palette, commit) = (canvas.Palette, _commits[index]);
        var isLit = IsLit(commit);
        var right = DrawPills(canvas, index, row, textOnly: true);
        var quiet = _marked.Contains(commit.Hash) ? palette.Text : palette.SecondaryText;
        quiet = isLit ? Palette.White : quiet;
        DrawSummary(canvas, commit, SummaryIn(canvas, index, row, right), textOnly: true);
        if (!IsGraph)
        {
            var people = PeopleIn(canvas, row);
            Avatars.DrawStack(canvas, commit.People, people, textOnly: true);
            var line = Rectangle.FromLTRB(people.X + canvas.Scaled(Avatars.WidthOf(commit.People.Count)), people.Y, right, people.Y + canvas.Scaled(Avatars.Side));
            canvas.Fonts.Small.Draw(canvas.Dc, LineOf(commit), line, quiet, DRAW_TEXT_FORMAT.DT_LEFT);
        }
    }

    private void DrawCommit(Canvas canvas, IReadOnlyList<Commit> selected, Rectangle area)
    {
        var palette = canvas.Palette;
        var commit = selected[0];
        var inner = Rectangle.Inflate(area, -canvas.Scaled(Padding), 0);
        var name = selected.Count == 1 ? commit.Summary : $"Showing changes from {selected.Count} commits";
        var isEmpty = name.Length == 0;
        name = isEmpty ? "Empty commit message" : name;
        if (_expanded != null && _expanded != commit.Hash)
        {
            _expanded = null;
        }
        // Up to four lines; after that only the tooltip has all of it.
        var titleWidth = inner.Width - canvas.Scaled(26);
        var needed = canvas.Fonts.Heading.HeightOf(name, titleWidth);
        var most = 4 * canvas.Fonts.Heading.Pitch;
        var title = inner with { Height = canvas.Scaled(TitleHeight) + Math.Min(needed, most) - canvas.Fonts.Heading.Pitch };
        // Read by now, and of these commits.
        var changes = Changes?.To == commit.Hash ? Changes : null;
        var message = selected.Count == 1 ? changes?.Message ?? string.Empty : string.Empty;
        var titleText = new Rectangle(title.X, title.Y + canvas.Scaled(1) + ((canvas.Scaled(TitleHeight) - canvas.Fonts.Heading.Pitch) / 2), titleWidth, Math.Min(needed, most));
        _ = canvas.Area(new HotArea(titleText, Tip: needed > most ? name : null));
        canvas.Fonts.Heading.DrawLines(canvas.Dc, name, titleText, isEmpty ? palette.SecondaryText : palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        // The button that shows all of the message is right behind it.
        var behind = Math.Min(titleText.Right, titleText.X + canvas.Fonts.Heading.Measure(name) + canvas.Scaled(10));
        var bottom = DrawMessage(canvas, (message, commit.Hash), title, behind, area.Height);
        // Of several there is nothing to tell but what they changed.
        var isSingle = selected.Count == 1;
        DrawMeta(canvas, selected, changes, isSingle ? inner with { Y = bottom, Height = canvas.Scaled(MetaHeight) } : title);
        var top = isSingle ? bottom + canvas.Scaled(MetaHeight) : title.Bottom;
        _files.Draw(canvas, Rectangle.FromLTRB(area.Left, top, area.Right, area.Bottom), _isInFiles && _hasFocus);
    }

    // Returns where it ends.
    private int DrawMessage(Canvas canvas, (string Text, string Hash) of, Rectangle title, int behind, int height)
    {
        var message = of.Text;
        if (message.Length == 0)
        {
            return title.Bottom + canvas.Scaled(1);
        }

        var padding = canvas.Scaled(5);
        var needed = canvas.Fonts.Code.HeightOf(message, title.Width - (2 * padding));
        var isExpanded = _expanded == of.Hash;
        var most = isExpanded ? Math.Max(canvas.Scaled(MessageHeight), height / 2) : canvas.Scaled(MessageHeight);
        _messageArea = title with { Y = title.Bottom, Height = Math.Min(most, needed + (2 * padding)) };
        _description = Math.Clamp(_description, 0, Math.Max(0, needed + (2 * padding) - _messageArea.Height));
        canvas.Fill(_messageArea, canvas.Palette.Header);
        _ = PInvoke.SaveDC(canvas.Dc);
        _ = PInvoke.IntersectClipRect(canvas.Dc, _messageArea.Left, _messageArea.Top, _messageArea.Right, _messageArea.Bottom);
        canvas.Fonts.Code.DrawLines(canvas.Dc, message, new Rectangle(_messageArea.X + padding, _messageArea.Y + padding - _description, _messageArea.Width - (2 * padding), needed), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        _ = PInvoke.RestoreDC(canvas.Dc, -1);
        if (needed + (2 * padding) > canvas.Scaled(MessageHeight))
        {
            var side = canvas.Scaled(Icons.Side);
            var button = new Rectangle(behind, title.Y, side, canvas.Scaled(TitleHeight));
            canvas.FocusStop(button, Expand);
            _ = canvas.Area(new HotArea(button, _ =>
            {
                Expand();
                return null;
            }, Tip: isExpanded ? "Collapse" : "Expand"));
            canvas.Icon(isExpanded ? Icons.Fold : Icons.Unfold, button, canvas.Palette.Text);
        }

        return _messageArea.Bottom + canvas.Scaled(5);

        void Expand() => _expanded = isExpanded ? null : of.Hash;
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
            return;
        }

        var side = canvas.Scaled(Icons.Side);
        var circles = new Point(row.X, row.Y + ((row.Height - canvas.Scaled(Avatars.Side)) / 2));
        Avatars.DrawStack(canvas, commit.People, circles, textOnly: false);
        Avatars.DrawStack(canvas, commit.People, circles, textOnly: true);
        var x = Write(row.X + canvas.Scaled(Avatars.WidthOf(commit.People.Count)), Avatars.Names(commit.People), null);
        _ = canvas.Area(new HotArea(row with { Width = x - row.X }) { MadeByAt = _ => new MadeBy(commit.People, commit.At) });
        x += canvas.Scaled(Padding);
        canvas.Icon(Icons.Commit, row with { X = x, Width = side }, palette.Text, 14);
        x = Write(x + side + canvas.Scaled(3), commit.ShortHash, commit.Hash) + canvas.Scaled(5);
        var copy = row with { X = x, Width = side };
        var button = copy with { Y = copy.Y + ((copy.Height - side) / 2), Height = side };
        canvas.FocusStop(button, () => _actions.Copy(commit.Hash, button));
        var isOver = canvas.Area(new HotArea(button, _ =>
        {
            _actions.Copy(commit.Hash, button);
            return null;
        }, Tip: Copied == commit.Hash ? "Copied!" : "Copy the full SHA"));
        canvas.Icon(Copied == commit.Hash ? Icons.Tick : Icons.Folders, copy, isOver ? palette.SecondaryText : palette.Text, 12);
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
}