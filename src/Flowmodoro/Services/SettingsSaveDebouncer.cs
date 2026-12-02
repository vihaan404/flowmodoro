using System;
using System.Windows.Threading;

namespace Flowmodoro.Services;

internal sealed class SettingsSaveDebouncer
{
    private readonly StorageService _storage;
    private readonly DispatcherTimer _timer;
    private long? _pendingRevision;

    public SettingsSaveDebouncer(StorageService storage)
    {
        _storage = storage;
        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _timer.Tick += OnTick;
    }

    public void RequestSave()
    {
        _pendingRevision = _storage.SettingsRevision;
        _timer.Stop();
        _timer.Start();
    }

    public void Flush()
    {
        _timer.Stop();

        // An immediate settings write also saves any edits waiting here.
        if (_pendingRevision == _storage.SettingsRevision)
            _storage.SaveSettings();

        _pendingRevision = null;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        try
        {
            Flush();
        }
        catch (Exception ex)
        {
            App.Log($"[Settings] Deferred save failed: {ex.Message}");
        }
    }
}
