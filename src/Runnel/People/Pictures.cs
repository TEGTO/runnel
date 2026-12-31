using Runnel.Native;
using Runnel.Settings;

namespace Runnel.People;

// The pictures that are on screen. Whoever draws asks for one and gets it if it is there already; if not, it is looked for in the background and Changed is called later.
// Find is as in PictureFinder. Post runs something on the window's thread.
internal sealed class Pictures(Func<string, string?, PictureSource, byte[]?> find, Action<Action> post, Action changed)
{
    // Many answers take a while, but few connections are enough.
    private const int MaxWorkers = 3;
    // About 1 MB of pixels.
    private const int MostKept = 500;
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(5);

    private sealed record Wanted(string Address, int Side, string? Host, PictureSource Source);

    // Without pixels while it is looked for and when there are none. RetryAt is only for those that could not be looked for.
    private sealed record Entry(uint[]? Pixels, long? RetryAt = null);

    private readonly Dictionary<Wanted, Entry> _entries = [];
    private readonly Lock _gate = new();
    // What was asked for last is on screen now.
    private readonly Stack<Wanted> _queue = [];
    private int _workers;
    private (string? Host, PictureSource Source)? _place;

    // Nothing is looked for before the host of the repository is known: addresses must not go to that of another one.
    public void Forget() => _place = null;

    public void Use(string? host, PictureSource source) => _place = (host?.ToLowerInvariant(), source);

    // As side x side pixels, or null.
    public uint[]? Of(Person person, int side)
    {
        if (_place is not { Source: not PictureSource.None } place || !person.Address.Contains('@'))
        {
            return null;
        }

        var wanted = new Wanted(person.Address.Trim().ToLowerInvariant(), side, place.Host, place.Source);
        if (_entries.TryGetValue(wanted, out var known) && !(known.RetryAt < Environment.TickCount64))
        {
            return known.Pixels;
        }

        if (_entries.Count >= MostKept)
        {
            _entries.Clear();
        }

        _entries[wanted] = new Entry(null);
        lock (_gate)
        {
            _queue.Push(wanted);
            if (_workers < MaxWorkers)
            {
                _workers++;
                _ = Task.Run(Work);
            }
        }

        return null;
    }

    private void Work()
    {
        while (Next() is { } wanted)
        {
            var file = find(wanted.Address, wanted.Host, wanted.Source);
            var pixels = file is { Length: > 0 } ? PictureDecoder.Decode(file, wanted.Side) : null;
            post(() =>
            {
                _entries[wanted] = new Entry(pixels, file == null ? Environment.TickCount64 + (long)Pause.TotalMilliseconds : null);
                if (pixels != null)
                {
                    changed();
                }
            });
        }
    }

    private Wanted? Next()
    {
        lock (_gate)
        {
            if (_queue.TryPop(out var next))
            {
                return next;
            }

            _workers--;
            return null;
        }
    }
}