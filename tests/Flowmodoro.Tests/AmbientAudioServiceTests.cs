using System;
using System.IO;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Xunit;

namespace Flowmodoro.Tests;

public class MockAudioPlayerBackend : IAudioPlayerBackend
{
    public bool IsPlaying { get; set; } = false;
    public bool IsPaused { get; set; } = false;
    public bool IsStopped { get; set; } = true;
    public Uri? OpenedUri { get; set; }
    public TimeSpan Position { get; set; } = TimeSpan.Zero;
    public double Volume { get; set; } = 0.6;
    public event EventHandler? MediaEnded;
    public event EventHandler<string>? MediaFailed;

    public void Open(Uri uri) => OpenedUri = uri;
    public void Play() { IsPlaying = true; IsPaused = false; IsStopped = false; }
    public void Pause() { IsPlaying = false; IsPaused = true; }
    public void Stop() { IsPlaying = false; IsStopped = true; }
    public void Close() { IsPlaying = false; }
    public void TriggerMediaEnded() => MediaEnded?.Invoke(this, EventArgs.Empty);
    public void TriggerMediaFailed(string reason = "Decode failed") => MediaFailed?.Invoke(this, reason);
    public void Dispose() => Close();
}

public class AmbientAudioServiceTests
{
    private (StorageService storage, TimerEngine engine, AmbientAudioService service, MockAudioPlayerBackend mockBackend, string dummyFile, string tempDir) CreateFixture()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "FlowmodoroAmbientTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string dummyFile = Path.Combine(tempDir, "focus_ambient.mp3");
        File.WriteAllText(dummyFile, "dummy mp3 content");

        var storage = new StorageService(tempDir);
        storage.Settings.AmbientSoundEnabled = false;
        storage.Settings.AmbientSoundVolume = 0.6;
        storage.Settings.AmbientAutoStartWithFlow = true;

        var engine = new TimerEngine(storage);
        var mockBackend = new MockAudioPlayerBackend();
        var service = new AmbientAudioService(storage, engine, mockBackend);
        service.SetTrackPath(dummyFile);

        return (storage, engine, service, mockBackend, dummyFile, tempDir);
    }

    [Fact]
    public void NewFocusSession_StrictlyResetsPositionToZero_AndPlaysIfEnabled()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            service.IsEnabled = true;
            mockBackend.Position = TimeSpan.FromMinutes(23); // Simulate midpoint from elsewhere

            engine.StartFocus();

            Assert.Equal(TimeSpan.Zero, mockBackend.Position);
            Assert.True(mockBackend.IsPlaying);
            Assert.True(service.IsPlaying);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void NewFocusSession_DoesNotPlay_WhenDisabledByDefault()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            Assert.False(service.IsEnabled);
            mockBackend.Position = TimeSpan.FromMinutes(10);

            engine.StartFocus();

            Assert.Equal(TimeSpan.Zero, mockBackend.Position);
            Assert.False(mockBackend.IsPlaying);
            Assert.False(service.IsPlaying);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void InterruptionSafePause_PreservesCurrentPosition_AndResumeDoesNotSeekToZero()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            service.IsEnabled = true;
            engine.StartFocus();

            // Simulate listening up to minute 18
            mockBackend.Position = TimeSpan.FromMinutes(18);

            // Trigger interruption pause (Ctrl+Alt+P)
            engine.PauseFocus();

            Assert.False(mockBackend.IsPlaying);
            Assert.True(mockBackend.IsPaused);
            Assert.Equal(TimeSpan.FromMinutes(18), mockBackend.Position);

            // Resume focus
            engine.ResumeFocus();

            Assert.True(mockBackend.IsPlaying);
            Assert.Equal(TimeSpan.FromMinutes(18), mockBackend.Position); // Exactly preserved!
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void SessionEnded_BreakOrIdle_StopsAndRewindsToZero()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            service.IsEnabled = true;
            engine.StartFocus();
            mockBackend.Position = TimeSpan.FromMinutes(35);

            // Settle focus by taking a break
            engine.TakeBreak();

            Assert.False(mockBackend.IsPlaying);
            Assert.True(mockBackend.IsStopped);
            Assert.Equal(TimeSpan.Zero, mockBackend.Position);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void MediaEnded_LoopsBackToZeroWhenInFocus()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            service.IsEnabled = true;
            engine.StartFocus();

            mockBackend.Position = TimeSpan.FromMinutes(50);

            // Simulate reaching end of track
            mockBackend.TriggerMediaEnded();

            Assert.Equal(TimeSpan.Zero, mockBackend.Position);
            Assert.True(mockBackend.IsPlaying);
            Assert.True(service.IsPlaying);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void MediaEnded_StopsWhenNotInFocus()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            service.IsEnabled = true;
            // Timer is in Idle
            mockBackend.Position = TimeSpan.FromMinutes(50);

            mockBackend.TriggerMediaEnded();

            Assert.Equal(TimeSpan.Zero, mockBackend.Position);
            Assert.False(mockBackend.IsPlaying);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void Volume_ClampsProperly_AndAdjustsWithDelta()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            service.SetVolume(0.5);
            Assert.Equal(0.5, service.Volume, 2);

            service.AdjustVolume(0.1);
            Assert.Equal(0.6, service.Volume, 2);

            service.AdjustVolume(1.0);
            Assert.Equal(1.0, service.Volume, 2);

            service.AdjustVolume(-1.5);
            Assert.Equal(0.0, service.Volume, 2);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void Toggle_TogglesEnabledAndPersistsSettings()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            Assert.False(service.IsEnabled);
            Assert.False(storage.Settings.AmbientSoundEnabled);

            service.Toggle();
            Assert.True(service.IsEnabled);
            Assert.True(storage.Settings.AmbientSoundEnabled);

            service.Toggle();
            Assert.False(service.IsEnabled);
            Assert.False(storage.Settings.AmbientSoundEnabled);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void Volume_InitializedAt100Percent_StrictlyAppliedToBackendOnConstructionAndPlay()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "FlowmodoroAmbientTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string dummyFile = Path.Combine(tempDir, "focus_ambient.mp3");
        File.WriteAllText(dummyFile, "dummy mp3 content");

        var storage = new StorageService(tempDir);
        storage.Settings.AmbientSoundEnabled = true;
        storage.Settings.AmbientSoundVolume = 1.0;
        storage.Settings.AmbientAutoStartWithFlow = false;

        var engine = new TimerEngine(storage);
        var mockBackend = new MockAudioPlayerBackend();
        mockBackend.Volume = 0.5;

        var service = new AmbientAudioService(storage, engine, mockBackend);
        service.SetTrackPath(dummyFile);

        try
        {
            Assert.Equal(1.0, mockBackend.Volume, 2);

            mockBackend.Volume = 0.6;

            service.Play();

            Assert.Equal(1.0, mockBackend.Volume, 2);
            Assert.True(mockBackend.IsPlaying);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void SetCustomTrackPath_PersistsCustomFileAndFallsBackWhenCleared()
    {
        var (storage, engine, service, _, _, tempDir) = CreateFixture();
        try
        {
            string customTrack = Path.Combine(tempDir, "rain_on_roof.mp3");
            File.WriteAllText(customTrack, "custom ambient audio");

            service.SetCustomTrackPath(customTrack);
            Assert.Equal(customTrack, storage.Settings.AmbientCustomFile);
            Assert.Equal(customTrack, service.TrackPath);
            Assert.True(service.HasTrackFile);

            var reloaded = new StorageService(tempDir);
            Assert.Equal(customTrack, reloaded.Settings.AmbientCustomFile);

            service.SetCustomTrackPath(null);
            Assert.Null(storage.Settings.AmbientCustomFile);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void DisablingAmbientAudio_StopsActivePlayback_AndMediaFailedClearsPlayingState()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            service.IsEnabled = true;
            service.Play();
            Assert.True(service.IsPlaying);
            Assert.True(mockBackend.IsPlaying);

            // Disabling ambient audio stops playback immediately
            service.IsEnabled = false;
            Assert.False(service.IsPlaying);
            Assert.False(mockBackend.IsPlaying);

            // Decoding failure clears IsPlaying and records readable error
            service.IsEnabled = true;
            service.Play();
            mockBackend.TriggerMediaFailed("Unsupported codec");
            Assert.False(service.IsPlaying);
            Assert.Equal("Unsupported codec", service.LastPlaybackError);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void MissingAmbientAudioFile_DoesNotPlayOrEnableOnFocusStart()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "FlowmodoroNoAmbient_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var storage = new StorageService(tempDir);
        storage.Settings.AmbientAutoStartWithFlow = true;
        var engine = new TimerEngine(storage);
        var mockBackend = new MockAudioPlayerBackend();
        var service = new AmbientAudioService(storage, engine, mockBackend);
        try
        {
            Assert.False(service.HasTrackFile);
            service.Play();
            Assert.False(service.IsPlaying);
            Assert.False(mockBackend.IsPlaying);

            engine.StartFocus();
            Assert.False(service.IsEnabled);
            Assert.False(service.IsPlaying);
            Assert.False(mockBackend.IsPlaying);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void AutoStartDisabled_DoesNotAutoPlayOnFocusStart_EvenWhenModuleEnabled()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            service.IsEnabled = true;
            storage.Settings.AmbientAutoStartWithFlow = false;

            engine.StartFocus();

            Assert.False(service.IsPlaying);
            Assert.False(mockBackend.IsPlaying);

            // Manual toggle via HUD drawer starts playback without turning off the module
            service.ToggleMute();
            Assert.True(service.IsEnabled);
            Assert.True(service.IsPlaying);
            Assert.True(mockBackend.IsPlaying);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void ToggleMute_PausesAndResumesWithoutDisablingModule()
    {
        var (storage, engine, service, mockBackend, _, tempDir) = CreateFixture();
        try
        {
            service.IsEnabled = true;
            engine.StartFocus();
            Assert.True(service.IsPlaying);

            // Mute from HUD -> stops playback, sets IsMuted, keeps module enabled (HUD button stays visible)
            service.ToggleMute();
            Assert.True(service.IsEnabled);
            Assert.True(storage.Settings.AmbientSoundEnabled);
            Assert.True(service.IsMuted);
            Assert.False(service.IsPlaying);
            Assert.True(mockBackend.IsPaused);

            // Unmute from HUD -> resumes playback immediately during Focus
            service.ToggleMute();
            Assert.True(service.IsEnabled);
            Assert.False(service.IsMuted);
            Assert.True(service.IsPlaying);
            Assert.True(mockBackend.IsPlaying);
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }
}
