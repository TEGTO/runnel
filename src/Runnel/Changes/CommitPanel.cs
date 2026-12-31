using Runnel.Diff;
using Runnel.Git;
using Runnel.People;
using Runnel.Window;
using System.Drawing;
using System.Globalization;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Changes;

internal sealed record CommitActions(Action Commit, Action Undo, Action Redraw, Action AddCoAuthor)
{
    public Func<string, bool> IsTagged { get; init; } = _ => false;

    public Func<bool> IsAddingCoAuthor { get; init; } = () => false;

    public Func<bool> WarnsOfLongSummary { get; init; } = () => true;

    public Action<Rectangle> ShowAuthor { get; init; } = _ => { };
}

// What was typed for a commit. CoAuthors has a line for each.
internal sealed record Draft(string Summary, string Description, string CoAuthors = "")
{
    public static Draft Empty { get; } = new(string.Empty, string.Empty);

    public IReadOnlyList<Person> People => [.. CoAuthors.Split('\n').Select(Person.Parse).OfType<Person>()];

    // Their lines stand at the end of a message.
    public static Draft Of(LastCommit commit)
    {
        var (text, people) = Trailers.Split(commit.Description);
        return new Draft(commit.Summary, text, string.Join('\n', people));
    }
}

// What the panel is drawn for. Only is the file when it is the only one. Last is the commit the branch is at.
internal sealed record CommitState(int Count, ChangedFile? Only, string? Branch, LastCommit? Last, bool IsBusy, bool IsCommitting = false);

// The message and the button below the list, and the last commit with Undo. Sizes are for 96 dpi.
internal sealed class CommitPanel(HWND window, Func<int, bool> key, CommitActions actions) : IDisposable
{
    private const int LongSummary = 72;
    private const int Padding = 10;
    private const int TextPadding = 5;
    private const int FieldHeight = 25;
    private const int DescriptionHeight = 118;
    private const int ButtonHeight = 25;
    private const int BarHeight = 32;
    private const int ChipHeight = 19;
    private const int ChipRow = 22;
    // Above the first row and below the last, so that one is as high as any field.
    private const int ChipEdge = 3;
    private const int NewWidth = 100;
    // More would leave no room for the list of files.
    private const int MaxChipRows = 4;
    private const string ChipsLabel = "Co-Authors";
    private const int Height = 1 + (5 * Padding) + FieldHeight + DescriptionHeight + ButtonHeight - Padding;
    private const int UndoHeight = 44;
    private const int UndoWidth = 40;
    private const int SmallLine = 16;
    private const int LineStep = 30;

    private CommitState _state = new(0, null, null, null, IsBusy: false);
    private Draft _beforeAmend = Draft.Empty;
    private string? _amended;
    private bool _isWithCoAuthors;
    // Not enough for a line yet.
    private int _scrolled;

    public InlineEdit Summary { get; } = new(window, "Summary (required)", key);

    public InlineEdit Description { get; } = new(window, "Description", key, isMultiLine: true);

    // Who commits here, as far as Git knows.
    public Person? Author { get; set; }

    public IReadOnlyList<Person> CoAuthors { get; private set; } = [];

    public Rectangle DescriptionPlace { get; private set; }

    // Where the next co-author is typed.
    public Rectangle CoAuthorPlace { get; private set; }

    public bool IsAmending => _amended != null;

    // What was typed for the next commit.
    public Draft Draft => IsAmending ? _beforeAmend : new Draft(Summary.Text, Description.Text, string.Join('\n', CoAuthors));

    public string Message => Trailers.Append(Description.Text.Trim().Length == 0 ? UsedSummary : $"{UsedSummary}\n\n{Description.Text}", CoAuthors);

    public bool CanCommit => !_state.IsBusy && (_state.Count > 0 || IsAmending) && UsedSummary.Length > 0;

    private string UsedSummary => Summary.Text.Trim() is { Length: > 0 } typed ? typed : Suggested ?? string.Empty;

    // Used when nothing is typed.
    private string? Suggested
    {
        get
        {
            if (IsAmending || _state is not { Count: 1, Only: { } file })
            {
                return null;
            }

            var verb = file.Kind switch
            {
                ChangeKind.New => "Create",
                ChangeKind.Deleted => "Delete",
                _ => "Update",
            };
            return $"{verb} {Path.GetFileName(file.Path.TrimEnd('/'))}";
        }
    }

    public void Load(Draft draft)
    {
        _amended = null;
        (Summary.Text, Description.Text, CoAuthors) = (draft.Summary, draft.Description, draft.People);
        _isWithCoAuthors = CoAuthors.Count > 0;
    }

    public void AddCoAuthors(IEnumerable<Person> people)
    {
        CoAuthors = Trailers.Distinct(CoAuthors.Concat(people));
        _isWithCoAuthors |= CoAuthors.Count > 0;
        actions.Redraw();
    }

    public void ShowCoAuthors() => _isWithCoAuthors = true;

    public void StartAmend(LastCommit commit)
    {
        var draft = Draft;
        Load(Draft.Of(commit));
        (_beforeAmend, _amended) = (draft, commit.Hash);
    }

    public void StopAmend()
    {
        if (IsAmending)
        {
            Load(_beforeAmend);
        }
    }

    // The message of a commit that was undone. What was typed since then is not lost.
    public void BringBack(LastCommit commit)
    {
        StopAmend();
        var typed = string.Join("\n\n", new[] { Summary.Text.Trim(), Description.Text.Trim() }.Where(t => t.Length > 0));
        var others = CoAuthors;
        Load(Draft.Of(commit));
        AddCoAuthors(others);
        Description.Text = string.Join("\n\n", new[] { Description.Text, typed }.Where(t => t.Length > 0));
    }

    public void Update(CommitState state)
    {
        _state = state;
        if (IsAmending && state.Last != null && state.Last.Hash != _amended)
        {
            StopAmend();
        }

        Summary.Hint = Suggested ?? "Summary (required)";
    }

    public int HeightFor(Canvas canvas, int width) => canvas.Scaled(Height) + HeightOfChips(canvas, width - (2 * canvas.Scaled(Padding))) + (CanUndo ? canvas.Scaled(UndoHeight) : 0);

    private bool CanUndo => _state.Last is { IsPushed: false, IsMerge: false } last && !IsAmending && !actions.IsTagged(last.Hash);

    // While something lies over the window the edit boxes of Windows would be on top of it, so their text is drawn instead.
    public void Draw(Canvas canvas, Rectangle bounds, bool isCovered)
    {
        var palette = canvas.Palette;
        var line = canvas.Scaled(1);
        var padding = canvas.Scaled(Padding);
        canvas.Fill(bounds, palette.Header);
        canvas.Fill(bounds with { Height = line }, palette.Line);
        var inner = Rectangle.FromLTRB(bounds.Left + padding, bounds.Top + line + padding, bounds.Right - padding, bounds.Bottom);
        var summary = inner with { Height = canvas.Scaled(FieldHeight) };
        var circle = summary with { Width = summary.Height };
        if (Author != null)
        {
            Avatars.Draw(canvas, Author, circle);
            _ = canvas.Released(circle, () => actions.ShowAuthor(circle), "View commit author information", isLink: true);
            summary = Rectangle.FromLTRB(circle.Right + (padding / 2), summary.Top, summary.Right, summary.Bottom);
        }

        DrawSummary(canvas, summary, isCovered);
        var description = new Rectangle(inner.X, inner.Y + canvas.Scaled(FieldHeight) + padding, inner.Width, canvas.Scaled(DescriptionHeight));
        DescriptionPlace = description;
        var chips = HeightOfChips(canvas, inner.Width);
        if (chips > 0)
        {
            // Hangs below the description, which covers its upper corners.
            canvas.Field(Rectangle.FromLTRB(inner.Left, description.Bottom - padding, inner.Right, description.Bottom + chips), actions.IsAddingCoAuthor());
        }

        canvas.Field(description, Description.HasFocus && !isCovered);
        _ = canvas.Area(description, Description.Return);
        var bar = Rectangle.FromLTRB(description.Left, description.Bottom - canvas.Scaled(BarHeight), description.Right, description.Bottom);
        Description.Place(Rectangle.FromLTRB(description.Left + (padding / 2) + line, description.Top + (padding / 2), description.Right - (padding / 2), bar.Top), canvas.Fonts.Text);
        Description.Show(canvas, isCovered);
        (Summary.IsReadOnly, Description.IsReadOnly) = (_state.IsCommitting && _state.IsBusy, _state.IsCommitting && _state.IsBusy);
        if (Description.Seen is var (from, share))
        {
            var track = Rectangle.FromLTRB(description.Right - canvas.Scaled(5), description.Top + (padding / 2), description.Right - canvas.Scaled(1), bar.Top);
            canvas.RoundBox(new Rectangle(track.X, track.Y + (int)(track.Height * from), canvas.Scaled(4), (int)(track.Height * share)), 2, palette.Thumb, palette.Thumb);
        }

        DrawToggle(canvas, bar);
        DrawChips(canvas, new Rectangle(inner.X, description.Bottom, inner.Width, chips));
        DrawButton(canvas, new Rectangle(inner.X, description.Bottom + chips + padding, inner.Width, canvas.Scaled(ButtonHeight)));
        // After the button, so that Tab still goes there from the message. Also before the author is known: a stop that comes later would move the focus from the ones behind it.
        canvas.FocusStop(circle, () => actions.ShowAuthor(circle));
        if (CanUndo)
        {
            DrawUndo(canvas, bounds with { Y = bounds.Top + canvas.Scaled(Height) + chips, Height = canvas.Scaled(UndoHeight) }, _state.Last!);
        }
    }

    // Returns that not only the diff has moved.
    public bool ScrollDescription(int pixels)
    {
        // Whole lines only, which is what an edit box can do.
        _scrolled += pixels;
        var lines = _scrolled / LineStep;
        _scrolled -= lines * LineStep;
        Description.ScrollLines(lines);
        return false;
    }

    public void Dispose()
    {
        Summary.Dispose();
        Description.Dispose();
    }

    // As in Desktop Plus: opens the field for them, or takes it away with all of them.
    private void DrawToggle(Canvas canvas, Rectangle bar)
    {
        var isOn = _isWithCoAuthors;
        var button = new Rectangle(bar.X + canvas.Scaled(7), bar.Y + canvas.Scaled(6), canvas.Scaled(22), canvas.Scaled(20));
        var press = isOn ? RemoveAll : actions.AddCoAuthor;
        canvas.FocusStop(button, press);
        var isOver = canvas.Area(new HotArea(button, _ =>
        {
            press();
            return null;
        }, Tip: isOn ? "Remove co-authors" : "Add co-authors"));
        var (rest, over) = isOn ? (canvas.Palette.Link, canvas.Palette.LinkHover) : (canvas.Palette.SecondaryText, canvas.Palette.Text);
        canvas.Icon(Icons.AddPerson, button, isOver ? over : rest);

        void RemoveAll()
        {
            (CoAuthors, _isWithCoAuthors) = ([], false);
            actions.Redraw();
        }
    }

    private int HeightOfChips(Canvas canvas, int width) => !_isWithCoAuthors ? 0 : PlaceChips(canvas, new Rectangle(0, 0, width, 0))[^1].Bottom + canvas.Scaled(ChipEdge);

    // As many as fit, then how many more there are, if any, and at last the place for typing another one.
    private List<Rectangle> PlaceChips(Canvas canvas, Rectangle area)
    {
        var shown = CoAuthors.Count;
        var places = PlaceChips(canvas, area, shown);
        while (shown > 1 && places[^1].Top - places[0].Top >= MaxChipRows * canvas.Scaled(ChipRow))
        {
            places = PlaceChips(canvas, area, --shown);
        }

        return places;
    }

    private List<Rectangle> PlaceChips(Canvas canvas, Rectangle area, int shown)
    {
        var (gap, height) = (canvas.Scaled(4), canvas.Scaled(ChipHeight));
        var left = area.X + canvas.Scaled(TextPadding);
        var at = new Point(left + canvas.Fonts.Text.Measure(ChipsLabel) + (2 * gap), area.Y + canvas.Scaled(ChipEdge));
        var places = new List<Rectangle>();
        foreach (var wanted in CoAuthors.Take(shown).Select(p => canvas.Fonts.Text.Measure(p.Name) + canvas.Scaled(4 + Icons.Side)).Concat(shown < CoAuthors.Count ? [canvas.Fonts.Text.Measure(MoreText(CoAuthors.Count - shown))] : Array.Empty<int>()).Append(canvas.Scaled(NewWidth)))
        {
            var width = Math.Min(wanted, area.Right - left - gap);
            if (at.X + width > area.Right - gap)
            {
                at = new Point(left, at.Y + canvas.Scaled(ChipRow));
            }

            places.Add(new Rectangle(at.X, at.Y, width, height));
            at.X += width + gap;
        }

        places[^1] = places[^1] with { Width = area.Right - gap - places[^1].X };
        return places;
    }

    private static string MoreText(int count) => $"+{count} more";

    private void DrawChips(Canvas canvas, Rectangle area)
    {
        if (!_isWithCoAuthors)
        {
            return;
        }

        var palette = canvas.Palette;
        var places = PlaceChips(canvas, area);
        // First, so that the names keep their own.
        _ = canvas.Area(area, actions.AddCoAuthor);
        canvas.Fonts.Text.Draw(canvas.Dc, ChipsLabel, new Rectangle(area.X + canvas.Scaled(TextPadding), area.Y + canvas.Scaled(ChipEdge), area.Width, canvas.Scaled(ChipHeight)), palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        var shown = Math.Min(CoAuthors.Count, places.Count - 1);
        if (shown < CoAuthors.Count)
        {
            shown--;
            canvas.Fonts.Text.Draw(canvas.Dc, MoreText(CoAuthors.Count - shown), places[shown], palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
            _ = canvas.Area(new HotArea(places[shown], Tip: string.Join('\n', CoAuthors.Skip(shown))));
        }

        for (var i = 0; i < shown; i++)
        {
            var (person, chip) = (CoAuthors[i], places[i]);
            canvas.RoundBox(chip, 6, palette.Tip.Background, palette.Tip.Line);
            var cross = chip with { X = chip.Right - canvas.Scaled(Icons.Side), Width = canvas.Scaled(Icons.Side) };
            canvas.Fonts.Text.Draw(canvas.Dc, person.Name, Rectangle.FromLTRB(chip.Left + canvas.Scaled(3), chip.Top, cross.Left, chip.Bottom), palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            _ = canvas.Area(new HotArea(chip, Tip: person.ToString()));
            canvas.FocusStop(cross, Remove);
            _ = canvas.Area(new HotArea(cross, _ =>
            {
                Remove();
                return null;
            }, Tip: $"Remove {person.Name}"));
            canvas.Icon(Icons.Cross, cross, palette.Text, 12);

            void Remove()
            {
                CoAuthors = [.. CoAuthors.Where(p => p != person)];
                actions.Redraw();
            }
        }

        CoAuthorPlace = places[^1];
        canvas.FocusStop(CoAuthorPlace, actions.AddCoAuthor);
        if (!actions.IsAddingCoAuthor())
        {
            canvas.Fonts.Text.Draw(canvas.Dc, CoAuthorPopup.Hint, CoAuthorPlace, palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        }
    }

    private void DrawSummary(Canvas canvas, Rectangle box, bool isCovered)
    {
        canvas.Field(box, Summary.HasFocus && !isCovered);
        _ = canvas.Area(box, Summary.Return);
        var text = Rectangle.Inflate(box, -canvas.Scaled(TextPadding), 0);
        if (Summary.Text.Length > LongSummary && actions.WarnsOfLongSummary())
        {
            var hint = Rectangle.FromLTRB(box.Right - canvas.Scaled(Icons.Side + 3), box.Top, box.Right - canvas.Scaled(3), box.Bottom);
            _ = canvas.Area(new HotArea(hint, Tip: $"Summaries of more than {LongSummary} letters are cut off in many places.\nPut the details into the description."));
            canvas.Icon(Icons.Bulb, hint, canvas.Palette.Text, 14);
            text.Width = hint.Left - text.Left;
        }

        Summary.Place(text, canvas.Fonts.Text);
        Summary.Show(canvas, isCovered);
    }

    private void DrawButton(Canvas canvas, Rectangle bounds)
    {
        var files = _state.Count switch
        {
            0 => string.Empty,
            1 => "1 file ",
            _ => $"{_state.Count} files ",
        };
        var verb = _state.IsCommitting ? "Committing" : "Commit";
        var (text, branch) = (IsAmending, _state.Branch) switch
        {
            (true, _) => (_state.IsCommitting ? "Amending last commit" : "Amend last commit", null),
            (_, null) => ($"{verb} {files}".TrimEnd(), null),
            _ => ($"{verb} {files}to ", _state.Branch),
        };
        if (CanCommit)
        {
            canvas.FocusStop(bounds, actions.Commit);
        }

        canvas.Button(bounds, text, canvas.Palette.Primary, () =>
        {
            if (CanCommit)
            {
                actions.Commit();
            }
        }, _state.IsCommitting && _state.IsBusy ? Icons.Turning : null, isIconFirst: true, isEnabled: CanCommit, boldEnd: branch, tip: Reason());

        string? Reason()
        {
            if (_state.IsBusy)
            {
                return null;
            }

            if (_state.Count == 0 && !IsAmending)
            {
                return "Select one or more files to commit";
            }

            if (UsedSummary.Length == 0)
            {
                return "A commit summary is required to commit";
            }

            var needed = canvas.Fonts.Text.Measure(text) + (branch == null ? 0 : canvas.Fonts.Bold.Measure(branch)) + canvas.Scaled(12);
            return needed > bounds.Width ? text + branch : null;
        }
    }

    private void DrawUndo(Canvas canvas, Rectangle row, LastCommit last)
    {
        var padding = canvas.Scaled(Padding);
        canvas.Fill(row with { Height = canvas.Scaled(1) }, canvas.Palette.Line);
        var button = new Rectangle(row.Right - padding - canvas.Scaled(UndoWidth), row.Top + canvas.Scaled(11), canvas.Scaled(UndoWidth), canvas.Scaled(21));
        if (!_state.IsBusy)
        {
            canvas.FocusStop(button, actions.Undo);
        }

        canvas.Button(button, "Undo", canvas.Palette.Secondary, () =>
        {
            if (!_state.IsBusy)
            {
                actions.Undo();
            }
        }, isEnabled: !_state.IsBusy);
        var text = Rectangle.FromLTRB(row.Left + padding, row.Top + canvas.Scaled(6), button.Left - (padding / 2), row.Top + canvas.Scaled(6 + SmallLine));
        canvas.Fonts.Small.Draw(canvas.Dc, $"Committed {Ago.Text(last.At, DateTimeOffset.Now)}", text, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        _ = canvas.Area(new HotArea(text, Tip: Ago.Exact(last.At)));
        canvas.Fonts.Small.Draw(canvas.Dc, last.Summary, text with { Y = text.Bottom }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }
}