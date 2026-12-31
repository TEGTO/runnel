using Microsoft.Win32;

namespace Runnel.App;

// Program is empty for the one that Windows has for each file.
internal sealed record Editor(string Name, string Program);

// The editors that are installed, as their installers told Windows.
internal static class Editors
{
    private const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    // How their entries begin, and where the program is in their folder. The first one found is the default, so those that open quickest come first.
    private static readonly (string Name, string Entry, string Program)[] Known =
    [
        ("Zed", "Zed", @"Zed.exe"),
        ("Visual Studio Code", "Microsoft Visual Studio Code", "Code.exe"),
        ("Cursor", "Cursor", "Cursor.exe"),
        ("Windsurf", "Windsurf", "Windsurf.exe"),
        ("VSCodium", "VSCodium", "VSCodium.exe"),
        ("Sublime Text", "Sublime Text", "sublime_text.exe"),
        ("Notepad++", "Notepad++", "notepad++.exe"),
        ("Rider", "JetBrains Rider", @"bin\rider64.exe"),
        ("WebStorm", "WebStorm", @"bin\webstorm64.exe"),
        ("IntelliJ IDEA", "IntelliJ IDEA", @"bin\idea64.exe"),
        ("PyCharm", "PyCharm", @"bin\pycharm64.exe"),
        ("Visual Studio", "Visual Studio ", @"Common7\IDE\devenv.exe"),
    ];

    public static readonly Editor DefaultProgram = new("default program", string.Empty);

    // As it is in the settings: the name of an editor, or the path of a program that was chosen. Null when there is no such editor any more.
    public static Editor? Named(string? name, IReadOnlyList<Editor> found) => name switch
    {
        null => null,
        _ when name == DefaultProgram.Name => DefaultProgram,
        _ when Path.IsPathFullyQualified(name) => new Editor(Path.GetFileNameWithoutExtension(name), name),
        _ => found.FirstOrDefault(e => e.Name == name),
    };

    public static IReadOnlyList<Editor> Find()
    {
        var entries = new List<(string Name, string Folder)>();
        foreach (var (root, view) in new[] { (RegistryHive.CurrentUser, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32) })
        {
            using var hive = RegistryKey.OpenBaseKey(root, view);
            using var list = hive.OpenSubKey(Uninstall);
            foreach (var id in list?.GetSubKeyNames() ?? [])
            {
                using var entry = list!.OpenSubKey(id);
                if (entry?.GetValue("DisplayName") is string name && FolderOf(entry.GetValue("InstallLocation") as string, entry.GetValue("DisplayIcon") as string) is { } folder)
                {
                    entries.Add((name, folder));
                }
            }
        }

        return Among(entries, File.Exists);
    }

    public static IReadOnlyList<Editor> Among(IReadOnlyList<(string Name, string Folder)> entries, Func<string, bool> exists) =>
    [
        .. from known in Known
           let program = entries.Where(e => e.Name.StartsWith(known.Entry, StringComparison.OrdinalIgnoreCase)).Select(e => Path.Combine(e.Folder, known.Program)).FirstOrDefault(exists)
           where program != null
           select new Editor(known.Name, program),
    ];

    // Not every installer says where it put the program, but the icon mostly is the program itself.
    public static string? FolderOf(string? location, string? icon)
    {
        if (!string.IsNullOrWhiteSpace(location))
        {
            return location.Trim('"');
        }

        var file = icon?.Split(',')[0].Trim('"', ' ');
        return string.IsNullOrEmpty(file) ? null : Path.GetDirectoryName(file);
    }
}