using Runnel.Settings;
using System.Text.Json;

namespace Runnel.Git;

// Name is what it is called while it has stopped with conflicts. IsRewritten: commits were replaced, so a push has to be forced.
internal sealed record Rewriting(string Name, OperationKind Kind, Rewrite Rewrite, string Success, string Undone, bool IsRewritten);

// What Git doesn't know about an operation that has stopped, kept so that it can be finished or aborted after a restart too.
internal sealed record Halfway(Carried? Carried, Rewriting? Pending)
{
    public void Write(Utf8JsonWriter json)
    {
        json.WriteStartObject();
        if (Carried != null)
        {
            json.WriteStartObject(nameof(Carried));
            json.WriteString(nameof(Carried.Commit), Carried.Commit);
            json.WriteString(nameof(Carried.From), Carried.From);
            json.WriteStartArray(nameof(Carried.LeftOut));
            foreach (var file in Carried.LeftOut)
            {
                json.WriteStringValue(file);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        if (Pending is { Rewrite: var rewrite })
        {
            json.WriteStartObject(nameof(Pending));
            json.WriteString(nameof(Pending.Name), Pending.Name);
            json.WriteString(nameof(Pending.Kind), Pending.Kind.ToString());
            json.WriteString(nameof(Pending.Success), Pending.Success);
            json.WriteString(nameof(Pending.Undone), Pending.Undone);
            json.WriteBoolean(nameof(Pending.IsRewritten), Pending.IsRewritten);
            json.WriteString(nameof(rewrite.Branch), rewrite.Branch);
            json.WriteString(nameof(rewrite.Before), rewrite.Before);
            json.WriteString(nameof(rewrite.From), rewrite.From);
            json.WriteBoolean(nameof(rewrite.IsNew), rewrite.IsNew);
            json.WriteString(nameof(rewrite.Stash), rewrite.Stash);
            json.WriteEndObject();
        }

        json.WriteEndObject();
    }

    // Null when anything that is needed is missing.
    public static Halfway? Read(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var (carried, pending) = (ReadCarried(json), ReadPending(json));
        return carried == null && pending == null ? null : new Halfway(carried, pending);
    }

    private static Carried? ReadCarried(JsonElement json) =>
        json.TryGetProperty(nameof(Carried), out var carried) && carried.ValueKind == JsonValueKind.Object
        && JsonFile.Text(carried, nameof(Carried.Commit)) is { } commit && JsonFile.Text(carried, nameof(Carried.From)) is { } from
            ? new Carried(commit, from, JsonFile.Texts(carried, nameof(Carried.LeftOut)))
            : null;

    private static Rewriting? ReadPending(JsonElement json) =>
        json.TryGetProperty(nameof(Pending), out var pending) && pending.ValueKind == JsonValueKind.Object
        && JsonFile.Text(pending, nameof(Pending.Name)) is { } name && JsonFile.Name<OperationKind>(pending, nameof(Pending.Kind)) is { } kind && JsonFile.Text(pending, nameof(Rewrite.Before)) is { } before
            ? new Rewriting(name, kind, new Rewrite(JsonFile.Text(pending, nameof(Rewrite.Branch)), before, Outcome: Outcome.Stopped)
            {
                From = JsonFile.Text(pending, nameof(Rewrite.From)),
                IsNew = JsonFile.Flag(pending, nameof(Rewrite.IsNew)) ?? false,
                Stash = JsonFile.Text(pending, nameof(Rewrite.Stash)),
            }, JsonFile.Text(pending, nameof(Pending.Success)) ?? string.Empty, JsonFile.Text(pending, nameof(Pending.Undone)) ?? string.Empty, JsonFile.Flag(pending, nameof(Pending.IsRewritten)) ?? false)
            : null;
}