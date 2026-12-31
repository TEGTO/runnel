using Runnel.Diff;
using Runnel.Git;
using Runnel.Native;
using System.Drawing;
using Windows.Win32;

namespace Runnel.Window;

// What can be done with the changes of a file, wherever they are shown.
internal sealed partial class MainWindow
{
    private IEnumerable<DiffView> Diffs => [_changes.Diff, _changes.Stashed.Diff, _history.Diff];

    // The one on screen.
    private DiffView? ShownDiff => (IsShowingRepository, _isHistory) switch
    {
        (false, _) => null,
        (true, true) => _history.Diff,
        _ => _changes.ShownDiff,
    };

    private Rectangle DiffArea => _isHistory ? _history.DiffArea : _changes.DiffArea;

    private DiffActions CreateDiffActions() => new()
    {
        Options = () => _settings.Diff,
        Redraw = Redraw,
        RedrawDiff = () => RedrawDiff(),
        RedrawLater = RedrawLater,
        ShowOptions = button => OpenPopup(() => new DiffOptionsPopup(_host, button, () => _settings.Diff, ChooseOptions)),
        ShowMenu = (at, items) => Choose(at, items),
        Copy = text => Shell.CopyText(Handle, text),
        AskForWhitespace = () => Ask("Show whitespace changes?", [new TextLines("Selecting lines is disabled when hiding whitespace changes.")], "Yes", _ =>
        {
            ClosePopup();
            ChooseOptions(_settings.Diff with { HidesWhitespace = false });
        }),
    };

    private void ChooseOptions(DiffOptions options)
    {
        var isOtherDiff = options.HidesWhitespace != _settings.Diff.HidesWhitespace;
        SaveSettings(_settings with { Diff = options });
        if (isOtherDiff)
        {
            foreach (var diff in Diffs)
            {
                diff.Read?.Invoke();
            }
        }

        Redraw();
    }

    private unsafe void RedrawLater() => _ = PInvoke.SetTimer(Handle, WaitTimer, LongWait, null);

    // Null when it isn't there any more.
    private Action? Explore(ChangedFile file) => FullPath(file) is var path && File.Exists(path) ? () => Shell.ShowInExplorer(path) : null;

    private void OpenInChosenEditor(string path)
    {
        if (File.Exists(path) && ChosenEditor is { } editor)
        {
            OpenWith(editor, path);
        }
    }

    private void ContentsWereRead(ContentsRead read)
    {
        // Another file may have been selected in the meantime.
        if (Diffs.FirstOrDefault(d => d.Show(read.Diff, read.Contents)) is not { } diff)
        {
            return;
        }

        if (read.Diff.Note == null && !diff.HasOtherTools)
        {
            RedrawDiff();
        }
        else
        {
            Redraw();
        }
    }

    private Action? FindAction => ShownDiff is { HasText: true } diff ? () => OpenPopup(() => new DiffSearchPopup(_host, diff, () => DiffArea)) : null;

    private Action? ForSelectedCode(Func<DiffView, Action> action) => ShownDiff is { IsActive: true } diff ? action(diff) : null;
}