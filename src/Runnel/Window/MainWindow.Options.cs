using Runnel.App;
using Runnel.Git;
using Runnel.Native;
using Runnel.People;
using Runnel.Repositories;
using Runnel.Settings;
using System.Drawing;

namespace Runnel.Window;

internal sealed partial class MainWindow
{
    private static readonly (int Minutes, string Text)[] FetchTimes =
        [(0, "Never"), (5, "Every 5 minutes"), (15, "Every 15 minutes"), (30, "Every 30 minutes"), (60, "Every hour"), (240, "Every 4 hours"), (24 * 60, "Once a day")];

    private Terminal ChosenTerminal => Terminals.Find(_services.Git?.Program).Contains(_settings.Terminal) ? _settings.Terminal : Terminal.PowerShell;

    private void OpenShell(string folder) => Terminals.Open(ChosenTerminal, folder, _services.Git?.Program);

    private void ShowOptions()
    {
        var editor = SelectEditor("Editor", ChosenEditorOfAll, null);
        var editorBefore = editor.Value;
        var terminals = Terminals.Find(_services.Git?.Program);
        var terminal = new SelectField("Shell", [.. terminals.Select(Terminals.NameOf)], terminals.ToList().IndexOf(ChosenTerminal), Choose);
        var name = new TextField("Name", string.Empty, "Your name");
        var address = new TextField("Email", string.Empty, "you@example.com");
        var times = Array.Exists(FetchTimes, t => t.Minutes == _settings.FetchMinutes) ? FetchTimes : [.. FetchTimes.Append((_settings.FetchMinutes, $"Every {_settings.FetchMinutes} minutes")).OrderBy(t => t.Item1)];
        var fetch = new SelectField("Fetch the open repository in the background", [.. times.Select(t => t.Text)], Array.FindIndex(times, t => t.Minutes == _settings.FetchMinutes), Choose);
        var update = new SelectField("Update from the default branch by", ["Merging it into the current branch", "Rebasing the current branch onto it"], _settings.UpdatesByRebase ? 1 : 0, Choose);
        // In the order of the Theme enumeration.
        var theme = new ChoiceField("Theme", ["As in Windows", "Dark", "Light"], (int)_settings.Theme);
        var order = new ChoiceField("Sort branches", ["Last changed", "Alphabetical"], _settings.SortsBranchesByName ? 1 : 0);
        // In the order of the PictureSource enumeration.
        var pictures = new ChoiceField("Pictures of authors", ["From the host of the repository and Gravatar", "Only from the host of the repository", "None, only initials"], (int)_settings.Pictures);
        var tabs = new PageTabs(
        [
            new("Integrations", Icons.Code, [editor, terminal]),
            new("Git", Icons.Branch, [new TextLines("Who commits, unless a repository has its own:", isQuiet: true), name, address, fetch, update]),
            new("Appearance", Icons.Pencil, [theme, order, pictures]),
        ]);
        // Null until Git has answered.
        (string Name, string Address)? before = null;
        var dialog = Ask("Options", [tabs], "Save", _ =>
        {
            var identity = (name.Value.Trim(), address.Value.Trim());
            ClosePopup();
            SaveSettings(_settings with
            {
                Editor = editor.Value == editorBefore ? _settings.Editor : editor.Value,
                Terminal = terminals[terminal.Chosen],
                FetchMinutes = times[fetch.Chosen].Minutes,
                UpdatesByRebase = update.Chosen == 1,
                Theme = (Theme)theme.Chosen,
                SortsBranchesByName = order.Chosen == 1,
                Pictures = (PictureSource)pictures.Chosen,
            });
            UsePictures();
            ApplyTheme();
            PlanFetch();
            // Also when Git has not answered yet: then what was typed counts.
            if (identity != (before ?? (string.Empty, string.Empty)))
            {
                SaveIdentity(identity);
            }
        }, width: 640);
        // What was there can be changed, but not taken away.
        dialog.IsReady = () => before is not var (oldName, oldAddress) || ((name.Value.Trim().Length > 0 || oldName.Length == 0) && (address.Value.Trim().Length > 0 || oldAddress.Length == 0));
        if (_services.Git is not { } git)
        {
            return;
        }

        var found = (Name: string.Empty, Address: string.Empty);
        Do(async () => found = (await GlobalConfig.ReadAsync(git, "user.name"), await GlobalConfig.ReadAsync(git, "user.email")), error =>
        {
            if (_popup == dialog && error == null)
            {
                before = found;
                // Not over what was typed in the meantime.
                name.Value = name.Value.Length == 0 ? found.Name : name.Value;
                address.Value = address.Value.Length == 0 ? found.Address : address.Value;
            }
        });
    }

    private void SaveIdentity((string Name, string Address) identity)
    {
        var git = _services.Git!;
        Do(async () =>
        {
            foreach (var (key, value) in new[] { ("user.name", identity.Name), ("user.email", identity.Address) }.Where(s => s.Item2.Length > 0))
            {
                await GlobalConfig.WriteAsync(git, key, value);
            }
        }, error =>
        {
            if (error != null)
            {
                Explain("The name was not saved", new GitException(error), null);
            }

            _worker?.ForgetIdentity();
            _worker?.Refresh();
        });
    }

    // Default is a first entry for none of them.
    private SelectField SelectEditor(string label, Editor? chosen, string? byDefault)
    {
        List<string> names = [.. byDefault == null ? [] : new[] { byDefault }, .. _editors.Select(e => e.Name), Editors.DefaultProgram.Name];
        // One that was chosen as a file.
        var current = chosen == null ? names[0] : NameInSettings(chosen);
        names.AddRange(names.Contains(current) ? [] : [current]);
        return new SelectField(label, names, names.IndexOf(current), Choose, ("Another program…", () => Shell.AskForProgram(Handle, "Choose an editor")));
    }

    private string NameInSettings(Editor editor) => _editors.Contains(editor) || editor == Editors.DefaultProgram ? editor.Name : editor.Program;

    private void ShowRepositoryOptions(Repository repository)
    {
        var none = $"As in the options ({ChosenEditorOfAll?.Name ?? "none found"})";
        var editor = SelectEditor("Editor for this repository", Editors.Named(repository.Editor, _editors), none);
        Ask($"Options of {repository.Name}", [editor], "Save", _ =>
        {
            ClosePopup();
            // As it is by now.
            var now = _services.Book.Find(repository.Path) ?? repository;
            _services.Book.Replace(repository.Path, now with { Editor = editor.Value == none ? null : editor.Value });
        });
    }

    private void OpenWith(Editor editor, params string[] paths)
    {
        if (editor.Program.Length > 0 && !File.Exists(editor.Program))
        {
            Ask("The editor was not found", [new TextLines("This program is not there any more. Another one can be chosen in the options."), new TextLines(editor.Program, isPath: true)], "Open options", _ => ShowOptions());
            return;
        }

        if (editor.Program.Length > 0)
        {
            Shell.Run(editor.Program, paths);
            return;
        }

        foreach (var path in paths)
        {
            OpenFile(path);
        }
    }
}