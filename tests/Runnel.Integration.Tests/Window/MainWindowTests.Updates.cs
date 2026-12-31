using Runnel.App;
using Runnel.Settings;
using Runnel.Window;

namespace Runnel.Integration.Tests.Window;

public sealed partial class MainWindowTests
{
    private readonly List<(Update Update, bool Restarts)> _installed = [];
    private static readonly Update Newer = new(new Version(9, 8, 7), "a.nupkg");

    [Test]
    public void Update_Found_IsInstalledWhenTheWindowCloses()
    {
        UseUpdates(() => Newer);

        _window.LookForUpdate();
        PumpUntil(() => _window.Notice != null);
        var text = _window.Notice!.Text;
        _ = SendMessageW(Handle, WmClose, 0, 0);

        Assert.That((text, _installed.Single()), Is.EqualTo(("Runnel *9.8.7* will be installed when you close this window.", (Newer, false))));
    }

    [Test]
    public void Update_RestartNow_ClosesAndStartsAgain()
    {
        UseUpdates(() => Newer);
        _window.LookForUpdate();
        PumpUntil(() => _window.Notice != null);

        _window.Notice!.Link!.Value.Click();

        Assert.That(_installed.Single(), Is.EqualTo((Newer, true)));
    }

    [Test]
    public void Update_SwitchedOff_AsksNobody()
    {
        var asked = 0;
        UseUpdates(() =>
        {
            asked++;
            return Newer;
        }, isOn: false);

        _window.LookForUpdate();
        _ = SendMessageW(Handle, WmClose, 0, 0);

        Assert.That((asked, _installed.Count), Is.EqualTo((0, 0)));
    }

    [Test]
    public void Update_GitHubNotReached_SaysNothing()
    {
        var logged = new List<string>();
        UseUpdates(() => throw new IOException("no answer"), log: logged.Add);

        _window.LookForUpdate();
        PumpUntil(() => logged.Count > 0);
        var notice = _window.Notice;
        _ = SendMessageW(Handle, WmClose, 0, 0);

        Assert.That((notice, _installed.Count, logged.Single()), Is.EqualTo(((Notice?)null, 0, "No update: no answer")));
    }

    private void UseUpdates(Func<Update?> fetch, bool isOn = true, Action<string>? log = null)
    {
        _window.Dispose();
        _installed.Clear();
        _window = new MainWindow(new AppSettings { FetchMinutes = 0, Theme = Theme.Dark, Window = Place, UpdatesItself = isOn }, Services() with { FetchUpdate = fetch, InstallUpdate = (update, restarts) => _installed.Add((update, restarts)), Log = log ?? (_ => { }) });
        _window.Show();
    }
}