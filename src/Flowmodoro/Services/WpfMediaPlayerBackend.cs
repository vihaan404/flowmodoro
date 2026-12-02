using System;
using System.Windows.Media;

namespace Flowmodoro.Services;

public class WpfMediaPlayerBackend : IAudioPlayerBackend
{
    private readonly MediaPlayer _player = new();
    private bool _disposed = false;
    private double _volume = 0.6;

    public event EventHandler? MediaEnded
    {
        add => _player.MediaEnded += value;
        remove => _player.MediaEnded -= value;
    }

    public event EventHandler<string>? MediaFailed;

    public WpfMediaPlayerBackend()
    {
        _player.MediaOpened += (s, e) => ApplyVolume();
        _player.MediaFailed += (s, e) => MediaFailed?.Invoke(this, e.ErrorException?.Message ?? "Unable to decode audio file");
    }

    public TimeSpan Position
    {
        get
        {
            try { return _player.Position; }
            catch { return TimeSpan.Zero; }
        }
        set
        {
            try { _player.Position = value; }
            catch { }
        }
    }

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0.0, 1.0);
            ApplyVolume();
        }
    }

    public void Open(Uri uri)
    {
        try
        {
            _player.Open(uri);
            ApplyVolume();
        }
        catch { }
    }

    public void Play()
    {
        try
        {
            ApplyVolume();
            _player.Play();
        }
        catch { }
    }

    public void Pause()
    {
        try { _player.Pause(); }
        catch { }
    }

    public void Stop()
    {
        try { _player.Stop(); }
        catch { }
    }

    public void Close()
    {
        try { _player.Close(); }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _player.Stop();
            _player.Close();
        }
        catch { }
    }

    private void ApplyVolume()
    {
        try
        {
            if (_player.Dispatcher.CheckAccess())
            {
                _player.Volume = _volume;
            }
            else
            {
                _player.Dispatcher.Invoke(() =>
                {
                    try { _player.Volume = _volume; } catch { }
                });
            }
        }
        catch { }
    }
}
