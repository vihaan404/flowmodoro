using System;
using System.IO;
using System.Threading;
using Flowmodoro.Models;
using Xunit;

namespace Flowmodoro.Tests;

public class AppEnvironmentTests
{
    [Fact]
    public void AppEnvironment_DefaultsToLive_WhenNoArgsPassed()
    {
        AppEnvironment.ResetToDefaults();
        AppEnvironment.Initialize(Array.Empty<string>());

        Assert.Equal("live", AppEnvironment.ProfileName);
        Assert.False(AppEnvironment.IsCustomProfile);
        Assert.EndsWith("Flowmodoro", AppEnvironment.DataDirectory);
        Assert.Equal("Flowmodoro-Native-Wpf-App-34ee8457", AppEnvironment.MutexName);
        Assert.Equal("Flowmodoro-Wake-Event-34ee8457", AppEnvironment.WakeEventName);
        Assert.Equal("Flowmodoro-Close-Event-34ee8457", AppEnvironment.CloseEventName);
    }

    [Fact]
    public void AppEnvironment_ParsesCustomProfile()
    {
        AppEnvironment.ResetToDefaults();
        AppEnvironment.Initialize(new[] { "--profile", "staging" });

        Assert.Equal("staging", AppEnvironment.ProfileName);
        Assert.True(AppEnvironment.IsCustomProfile);
        Assert.Contains(@"Flowmodoro\Profiles\staging", AppEnvironment.DataDirectory);
        Assert.Equal("Flowmodoro-Native-Wpf-App-staging-34ee8457", AppEnvironment.MutexName);
        Assert.Equal("Flowmodoro-Wake-Event-staging-34ee8457", AppEnvironment.WakeEventName);
        Assert.Equal("Flowmodoro-Close-Event-staging-34ee8457", AppEnvironment.CloseEventName);
    }

    [Fact]
    public void AppEnvironment_ParsesCustomDataDir()
    {
        string customPath = Path.Combine(Path.GetTempPath(), "FlowmodoroCustomTest");
        AppEnvironment.ResetToDefaults();
        AppEnvironment.Initialize(new[] { "--data-dir", customPath });

        Assert.Equal(customPath, AppEnvironment.DataDirectory);
    }

    [Fact]
    public void AppEnvironment_CloseEventHandle_CanBeSignaled()
    {
        AppEnvironment.ResetToDefaults();
        AppEnvironment.Initialize(new[] { "--profile", "test-ipc" });

        using var closeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, AppEnvironment.CloseEventName);
        bool signaled = false;

        var thread = new Thread(() =>
        {
            using var remoteEvent = EventWaitHandle.OpenExisting(AppEnvironment.CloseEventName);
            remoteEvent.Set();
        });

        thread.Start();
        signaled = closeEvent.WaitOne(TimeSpan.FromSeconds(2));
        thread.Join();

        Assert.True(signaled, "Remote close event signal should wake listener handle.");
    }
}
