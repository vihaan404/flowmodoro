using System;
using Flowmodoro.Models;

namespace Flowmodoro.Services;

internal sealed class SessionTimer
{
    private readonly TimeProvider _clock;
    private long? _stateStartedAt;
    private long _elapsedAtStateStartMs;
    private long? _unstartedSince;
    private long _unstartedElapsedMs;

    public SessionTimer(TimeProvider clock)
    {
        _clock = clock;
        ResetWakeTime();
    }

    public TimerState State { get; private set; }
    public DateTime WakeTimeUtc { get; private set; }
    public long FocusMs => State is TimerState.Focus or TimerState.Paused ? StateElapsedMs : 0;
    public long DriftMs => State == TimerState.Drift ? StateElapsedMs : 0;
    public long BreakAllocationMs { get; private set; }
    public long BreakWithdrawnMs { get; private set; }
    public long BreakRemainingMs => State == TimerState.Break ? BreakAllocationMs - StateElapsedMs : 0;
    public long UnstartedMs => Math.Max(0, _unstartedElapsedMs + ElapsedSince(_unstartedSince));

    private long StateElapsedMs => _elapsedAtStateStartMs + ElapsedSince(_stateStartedAt);

    public void StartFocus(long elapsedMs = 0, bool running = true) =>
        EnterState(TimerState.Focus, elapsedMs, running);

    public void PauseFocus() => EnterState(TimerState.Paused, FocusMs, running: false);

    public void ResumeFocus() => StartFocus(FocusMs);

    public void StartBreak(long allocationMs, long withdrawnMs = 0, long elapsedMs = 0)
    {
        EnterState(TimerState.Break, elapsedMs);
        BreakAllocationMs = allocationMs;
        BreakWithdrawnMs = withdrawnMs;
    }

    public void ExtendBreak(long withdrawnMs)
    {
        BreakAllocationMs += withdrawnMs;
        BreakWithdrawnMs += withdrawnMs;
    }

    public void StartDrift(long elapsedMs = 0) => EnterState(TimerState.Drift, elapsedMs);

    public void ClearDrift() => EnterState(TimerState.Drift, 0, running: false);

    public void EnterIdle() => EnterState(TimerState.Idle, 0, running: false);

    public void ResetWakeTime(DateTime? utcTime = null)
    {
        DateTime nowUtc = _clock.GetUtcNow().UtcDateTime;
        WakeTimeUtc = utcTime ?? nowUtc;
        _unstartedElapsedMs = (long)(nowUtc - WakeTimeUtc).TotalMilliseconds;
        _unstartedSince = CountsAsUnstarted(State) ? _clock.GetTimestamp() : null;
    }

    private void EnterState(TimerState state, long elapsedMs, bool running = true)
    {
        if (CountsAsUnstarted(state))
        {
            _unstartedSince ??= _clock.GetTimestamp();
        }
        else if (_unstartedSince.HasValue)
        {
            _unstartedElapsedMs += ElapsedSince(_unstartedSince);
            _unstartedSince = null;
        }

        State = state;
        _stateStartedAt = running ? _clock.GetTimestamp() : null;
        _elapsedAtStateStartMs = elapsedMs;
        BreakAllocationMs = 0;
        BreakWithdrawnMs = 0;
    }

    private long ElapsedSince(long? timestamp) =>
        timestamp.HasValue ? (long)_clock.GetElapsedTime(timestamp.Value).TotalMilliseconds : 0;

    private static bool CountsAsUnstarted(TimerState state) => state is TimerState.Idle or TimerState.Drift;
}
