using System;
using System.Collections.Generic;
using Flowmodoro.Models;

namespace Flowmodoro.Services;

internal sealed class ExamScheduler(StorageService storage)
{
    private IReadOnlyList<ScheduledTestItem> _pending = Array.Empty<ScheduledTestItem>();
    private long _pendingRevision = -1;

    public event Action<ScheduledTestItem>? PreFlightDue;
    public event Action<ScheduledTestItem>? IgnitionDue;

    public void Process(DateTime localNow, DateTime utcNow)
    {
        if (_pendingRevision != storage.DataRevision)
        {
            _pending = storage.GetPendingScheduledTests();
            _pendingRevision = storage.DataRevision;
        }

        foreach (var test in _pending)
        {
            if (test.State == TestState.Scheduled && !test.PreFlightLaunched
                && localNow >= test.ScheduledTime.AddMinutes(-15) && localNow < test.ScheduledTime)
            {
                test.PreFlightLaunched = true;
                test.State = TestState.PreFlight;
                storage.UpdateScheduledTest(test);
                PreFlightDue?.Invoke(test);
            }

            if (test.State is TestState.Scheduled or TestState.PreFlight && !test.TestLaunched
                && localNow >= test.ScheduledTime && localNow < test.ScheduledTime.AddMinutes(60))
            {
                test.TestLaunched = true;
                storage.UpdateScheduledTest(test);
                IgnitionDue?.Invoke(test);
            }
        }

        if (storage.Data.MeltdownGraceExpiryUtc is DateTime expiry && utcNow >= expiry)
            storage.SetMeltdownState(active: true, graceExpiry: null);
    }
}
