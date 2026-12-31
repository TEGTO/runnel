namespace Runnel.People;

internal sealed record MadeBy(IReadOnlyList<Person> People, DateTimeOffset At);