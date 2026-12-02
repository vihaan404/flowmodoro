using System;

namespace Flowmodoro.Tests;

internal sealed class ManualTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    private long _timestamp;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override DateTimeOffset GetUtcNow() => utcNow;
    public override long GetTimestamp() => _timestamp;

    public void Advance(TimeSpan elapsed)
    {
        utcNow += elapsed;
        _timestamp += elapsed.Ticks;
    }

    public void AdjustWallClock(TimeSpan adjustment) => utcNow += adjustment;
}
