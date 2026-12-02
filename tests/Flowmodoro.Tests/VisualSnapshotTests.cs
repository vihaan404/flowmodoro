using System;
using System.IO;
using System.Threading;
using Flowmodoro.Services;
using Xunit;

namespace Flowmodoro.Tests;

[Collection("WpfUi")]
public class VisualSnapshotTests : IDisposable
{
    private readonly string _testDir;

    public VisualSnapshotTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "Flowmodoro_SnapTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            try { Directory.Delete(_testDir, true); } catch { }
        }
    }

    [Fact]
    public void VisualSnapshotService_PurgeExpiredSnapshots_DeletesOnlyFilesOlderThanMaxAge()
    {
        string expiredFile = Path.Combine(_testDir, "old_screenshot.png");
        string freshFile = Path.Combine(_testDir, "fresh_screenshot.png");

        File.WriteAllText(expiredFile, "mock png content");
        File.SetLastWriteTimeUtc(expiredFile, DateTime.UtcNow.AddHours(-48));

        File.WriteAllText(freshFile, "mock png content");
        File.SetLastWriteTimeUtc(freshFile, DateTime.UtcNow.AddMinutes(-30));

        int purged = VisualSnapshotService.PurgeExpiredSnapshots(_testDir, TimeSpan.FromHours(24));

        Assert.Equal(1, purged);
        Assert.False(File.Exists(expiredFile));
        Assert.True(File.Exists(freshFile));
    }

    [Fact]
    public void VisualSnapshotService_GeneratesAllExpectedScreenshots_HighDpiAndValid()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (System.Windows.Application.Current == null)
                {
                    var app = new Flowmodoro.App();
                    app.InitializeComponent();
                }

                var files = VisualSnapshotService.GenerateSuite(_testDir);


                string[] expectedFiles = new[]
                {
                    "hud_idle.png",
                    "hud_flow.png",
                    "hud_ghost_pill.png",
                    "hud_break.png",
                    "hud_drift_hostage.png",
                    "hud_task_drawer.png",
                    "hud_exam_debrief.png",
                    "dashboard_stats.png",
                    "dashboard_stats_tomorrow.png",
                    "dashboard_trim_focus.png",
                    "dashboard_test_arena_form.png",
                    "dashboard_test_arena_cards.png",
                    "dashboard_test_arena_history.png",
                    "dashboard_settings.png"
                };

                Assert.Equal(expectedFiles.Length, files.Count);

                foreach (var expected in expectedFiles)
                {
                    string path = Path.Combine(_testDir, expected);
                    Assert.True(File.Exists(path), $"Missing expected snapshot: {expected}");

                    var info = new FileInfo(path);
                    Console.WriteLine($"{expected}: {info.Length} bytes");

                    Assert.True(info.Length > 10_000, $"File size too small ({info.Length} bytes) for {expected}");

                    // Validate PNG signature: 0x89, 'P', 'N', 'G', 0x0D, 0x0A, 0x1A, 0x0A
                    byte[] header = new byte[8];
                    using var fs = File.OpenRead(path);
                    fs.Read(header, 0, 8);
                    Assert.Equal(0x89, header[0]);
                    Assert.Equal((byte)'P', header[1]);
                    Assert.Equal((byte)'N', header[2]);
                    Assert.Equal((byte)'G', header[3]);
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (error != null)
        {
            throw error;
        }
    }
}
