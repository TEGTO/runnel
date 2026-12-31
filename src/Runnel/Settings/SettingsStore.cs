using Runnel.App;
using Runnel.Diff;
using System.Text.Json;

namespace Runnel.Settings;

internal static class SettingsStore
{
    public static (AppSettings Settings, string? Warning) Load(string path) => JsonFile.Load(path, Deserialize, new AppSettings());

    public static void Save(string path, AppSettings settings) => JsonFile.Save(path, Serialize(settings));

    public static string Serialize(AppSettings settings) => JsonFile.Write(json =>
    {
        json.WriteStartObject();
        json.WriteString(nameof(AppSettings.Theme), settings.Theme.ToString());
        json.WriteString(nameof(AppSettings.Repository), settings.Repository);
        json.WriteNumber(nameof(AppSettings.SidebarWidth), settings.SidebarWidth);
        json.WriteNumber(nameof(AppSettings.FilesWidth), settings.FilesWidth);
        json.WriteBoolean(nameof(AppSettings.IsTree), settings.IsTree);
        json.WriteBoolean(nameof(AppSettings.IsGraph), settings.IsGraph);
        json.WriteBoolean(nameof(AppSettings.ShowsAllBranches), settings.ShowsAllBranches);
        json.WriteString(nameof(AppSettings.Editor), settings.Editor);
        json.WriteString(nameof(AppSettings.Terminal), settings.Terminal.ToString());
        json.WriteNumber(nameof(AppSettings.FetchMinutes), settings.FetchMinutes);
        json.WriteBoolean(nameof(AppSettings.UpdatesByRebase), settings.UpdatesByRebase);
        json.WriteBoolean(nameof(AppSettings.SortsBranchesByName), settings.SortsBranchesByName);
        json.WriteString(nameof(AppSettings.Pictures), settings.Pictures.ToString());
        json.WriteBoolean(nameof(AppSettings.UpdatesItself), settings.UpdatesItself);
        json.WriteBoolean(nameof(AppSettings.AlwaysShowsWorktrees), settings.AlwaysShowsWorktrees);
        json.WriteNumber(nameof(AppSettings.RecentRepositories), settings.RecentRepositories);
        json.WriteString(nameof(AppSettings.BranchNames), settings.BranchNames.ToString());
        json.WriteBoolean(nameof(AppSettings.CountsChanges), settings.CountsChanges);
        json.WriteString(nameof(AppSettings.Skipped), settings.Skipped.ToString());
        json.WriteString(nameof(AppSettings.OnSwitch), settings.OnSwitch.ToString());
        json.WriteBoolean(nameof(AppSettings.WarnsOfLongSummary), settings.WarnsOfLongSummary);
        json.WriteBoolean(nameof(DiffOptions.IsSplit), settings.Diff.IsSplit);
        json.WriteBoolean(nameof(DiffOptions.HidesWhitespace), settings.Diff.HidesWhitespace);
        json.WriteBoolean(nameof(DiffOptions.WrapsLines), settings.Diff.WrapsLines);
        if (settings.Window is { } window)
        {
            json.WriteStartObject(nameof(AppSettings.Window));
            json.WriteNumber(nameof(WindowPlace.X), window.X);
            json.WriteNumber(nameof(WindowPlace.Y), window.Y);
            json.WriteNumber(nameof(WindowPlace.Width), window.Width);
            json.WriteNumber(nameof(WindowPlace.Height), window.Height);
            json.WriteBoolean(nameof(WindowPlace.IsMaximized), window.IsMaximized);
            json.WriteEndObject();
        }

        json.WriteEndObject();
    });

    // Missing or wrongly typed keys keep their defaults; unknown keys (a newer version's) are ignored.
    public static AppSettings Deserialize(string text)
    {
        using var document = JsonFile.Parse(text);
        var json = document.RootElement;
        var defaults = new AppSettings();
        return json.ValueKind != JsonValueKind.Object
            ? defaults
            : new AppSettings
            {
                Theme = JsonFile.Name<Theme>(json, nameof(AppSettings.Theme)) ?? defaults.Theme,
                Repository = JsonFile.Text(json, nameof(AppSettings.Repository)),
                SidebarWidth = (int)Math.Clamp(JsonFile.Number(json, nameof(AppSettings.SidebarWidth)) ?? defaults.SidebarWidth, 100, 10_000),
                FilesWidth = (int)Math.Clamp(JsonFile.Number(json, nameof(AppSettings.FilesWidth)) ?? defaults.FilesWidth, 100, 10_000),
                IsTree = JsonFile.Flag(json, nameof(AppSettings.IsTree)) ?? defaults.IsTree,
                IsGraph = JsonFile.Flag(json, nameof(AppSettings.IsGraph)) ?? defaults.IsGraph,
                ShowsAllBranches = JsonFile.Flag(json, nameof(AppSettings.ShowsAllBranches)) ?? defaults.ShowsAllBranches,
                Editor = JsonFile.Text(json, nameof(AppSettings.Editor)),
                Terminal = JsonFile.Name<Terminal>(json, nameof(AppSettings.Terminal)) ?? defaults.Terminal,
                FetchMinutes = JsonFile.Number(json, nameof(AppSettings.FetchMinutes)) switch
                {
                    null => defaults.FetchMinutes,
                    <= 0 => 0,
                    { } minutes => (int)Math.Clamp(minutes, AppSettings.MinFetchMinutes, AppSettings.MaxFetchMinutes),
                },
                UpdatesByRebase = JsonFile.Flag(json, nameof(AppSettings.UpdatesByRebase)) ?? defaults.UpdatesByRebase,
                SortsBranchesByName = JsonFile.Flag(json, nameof(AppSettings.SortsBranchesByName)) ?? defaults.SortsBranchesByName,
                Pictures = JsonFile.Name<PictureSource>(json, nameof(AppSettings.Pictures)) ?? defaults.Pictures,
                UpdatesItself = JsonFile.Flag(json, nameof(AppSettings.UpdatesItself)) ?? defaults.UpdatesItself,
                AlwaysShowsWorktrees = JsonFile.Flag(json, nameof(AppSettings.AlwaysShowsWorktrees)) ?? defaults.AlwaysShowsWorktrees,
                RecentRepositories = (int)Math.Clamp(JsonFile.Number(json, nameof(AppSettings.RecentRepositories)) ?? defaults.RecentRepositories, 0, 50),
                BranchNames = JsonFile.Name<BranchNames>(json, nameof(AppSettings.BranchNames)) ?? defaults.BranchNames,
                CountsChanges = JsonFile.Flag(json, nameof(AppSettings.CountsChanges)) ?? defaults.CountsChanges,
                Skipped = ReadSkipped(json),
                OnSwitch = JsonFile.Name<ChangesOnSwitch>(json, nameof(AppSettings.OnSwitch)) ?? defaults.OnSwitch,
                WarnsOfLongSummary = JsonFile.Flag(json, nameof(AppSettings.WarnsOfLongSummary)) ?? defaults.WarnsOfLongSummary,
                Diff = new DiffOptions
                {
                    IsSplit = JsonFile.Flag(json, nameof(DiffOptions.IsSplit)) ?? defaults.Diff.IsSplit,
                    HidesWhitespace = JsonFile.Flag(json, nameof(DiffOptions.HidesWhitespace)) ?? defaults.Diff.HidesWhitespace,
                    WrapsLines = JsonFile.Flag(json, nameof(DiffOptions.WrapsLines)) ?? defaults.Diff.WrapsLines,
                },
                Window = ReadWindow(json),
            };
    }

    // Several names, which JsonFile.Name doesn't take.
    private static Prompts ReadSkipped(JsonElement json) =>
        Enum.TryParse<Prompts>(JsonFile.Text(json, nameof(AppSettings.Skipped)), out var skipped) ? skipped & Prompts.All : Prompts.None;

    private static WindowPlace? ReadWindow(JsonElement json)
    {
        if (!json.TryGetProperty(nameof(AppSettings.Window), out var saved) || saved.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return Pixels(nameof(WindowPlace.X)) is { } x && Pixels(nameof(WindowPlace.Y)) is { } y && Pixels(nameof(WindowPlace.Width)) is > 0 and var width && Pixels(nameof(WindowPlace.Height)) is > 0 and var height
            ? new WindowPlace(x, y, width, height, JsonFile.Flag(saved, nameof(WindowPlace.IsMaximized)) ?? false)
            : null;

        int? Pixels(string name) => JsonFile.Number(saved, name) is >= -100_000 and <= 100_000 and var number ? (int)number : null;
    }
}