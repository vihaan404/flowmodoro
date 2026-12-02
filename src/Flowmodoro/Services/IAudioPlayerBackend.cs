using System;

namespace Flowmodoro.Services;

public interface IAudioPlayerBackend : IDisposable
{
    void Open(Uri uri);
    void Play();
    void Pause();
    void Stop();
    void Close();
    TimeSpan Position { get; set; }
    double Volume { get; set; }
    event EventHandler? MediaEnded;
    event EventHandler<string>? MediaFailed;
}
