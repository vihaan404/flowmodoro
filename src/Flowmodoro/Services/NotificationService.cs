using System;
using System.Windows.Forms;
using Flowmodoro.Models;

namespace Flowmodoro.Services;

public class NotificationService
{
    private readonly AppSettings _settings;
    private NotifyIcon? _notifyIcon;

    public NotificationService(AppSettings settings)
    {
        _settings = settings;
        SoundHelper.EnsureInitialized();
    }

    public void SetNotifyIcon(NotifyIcon notifyIcon)
    {
        _notifyIcon = notifyIcon;
    }

    public void Notify(string title, string message)
    {
        if (_settings.ShowToast && _notifyIcon != null)
        {
            _notifyIcon.ShowBalloonTip(3000, title, message, ToolTipIcon.Info);
        }
    }

    public void PlayFocusStart()
    {
        if (!_settings.PlaySound) return;
        SoundHelper.Play(_settings.FocusStartSound, _settings.FocusStartCustomFile, _settings.Volume);
    }

    public void PlayBreakStart()
    {
        if (!_settings.PlaySound) return;
        SoundHelper.Play(_settings.BreakStartSound, _settings.BreakStartCustomFile, _settings.Volume);
    }

    public void PlayOvertimeAlert()
    {
        if (!_settings.PlaySound) return;
        SoundHelper.Play(_settings.OvertimeSound, _settings.OvertimeCustomFile, _settings.Volume);
    }

    public void PlayTestSound(string soundName, string? customFile, double volume)
    {
        SoundHelper.Play(soundName, customFile, volume);
    }
}
