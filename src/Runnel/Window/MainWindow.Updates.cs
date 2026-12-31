using Runnel.App;
using Windows.Win32;

namespace Runnel.Window;

// New versions of Runnel itself: fetched in the background, installed when the window is closed.
internal sealed unsafe partial class MainWindow
{
    private const nuint UpdateTimer = 10;
    // Not while everything else starts.
    private const uint FirstUpdateTime = 10 * 1000;
    // As in Desktop Plus.
    private const uint UpdateTime = 4 * 60 * 60 * 1000;

    private Update? _update;
    private bool _isUpdateHidden;

    private Notice? UpdateNotice => _update == null || _isUpdateHidden || !_settings.UpdatesItself
        ? null
        : new Notice($"Runnel *{_update.Version}* will be installed when you close this window.", Link: ("Restart now", () => Close(restarts: true)), Close: () =>
        {
            _isUpdateHidden = true;
            Redraw();
        });

    private void PlanUpdate(uint time)
    {
        _ = PInvoke.KillTimer(Handle, UpdateTimer);
        if (_settings.UpdatesItself && _services.FetchUpdate != null && _update == null)
        {
            _ = PInvoke.SetTimer(Handle, UpdateTimer, time, null);
        }
    }

    public void LookForUpdate()
    {
        _ = PInvoke.KillTimer(Handle, UpdateTimer);
        if (!_settings.UpdatesItself || _services.FetchUpdate is not { } fetch)
        {
            return;
        }

        Update? found = null;
        Do(() =>
        {
            found = fetch();
            return Task.CompletedTask;
        }, error =>
        {
            if (error != null)
            {
                _services.Log($"No update: {error}");
            }

            _update = found;
            PlanUpdate(UpdateTime);
            Redraw();
        });
    }

    private void InstallUpdate(bool restarts)
    {
        if (_update != null && _settings.UpdatesItself)
        {
            _services.InstallUpdate(_update, restarts);
        }
    }
}