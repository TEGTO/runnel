using Runnel.Native;
using System.Net;
using System.Net.Sockets;

namespace Runnel.Integration.Tests.Native;

public sealed class WebTests
{
    private readonly List<string> _seen = [];
    private HttpListener _host = null!;
    private Uri _address = null!;
    private Web _web = null!;

    [SetUp]
    public void SetUp()
    {
        _seen.Clear();
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        _address = new Uri($"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}/");
        probe.Stop();
        _host = new HttpListener();
        _host.Prefixes.Add(_address.AbsoluteUri);
        _host.Start();
        _ = AnswerAsync(_host);
        _web = new Web(Web.ForPictures);
    }

    [TearDown]
    public void TearDown()
    {
        _web.Dispose();
        _host.Close();
    }

    [Test]
    public void Get_Page_ReturnsItsStatusAndContent()
    {
        var found = _web.Get(new Uri(_address, "size/100000?a=b%40c"))!;
        var missing = _web.Get(new Uri(_address, "status/404"))!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((found.Status, found.Body.Length, missing.Status), Is.EqualTo((200, 100_000, 404)));
            Assert.That(_seen[0], Is.EqualTo("/size/100000?a=b%40c Runnel - -"));
        }
    }

    [Test]
    public void Get_HostWantsToKnowWhoAsks_IsNotTold()
    {
        var refused = _web.Get(new Uri(_address, "status/401"))!;
        _ = _web.Get(new Uri(_address, "size/1"));

        Assert.That((refused.Status, string.Join('|', _seen)), Is.EqualTo((401, "/status/401 Runnel - -|/size/1 Runnel - -")));
    }

    [Test]
    public void Get_HostSendsElsewhere_DoesNotGoThere()
    {
        var answer = _web.Get(new Uri(_address, "status/302"))!;

        Assert.That((answer.Status, _seen.Count), Is.EqualTo((302, 1)));
    }

    [Test]
    public void Get_LimitsForUpdates_FollowsAndReadsMore()
    {
        using var web = new Web(Web.ForUpdates);
        using var target = new MemoryStream();

        var moved = web.Get(new Uri(_address, "status/302"))!;
        var status = web.Get(new Uri(_address, "size/3000000"), target);

        Assert.That((moved.Status, moved.Body.Length, status, target.Length), Is.EqualTo((200, 1, 200, 3_000_000)));
    }

    [Test]
    public void Get_TooLongOrNobodyThere_IsNull()
    {
        var tooLong = _web.Get(new Uri(_address, "size/3000000"));
        _host.Stop();

        Assert.That((tooLong, _web.Get(_address)), Is.EqualTo(((WebAnswer?)null, (WebAnswer?)null)));
    }

    // "size/<bytes>" or "status/<number>", and a cookie with each.
    private async Task AnswerAsync(HttpListener host)
    {
        while (host.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await host.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            var (asked, answer) = (context.Request, context.Response);
            _seen.Add($"{asked.RawUrl} {asked.UserAgent} {asked.Headers["Cookie"] ?? "-"} {asked.Headers["Authorization"] ?? "-"}");
            var parts = asked.Url!.Segments;
            answer.AddHeader("Set-Cookie", "a=b; path=/");
            try
            {
                if (parts[1] == "status/")
                {
                    answer.StatusCode = int.Parse(parts[2], null);
                    answer.AddHeader("WWW-Authenticate", "Negotiate");
                    answer.AddHeader("Location", "/size/1");
                }
                else
                {
                    await answer.OutputStream.WriteAsync(new byte[int.Parse(parts[2], null)]);
                }

                answer.Close();
            }
            catch (HttpListenerException)
            {
                // Runnel has read enough.
            }
        }
    }
}