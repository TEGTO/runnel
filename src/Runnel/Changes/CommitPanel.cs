using Runnel.Diff;
using Runnel.Git;
using Runnel.Window;
using System.Drawing;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Changes;

internal sealed record CommitActions(Action Commit, Action Undo, Action Redraw);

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
    private const int Height = 1 + (5 * Padding) + FieldHeight + DescriptionHeight + ButtonHeight - Padding;
    private const int UndoHeight = 44;
    private const int UndoWidth = 38;
    private const int SmallLine = 16;

    private CommitState _state = new(0, null, null, null, IsBusy: false);
    private (string Summary, string Description) _beforeAmend;
    private string? _amended;

    public InlineEdit Summary { get; } = new(window, "Summary (required)", key);

    public InlineEdit Description { get; } = new(window, "Description", key, isMultiLine: true);

    public bool IsAmending => _amended != null;

    // What was typed for the next commit.
    public (string Summary, string Description) Draft => IsAmending ? _beforeAmend : (Summary.Text, Description.Text);

    public string Message => Description.Text.Trim().Length == 0 ? UsedSummary : $"{UsedSummary}\n\n{Description.Text}";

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

    public void Load(string summary, string description)
    {
        _amended = null;
        (Summary.Text, Description.Text) = (summary, description);
    }

    public void StartAmend(LastCommit commit)
    {
        var draft = Draft;
        Load(commit);
        (_beforeAmend, _amended) = (draft, commit.Hash);
    }

    public void StopAmend()
    {
        if (IsAmending)
        {
            Load(_beforeAmend.Summary, _beforeAmend.Description);
        }
    }

    // The message of a commit that was undone. What was typed since then is not lost.
    public void BringBack(LastCommit commit)
    {
        StopAmend();
        var typed = string.Join("\n\n", new[] { Summary.Text.Trim(), Description.Text.Trim() }.Where(t => t.Length > 0));
        Load(commit);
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

    public int HeightFor(Canvas canvas) => canvas.Scaled(Height) + (CanUndo ? canvas.Scaled(UndoHeight) : 0);

    private bool CanUndo => _state.Last is { IsPushed: false, IsMerge: false } && !IsAmending;

    // While something lies over the window the edit boxes of Windows would be on top of it, so their text is drawn instead.
    public void Draw(Canvas canvas, Rectangle bounds, bool isCovered)
    {
        var palette = canvas.Palette;
        var line = canvas.Scaled(1);
        var padding = canvas.Scaled(Padding);
        canvas.Fill(bounds, palette.Header);
        canvas.Fill(bounds with { Height = line }, palette.Line);
        var inner = Rectangle.FromLTRB(bounds.Left + padding, bounds.Top + line + padding, bounds.Right - padding, bounds.Bottom);
        DrawSummary(canvas, inner with { Height = canvas.Scaled(FieldHeight) }, isCovered);
        var description = new Rectangle(inner.X, inner.Y + canvas.Scaled(FieldHeight) + padding, inner.Width, canvas.Scaled(DescriptionHeight));
        canvas.Field(description, Description.HasFocus && !isCovered);
        _ = canvas.Area(description, Description.Focus);
        Description.Place(Rectangle.Inflate(description, -(padding / 2), -(padding / 2)), canvas.Fonts.Text);
        Description.Show(canvas, isCovered);
        DrawButton(canvas, new Rectangle(inner.X, description.Bottom + padding, inner.Width, canvas.Scaled(ButtonHeight)));
        if (CanUndo)
        {
            DrawUndo(canvas, bounds with { Y = bounds.Top + canvas.Scaled(Height), Height = canvas.Scaled(UndoHeight) }, _state.Last!);
        }
    }

    public void Dispose()
    {
        Summary.Dispose();
        Description.Dispose();
    }

    private void Load(LastCommit commit)
    {
        Load(commit.Summary, commit.Description);
    }

    private void DrawSummary(Canvas canvas, Rectangle box, bool isCovered)
    {
        canvas.Field(box, Summary.HasFocus && !isCovered);
        _ = canvas.Area(box, Summary.Focus);
        var text = Rectangle.Inflate(box, -canvas.Scaled(TextPadding), 0);
        if (Summary.Text.Length > LongSummary)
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
        }, isEnabled: CanCommit, boldEnd: branch, tip: Reason());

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

            return UsedSummary.Length == 0 ? "A commit summary is required to commit" : $"{text}{branch} (Ctrl+Enter)";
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
        }, isEnabled: !_state.IsBusy, tip: "Take back the commit. Its changes and its message stay.");
        var text = Rectangle.FromLTRB(row.Left + padding, row.Top + canvas.Scaled(6), button.Left - (padding / 2), row.Top + canvas.Scaled(6 + SmallLine));
        canvas.Fonts.Small.Draw(canvas.Dc, $"Committed {Ago.Text(last.At, DateTimeOffset.Now)}", text, canvas.Palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        canvas.Fonts.Small.Draw(canvas.Dc, last.Summary, text with { Y = text.Bottom }, canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
    }
}