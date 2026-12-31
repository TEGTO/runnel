using Windows.Win32;
using Windows.Win32.Networking.WinHttp;

namespace Runnel.Native;

internal sealed record WebAnswer(int Status, byte[] Body);

// An answer that is longer, or takes longer, is none.
internal readonly record struct WebLimits(int MaxBytes, TimeSpan MostTime, bool FollowsRedirects = false);

// Reads files from the web, through WinHTTP: the client of .NET would make the program several MB larger. Neither cookies nor passwords are sent, also not those of Windows, and nobody can pass a question on to another host unless that is wanted.
internal sealed unsafe class Web(WebLimits limits) : IDisposable
{
    private const int PartBytes = 16 << 10;
    private const int Patience = 5000;

    public static readonly WebLimits ForPictures = new(1 << 20, TimeSpan.FromSeconds(15));
    // GitHub keeps the files of releases on another host.
    public static readonly WebLimits ForUpdates = new(64 << 20, TimeSpan.FromMinutes(10), FollowsRedirects: true);

    private readonly void* _session = Open();

    private static void* Open()
    {
        void* session;
        fixed (char* name = "Runnel")
        {
            session = PInvoke.WinHttpOpen(name, WINHTTP_ACCESS_TYPE.WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, null, null, 0);
        }

        _ = PInvoke.WinHttpSetTimeouts(session, Patience, Patience, Patience, Patience);
        return session;
    }

    // Waits for the answer. Null when there was none, or a very long one.
    public WebAnswer? Get(Uri address)
    {
        using var body = new MemoryStream();
        return Get(address, body) is { } status ? new WebAnswer(status, body.ToArray()) : null;
    }

    // Returns the status.
    public int? Get(Uri address, Stream target)
    {
        void* connection = null;
        void* request = null;
        try
        {
            fixed (char* host = address.IdnHost, path = address.PathAndQuery)
            {
                var how = address.Scheme == Uri.UriSchemeHttps ? WINHTTP_OPEN_REQUEST_FLAGS.WINHTTP_FLAG_SECURE : 0;
                connection = PInvoke.WinHttpConnect(_session, host, (ushort)address.Port, 0);
                request = PInvoke.WinHttpOpenRequest(connection, null, path, null, null, null, how);
            }

            var off = PInvoke.WINHTTP_DISABLE_COOKIES | PInvoke.WINHTTP_DISABLE_AUTHENTICATION | (limits.FollowsRedirects ? 0 : PInvoke.WINHTTP_DISABLE_REDIRECTS);
            return request != null
                && PInvoke.WinHttpSetOption(request, PInvoke.WINHTTP_OPTION_DISABLE_FEATURE, &off, sizeof(uint))
                && PInvoke.WinHttpSendRequest(request, null, 0, null, 0, 0, 0)
                && PInvoke.WinHttpReceiveResponse(request, null)
                && Read(request, target)
                    ? StatusOf(request)
                    : null;
        }
        finally
        {
            _ = PInvoke.WinHttpCloseHandle(request);
            _ = PInvoke.WinHttpCloseHandle(connection);
        }
    }

    public void Dispose() => _ = PInvoke.WinHttpCloseHandle(_session);

    private static int StatusOf(void* request)
    {
        uint status;
        uint size = sizeof(uint);
        return PInvoke.WinHttpQueryHeaders(request, PInvoke.WINHTTP_QUERY_STATUS_CODE | PInvoke.WINHTTP_QUERY_FLAG_NUMBER, null, &status, &size, null) ? (int)status : 0;
    }

    private bool Read(void* request, Stream target)
    {
        var length = 0;
        var part = new byte[PartBytes];
        var until = Environment.TickCount64 + (long)limits.MostTime.TotalMilliseconds;
        while (length <= limits.MaxBytes && Environment.TickCount64 < until)
        {
            uint count;
            fixed (byte* start = part)
            {
                if (!PInvoke.WinHttpReadData(request, start, PartBytes, &count))
                {
                    return false;
                }
            }

            if (count == 0)
            {
                return true;
            }

            target.Write(part, 0, (int)count);
            length += (int)count;
        }

        return false;
    }
}