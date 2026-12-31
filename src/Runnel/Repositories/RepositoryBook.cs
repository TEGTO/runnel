using Runnel.Git;
using Runnel.Settings;
using System.Text.Json;

namespace Runnel.Repositories;

// All repositories Runnel knows. Every change is saved at once.
internal sealed class RepositoryBook(IEnumerable<Repository> repositories, Action<IReadOnlyList<Repository>> save)
{
    private readonly List<Repository> _all = [.. repositories.DistinctBy(r => r.Path, StringComparer.OrdinalIgnoreCase)];

    public IReadOnlyList<Repository> All => _all;

    public Repository? Find(string path) => _all.Find(r => IsAt(r, path));

    public void Add(IEnumerable<Repository> repositories)
    {
        _all.AddRange(repositories.Where(r => Find(r.Path) == null));
        save(_all);
    }

    // Path is where it was so far.
    public void Replace(string path, Repository changed)
    {
        _all.RemoveAll(r => IsAt(r, path) || IsAt(r, changed.Path));
        _all.Add(changed);
        save(_all);
    }

    public void Remove(string path)
    {
        _all.RemoveAll(r => IsAt(r, path));
        save(_all);
    }

    public static (IReadOnlyList<Repository> Repositories, string? Warning) Load(string path) => JsonFile.Load(path, Deserialize, []);

    public static string Serialize(IReadOnlyList<Repository> repositories) => JsonFile.Write(json =>
    {
        json.WriteStartArray();
        foreach (var repository in repositories)
        {
            json.WriteStartObject();
            json.WriteString(nameof(Repository.Path), repository.Path);
            json.WriteString(nameof(Repository.Owner), repository.Owner);
            json.WriteString(nameof(Repository.Group), repository.Group);
            json.WriteBoolean(nameof(Repository.IsPinned), repository.IsPinned);
            json.WriteNumber(nameof(Repository.OpenedAt), repository.OpenedAt);
            json.WriteString(nameof(Repository.Summary), repository.Summary);
            json.WriteString(nameof(Repository.Description), repository.Description);
            json.WriteString(nameof(Repository.CoAuthors), repository.CoAuthors);
            json.WriteString(nameof(Repository.Editor), repository.Editor);
            json.WriteBoolean(nameof(Repository.IsWorktree), repository.IsWorktree);
            json.WriteStartArray(nameof(Repository.NewTags));
            foreach (var tag in repository.NewTags)
            {
                json.WriteStringValue(tag);
            }

            json.WriteEndArray();
            if (repository.Halfway is { } halfway)
            {
                json.WritePropertyName(nameof(Repository.Halfway));
                halfway.Write(json);
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
    });

    // Entries without a path are left out.
    public static IReadOnlyList<Repository> Deserialize(string text)
    {
        using var document = JsonFile.Parse(text);
        return document.RootElement.ValueKind != JsonValueKind.Array ? [] :
        [
            .. from json in document.RootElement.EnumerateArray()
               where json.ValueKind == JsonValueKind.Object
               let path = JsonFile.Text(json, nameof(Repository.Path))
               where !string.IsNullOrEmpty(path)
               select new Repository(path, JsonFile.Text(json, nameof(Repository.Owner)), JsonFile.Text(json, nameof(Repository.Group)),
                   JsonFile.Flag(json, nameof(Repository.IsPinned)) ?? false, (long)(JsonFile.Number(json, nameof(Repository.OpenedAt)) ?? 0),
                   JsonFile.Text(json, nameof(Repository.Summary)) ?? string.Empty, JsonFile.Text(json, nameof(Repository.Description)) ?? string.Empty)
               {
                   NewTags = JsonFile.Texts(json, nameof(Repository.NewTags)),
                   CoAuthors = JsonFile.Text(json, nameof(Repository.CoAuthors)) ?? string.Empty,
                   Editor = JsonFile.Text(json, nameof(Repository.Editor)),
                   IsWorktree = JsonFile.Flag(json, nameof(Repository.IsWorktree)) ?? false,
                   Halfway = HalfwayIn(json),
               },
        ];
    }

    private static Halfway? HalfwayIn(JsonElement json) => json.TryGetProperty(nameof(Repository.Halfway), out var halfway) ? Halfway.Read(halfway) : null;

    private static bool IsAt(Repository repository, string path) => string.Equals(repository.Path, path, StringComparison.OrdinalIgnoreCase);
}