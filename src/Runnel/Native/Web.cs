using Windows.Win32;
using Windows.Win32.Networking.WinHttp;

namespace Runnel.Native;

internal sealed record WebAnswer(int Status, byte[] Body);

// Reads small files from the web, through WinHTTP: the client of .NET would make the program several MB larger. Neither cookies nor passwords are sent, also not those of Windows, and nobody can pass a question on to another host.
internal sealed unsafe class Web : IDisposable
{
    private const int MaxBytes = 1 << 20;
    private const int PartBytes = 16 << 10;
    private const int Patience = 5000;
    private static readonly TimeSpan MostTime = TimeSpan.FromSeconds(15);

    private readonly void* _session;

    public Web()
    {
        fixed (char* name = "Runnel")
        {
            _session = PInvoke.WinHttpOpen(name, WINHTTP_ACCESS_TYPE.WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, null, null, 0);
        }

        _ = PInvoke.WinHttpSetTimeouts(_session, Patience, Patience, Patience, Patience);
    }

    // Waits for the answer. Null when there was none, or a very long one.
    public WebAnswer? Get(Uri address)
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

            var off = PInvoke.WINHTTP_DISABLE_COOKIES | PInvoke.WINHTTP_DISABLE_AUTHENTICATION | PInvoke.WINHTTP_DISABLE_REDIRECTS;
            return request != null
                && PInvoke.WinHttpSetOption(request, PInvoke.WINHTTP_OPTION_DISABLE_FEATURE, &off, sizeof(uint))
                && PInvoke.WinHttpSendRequest(request, null, 0, null, 0, 0, 0)
                && PInvoke.WinHttpReceiveResponse(request, null)
                && Read(request) is { } body
                    ? new WebAnswer(StatusOf(request), body)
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

    private static byte[]? Read(void* request)
    {
        using var body = new MemoryStream();
        var part = new byte[PartBytes];
        var until = Environment.TickCount64 + (long)MostTime.TotalMilliseconds;
        while (body.Length <= MaxBytes && Environment.TickCount64 < until)
        {
            uint count;
            fixed (byte* start = part)
            {
                if (!PInvoke.WinHttpReadData(request, start, PartBytes, &count))
                {
                    return null;
                }
            }

            if (count == 0)
            {
                return body.ToArray();
            }

            body.Write(part, 0, (int)count);
        }

        return null;
    }
}