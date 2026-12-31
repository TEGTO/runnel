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

    private static readonly (Prompts Prompt, string Text)[] PromptNames =
    [
        (Prompts.RemoveRepository, "Removing repositories"),
        (Prompts.Discard, "Discarding changes"),
        (Prompts.DiscardForGood, "Discarding changes permanently"),
        (Prompts.DropStash, "Discarding stash"),
        (Prompts.ForcePush, "Force pushing"),
        (Prompts.DeleteWorktree, "Removing worktrees"),
        (Prompts.CommitHidden, "Committing changes hidden by filter"),
    ];

    private Terminal ChosenTerminal => Terminals.Find(_services.Git?.Program).Contains(_settings.Terminal) ? _settings.Terminal : Terminal.PowerShell;

    private void OpenShell(string folder) => Terminals.Open(ChosenTerminal, folder, _services.Git?.Program);

    private const int GitPage = 1;
    private static readonly string[] IdentityNames = ["user.name", "user.email"];

    private static readonly int[] RecentCounts = [0, 1, 2, 3, 4, 5, 6, 8, 10, 15, 20, 25, 30, 40, 50];

    // Seen before it is saved, as long as the options are open.
    private Theme? _triedTheme;

    private void ShowOptions() => ShowOptions(0);

    private void ShowOptions(int page)
    {
        var editor = SelectEditor("External editor", ChosenEditorOfAll, null);
        var editorBefore = editor.Value;
        var terminals = Terminals.Find(_services.Git?.Program);
        var terminal = new SelectField("Shell", [.. terminals.Select(Terminals.NameOf)], terminals.ToList().IndexOf(ChosenTerminal), Choose, isHeading: true);
        var name = new TextField("Name", string.Empty, "Your name");
        var address = new TextField("Email", string.Empty, "you@example.com");
        var times = Array.Exists(FetchTimes, t => t.Minutes == _settings.FetchMinutes) ? FetchTimes : [.. FetchTimes.Append((_settings.FetchMinutes, $"Every {_settings.FetchMinutes} minutes")).OrderBy(t => t.Item1)];
        var fetch = new SelectField("Fetch in the background", [.. times.Select(t => t.Text)], Array.FindIndex(times, t => t.Minutes == _settings.FetchMinutes), Choose, isHeading: true);
        var update = new ChoiceField("When updating from the default branch, I wish to", ["Merge the default branch into my current branch", "Rebase my current branch onto the default branch"], _settings.UpdatesByRebase ? 1 : 0);
        var theme = new ThemeField(_settings.Theme, tried =>
        {
            _triedTheme = tried;
            ApplyTheme();
        });
        var order = new ChoiceField("Sort branches", ["Alphabetical", "Last modified"], _settings.SortsBranchesByName ? 0 : 1);
        int[] counts = [.. RecentCounts.Append(_settings.RecentRepositories).Distinct().Order()];
        var recent = new SelectField("Number of recent repositories to show", [.. counts.Select(NameOfCount)], Array.IndexOf(counts, _settings.RecentRepositories), Choose);
        // In the order of the BranchNames enumeration.
        var branchNames = new SelectField("Show current branch name next to repository name", ["Always", "Never", "When it's not the default branch"], (int)_settings.BranchNames, Choose);
        var changes = new TickField("Show changed file count in repository list indicators", _settings.CountsChanges);
        var worktrees = new TickField("Always show the worktree button in the toolbar", _settings.AlwaysShowsWorktrees);
        // In the order of the PictureSource enumeration.
        var pictures = new ChoiceField("Pictures of authors", ["From the host of the repository, Gravatar and GitHub", "Only from the host of the repository", "None, only initials"], (int)_settings.Pictures);
        var prompts = PromptNames.Select(p => (p.Prompt, Field: new TickField(p.Text, !Skips(p.Prompt)))).ToList();
        // In the order of the ChangesOnSwitch enumeration.
        var onSwitch = new ChoiceField("If I have changes and I switch branches…", ["Ask me where I want the changes to go", "Always bring my changes to my new branch", "Always stash and leave my changes on the current branch"], (int)_settings.OnSwitch);
        var length = new TickField("Show commit length warning", _settings.WarnsOfLongSummary);
        var updates = new TickField("Install new versions from GitHub automatically", _settings.UpdatesItself);
        var aboutUpdates = new TextLines(_services.FetchUpdate == null
            ? "This copy was not installed with Setup.exe, so it can't be updated."
            : $"This is version {AppInfo.Version}. A newer one is downloaded in the background and installed when you close Runnel.", isQuiet: true);
        var tabs = new PageTabs(
        [
            new("Integrations", Icons.Person, [editor, terminal]),
            new("Git", Icons.Commit, [new HeadingField("Commit name and email"), name, address, fetch, update]),
            new("Appearance", Icons.Brush, [theme, order, new HeadingField("Repository list"), recent, branchNames, changes, worktrees, pictures]),
            new("Prompts", Icons.Question, [new HeadingField("Show a confirmation dialog before…"), .. prompts.Select(p => p.Field), onSwitch, new HeadingField("Commit length"), length]),
            new("Updates", Icons.Sync, [updates, aboutUpdates]),
        ], page);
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
                Theme = theme.Chosen,
                SortsBranchesByName = order.Chosen == 0,
                Pictures = (PictureSource)pictures.Chosen,
                AlwaysShowsWorktrees = worktrees.IsOn,
                RecentRepositories = counts[recent.Chosen],
                BranchNames = (BranchNames)branchNames.Chosen,
                CountsChanges = changes.IsOn,
                Skipped = prompts.Where(p => !p.Field.IsOn).Aggregate(Prompts.None, (all, p) => all | p.Prompt),
                OnSwitch = (ChangesOnSwitch)onSwitch.Chosen,
                WarnsOfLongSummary = length.IsOn,
                UpdatesItself = updates.IsOn,
            });
            UsePictures();
            ApplyTheme();
            PlanFetch();
            PlanUpdate(FirstUpdateTime);
            // Also when Git has not answered yet: then what was typed counts.
            if (identity != (before ?? (string.Empty, string.Empty)))
            {
                SaveIdentity(identity);
            }
        }, width: 600);
        dialog.AnswerIcon = Icons.Tick;
        dialog.Closed = () =>
        {
            _triedTheme = null;
            ApplyTheme();
        };
        // What was there can be changed, but not taken away.
        dialog.IsReady = () => before is not var (oldName, oldAddress) || ((name.Value.Trim().Length > 0 || oldName.Length == 0) && (address.Value.Trim().Length > 0 || oldAddress.Length == 0));
        if (_services.Git is not { } git)
        {
            return;
        }

        var found = (Name: string.Empty, Address: string.Empty);
        Do(async () => found = await ReadIdentityAsync(git, null), error =>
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

    private static string NameOfCount(int count) => count switch
    {
        0 => "0 (hide section)",
        3 => "3 (default)",
        _ => $"{count}",
    };

    // In a repository of its own, or of the user. Empty where nothing is set.
    private static async Task<(string Name, string Address)> ReadIdentityAsync(GitRunner git, string? root) =>
        (await GitConfig.ReadAsync(git, root, IdentityNames[0]), await GitConfig.ReadAsync(git, root, IdentityNames[1]));

    private void SaveIdentity((string Name, string Address) identity, string? root = null)
    {
        var git = _services.Git!;
        Do(async () =>
        {
            foreach (var (key, value) in IdentityNames.Zip([identity.Name, identity.Address]).Where(s => s.Second.Length > 0))
            {
                await GitConfig.WriteAsync(git, root, key, value);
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
        return new SelectField(label, names, names.IndexOf(current), Choose, ("Another program…", () => Shell.AskForProgram(Handle, "Choose an editor")), isHeading: true);
    }

    private string NameInSettings(Editor editor) => _editors.Contains(editor) || editor == Editors.DefaultProgram ? editor.Name : editor.Program;

    private void ShowRepositoryOptions(Repository repository, bool isForGit = false)
    {
        var none = $"Use default editor ({ChosenEditorOfAll?.Name ?? "none found"})";
        var editor = SelectEditor("External editor", Editors.Named(repository.Editor, _editors), none);
        var place = new ChoiceField("For this repository I wish to", ["Use my global Git config", "Use a local Git config"], 0);
        var name = new TextField("Name", string.Empty, "Your name") { IsShown = () => place.Chosen == 1 };
        var address = new TextField("Email", string.Empty, "you@example.com") { IsShown = () => place.Chosen == 1 };
        var (git, path) = (_services.Git, repository.Path);
        // Null until Git has answered.
        (string Name, string Address)? before = null;
        var dialog = Ask("Repository settings", [new PageTabs([new("Integrations", Icons.Person, [editor]), new("Git config", Icons.Commit, [place, name, address])], isForGit ? GitPage : 0)], "Save", _ =>
        {
            var identity = (name.Value.Trim(), address.Value.Trim());
            ClosePopup();
            // As it is by now.
            var now = _services.Book.Find(path) ?? repository;
            _services.Book.Replace(path, now with { Editor = editor.Value == none ? null : editor.Value });
            if (before is not { } old)
            {
                return;
            }

            if (place.Chosen == 1 && identity != old)
            {
                SaveIdentity(identity, path);
            }
            else if (place.Chosen == 0 && old != (string.Empty, string.Empty))
            {
                ForgetIdentity(git!, path);
            }
        }, width: 600);
        dialog.AnswerIcon = Icons.Tick;
        dialog.IsReady = () => place.Chosen == 0 || (before != null && name.Value.Trim().Length > 0 && address.Value.Trim().Length > 0);
        if (git == null)
        {
            return;
        }

        var (found, ofUser) = ((Name: string.Empty, Address: string.Empty), (Name: string.Empty, Address: string.Empty));
        Do(async () => (found, ofUser) = (await ReadIdentityAsync(git, path), await ReadIdentityAsync(git, null)), error =>
        {
            if (_popup == dialog && error == null)
            {
                before = found;
                place.Choose(found == (string.Empty, string.Empty) ? place.Chosen : 1);
                // Not over what was typed in the meantime.
                name.Value = FirstOf(name.Value, found.Name, ofUser.Name);
                address.Value = FirstOf(address.Value, found.Address, ofUser.Address);
                Redraw();
            }
        });

        static string FirstOf(params string[] texts) => texts.FirstOrDefault(t => t.Length > 0) ?? string.Empty;
    }

    private void ForgetIdentity(GitRunner git, string path) => Do(async () =>
    {
        foreach (var key in IdentityNames)
        {
            await GitConfig.RemoveAsync(git, path, key);
        }
    }, error =>
    {
        if (error != null)
        {
            Explain("The name was not taken away", new GitException(error), null);
        }

        _worker?.ForgetIdentity();
        _worker?.Refresh();
    });

    private void OpenWith(Editor editor, params string[] paths)
    {
        if (editor.Program.Length > 0 && !File.Exists(editor.Program))
        {
            Ask("The editor was not found", [new TextLines("This program is not there any more. Another one can be chosen in the options."), new RichLines(RichText.Name(editor.Program))], "Open options", _ => ShowOptions());
            return;
        }

        if (editor.Program.Length > 0)
        {
            _services.RunEditor(editor.Program, paths);
            return;
        }

        foreach (var path in paths)
        {
            OpenFile(path);
        }
    }
}