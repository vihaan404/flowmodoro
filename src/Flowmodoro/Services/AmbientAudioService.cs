using System;
using System.IO;
using Flowmodoro.Models;

namespace Flowmodoro.Services;

public class AmbientAudioService : IDisposable
{
    private readonly StorageService _storage;
    private readonly TimerEngine _engine;
    private readonly IAudioPlayerBackend _backend;
    private readonly Action _requestSettingsSave;
    private readonly bool _ownsBackend;

    private string? _resolvedTrackPath;
    private bool _isLoaded = false;
    private bool _isDisposed = false;
    private bool _wasPlayingBeforePause = false;
    private TimerState _lastState = TimerState.Idle;

    public event Action? StatusChanged;

    public bool IsMuted { get; private set; } = false;

    public bool IsEnabled
    {
        get => _storage.Settings.AmbientSoundEnabled;
        set
        {
            if (_storage.Settings.AmbientSoundEnabled != value)
            {
                _storage.Settings.AmbientSoundEnabled = value;
                if (value)
                {
                    IsMuted = false;
                }
                _storage.SaveSettings();
                if (!value && IsPlaying)
                {
                    Stop();
                    return;
                }
                StatusChanged?.Invoke();
            }
            else if (!value && IsPlaying)
            {
                Stop();
            }
        }
    }

    public string? LastPlaybackError { get; private set; }

    public double Volume
    {
        get => Math.Clamp(_storage.Settings.AmbientSoundVolume, 0.0, 1.0);
        set
        {
            double clamped = Math.Clamp(value, 0.0, 1.0);
            if (Math.Abs(_storage.Settings.AmbientSoundVolume - clamped) > 0.001)
            {
                _storage.Settings.AmbientSoundVolume = clamped;
                _backend.Volume = clamped;
                _requestSettingsSave();
                StatusChanged?.Invoke();
            }
        }
    }

    public bool IsPlaying { get; private set; } = false;

    public bool HasTrackFile => !string.IsNullOrEmpty(_resolvedTrackPath) && File.Exists(_resolvedTrackPath);

    public string? TrackPath => _resolvedTrackPath;

    public TimeSpan Position
    {
        get => _backend.Position;
        set => _backend.Position = value;
    }

    public AmbientAudioService(
        StorageService storage,
        TimerEngine engine,
        IAudioPlayerBackend? backend = null,
        Action? requestSettingsSave = null)
    {
        _storage = storage;
        _engine = engine;
        _requestSettingsSave = requestSettingsSave ?? storage.SaveSettings;

        if (backend != null)
        {
            _backend = backend;
            _ownsBackend = false;
        }
        else
        {
            _backend = new WpfMediaPlayerBackend();
            _ownsBackend = true;
        }

        _backend.MediaEnded += OnMediaEnded;
        _backend.MediaFailed += OnMediaFailed;
        _backend.Volume = Volume;

        ResolveTrackPath();

        // Wire engine events
        _engine.FocusStarted += OnEngineFocusStarted;
        _engine.StateChanged += OnEngineStateChanged;
        _lastState = _engine.CurrentState;
    }

    public void ResolveTrackPath()
    {
        string? customFile = _storage.Settings.AmbientCustomFile;
        if (!string.IsNullOrWhiteSpace(customFile) && File.Exists(customFile))
        {
            _resolvedTrackPath = customFile;
            return;
        }

        string appDataSounds = Path.Combine(
            _storage.DataDirectory,
            "Sounds"
        );

        string[] candidates = new[]
        {
            Path.Combine(appDataSounds, "focus_ambient.mp3"),
            Path.Combine(appDataSounds, "focus_ambient.m4a"),
            Path.Combine(appDataSounds, "focus_ambient.wav"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Sounds", "focus_ambient.mp3"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Sounds", "focus_ambient.m4a"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "focus_ambient.mp3"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "focus_ambient.m4a")
        };

        foreach (string candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                _resolvedTrackPath = candidate;
                return;
            }
        }

        // If user set a custom path that doesn't currently exist, surface that path; otherwise default appdata path
        _resolvedTrackPath = !string.IsNullOrWhiteSpace(customFile)
            ? customFile
            : Path.Combine(appDataSounds, "focus_ambient.mp3");
    }

    public void SetCustomTrackPath(string? customPath)
    {
        bool wasPlaying = IsPlaying;
        if (wasPlaying)
        {
            Stop();
        }

        _storage.Settings.AmbientCustomFile = string.IsNullOrWhiteSpace(customPath) ? null : customPath.Trim();
        _storage.SaveSettings();
        _isLoaded = false;
        LastPlaybackError = null;
        ResolveTrackPath();
        StatusChanged?.Invoke();

        if (wasPlaying && HasTrackFile)
        {
            Play();
        }
    }

    public void SetTrackPath(string path)
    {
        _resolvedTrackPath = path;
        _isLoaded = false;
    }

    private void EnsureTrackLoaded()
    {
        if (_isLoaded || !HasTrackFile) return;

        try
        {
            _backend.Open(new Uri(_resolvedTrackPath!, UriKind.Absolute));
            _backend.Volume = Volume;
            _isLoaded = true;
        }
        catch { }
    }

    public void Toggle()
    {
        IsEnabled = !IsEnabled;

        if (IsEnabled)
        {
            IsMuted = false;
            if (_engine.CurrentState == TimerState.Focus)
            {
                Play();
            }
        }
        else
        {
            Pause();
        }

        StatusChanged?.Invoke();
    }

    public void ToggleMute()
    {
        if (!IsEnabled) return;

        if (IsPlaying)
        {
            IsMuted = true;
            Pause();
            return;
        }

        if (IsMuted)
        {
            IsMuted = false;
            if (_engine.CurrentState == TimerState.Focus && HasTrackFile)
            {
                Play();
                return;
            }
            StatusChanged?.Invoke();
            return;
        }

        if (_engine.CurrentState == TimerState.Focus && HasTrackFile)
        {
            Play();
            return;
        }

        IsMuted = true;
        StatusChanged?.Invoke();
    }

    public void SetVolume(double volume)
    {
        Volume = volume;
    }

    public void AdjustVolume(double delta)
    {
        Volume = Math.Clamp(Volume + delta, 0.0, 1.0);
    }

    public void Play()
    {
        if (!HasTrackFile)
        {
            IsPlaying = false;
            StatusChanged?.Invoke();
            return;
        }

        LastPlaybackError = null;
        EnsureTrackLoaded();
        try
        {
            _backend.Volume = Volume;
            _backend.Play();
            IsPlaying = true;
        }
        catch (Exception ex)
        {
            IsPlaying = false;
            LastPlaybackError = ex.Message;
        }

        StatusChanged?.Invoke();
    }

    public void Pause()
    {
        try
        {
            _backend.Pause();
            IsPlaying = false;
        }
        catch { }

        StatusChanged?.Invoke();
    }

    public void Stop()
    {
        try
        {
            _backend.Stop();
            IsPlaying = false;
        }
        catch { }

        StatusChanged?.Invoke();
    }

    public void OnNewFocusSessionStarted()
    {
        _wasPlayingBeforePause = false;
        try
        {
            _backend.Position = TimeSpan.Zero;
        }
        catch { }

        if (IsEnabled && !IsMuted && _storage.Settings.AmbientAutoStartWithFlow && HasTrackFile)
        {
            Play();
        }
        else
        {
            if (IsPlaying)
            {
                Stop();
                return;
            }
            StatusChanged?.Invoke();
        }
    }

    public void OnFocusPaused()
    {
        _wasPlayingBeforePause = IsPlaying;
        Pause();
    }

    public void OnFocusResumed()
    {
        bool shouldResume = _wasPlayingBeforePause;
        _wasPlayingBeforePause = false;
        if (IsEnabled && !IsMuted && shouldResume)
        {
            Play();
        }
    }

    public void OnSessionEnded()
    {
        _wasPlayingBeforePause = false;
        Stop();
        try
        {
            _backend.Position = TimeSpan.Zero;
        }
        catch { }

        StatusChanged?.Invoke();
    }

    private void OnMediaFailed(object? sender, string errorMessage)
    {
        if (_isDisposed) return;
        IsPlaying = false;
        _isLoaded = false;
        LastPlaybackError = string.IsNullOrWhiteSpace(errorMessage) ? "Unsupported audio format" : errorMessage;
        StatusChanged?.Invoke();
    }

    private void OnMediaEnded(object? sender, EventArgs e)
    {
        if (_engine.CurrentState == TimerState.Focus && IsEnabled && !IsMuted)
        {
            // Seamless 50m loop: seek to 00:00 and continue playing
            _backend.Position = TimeSpan.Zero;
            _backend.Play();
            IsPlaying = true;
        }
        else
        {
            _backend.Stop();
            _backend.Position = TimeSpan.Zero;
            IsPlaying = false;
        }

        StatusChanged?.Invoke();
    }

    private void OnEngineFocusStarted()
    {
        OnNewFocusSessionStarted();
    }

    private void OnEngineStateChanged()
    {
        TimerState currentState = _engine.CurrentState;

        if (currentState == TimerState.Paused)
        {
            OnFocusPaused();
        }
        else if (currentState == TimerState.Focus)
        {
            if (_lastState == TimerState.Paused)
            {
                OnFocusResumed();
            }
        }
        else if (currentState == TimerState.Break ||
                 currentState == TimerState.Drift ||
                 currentState == TimerState.Idle)
        {
            if (_lastState == TimerState.Focus || _lastState == TimerState.Paused)
            {
                OnSessionEnded();
            }
        }

        _lastState = currentState;
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;

        try
        {
            _engine.FocusStarted -= OnEngineFocusStarted;
            _engine.StateChanged -= OnEngineStateChanged;
            _backend.MediaEnded -= OnMediaEnded;
            _backend.MediaFailed -= OnMediaFailed;

            if (_ownsBackend)
            {
                _backend.Dispose();
            }
        }
        catch { }
    }
}
