using System;
using System.Linq;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Xunit;

namespace Flowmodoro.Tests;

public class BatchScheduleParserTests
{
    private readonly DateTime _anchorDate = new(2026, 10, 28); // Wed, Oct 28, 2026
    private readonly TimeSpan _defaultTime = new(10, 0, 0);     // 10:00 AM

    [Fact]
    public void Parse_StandardPipeFormat_ParsesAllFieldsCorrectly()
    {
        string input = "Day 1: CN #1 Basics | https://gateoverflow.in/quiz/?exam_id=1055 | 10:00 AM";

        var result = BatchScheduleParser.Parse(input, _anchorDate, _defaultTime);

        Assert.Equal(1, result.ValidCount);
        Assert.Equal(0, result.InvalidCount);
        var item = result.Items[0];
        Assert.Equal(1, item.DayNumber);
        Assert.Equal("CN #1 Basics", item.Title);
        Assert.Equal("https://gateoverflow.in/quiz/?exam_id=1055", item.TestUrl);
        Assert.Equal(new DateTime(2026, 10, 28, 10, 0, 0), item.ScheduledDateTime);
        Assert.True(item.IsValid);
    }

    [Fact]
    public void Parse_TabDelimitedExcelPaste_ParsesCorrectly()
    {
        string input = "Day 2\tOS Scheduling\thttps://gateoverflow.in/quiz/?exam_id=1056\t02:00 PM";

        var result = BatchScheduleParser.Parse(input, _anchorDate, _defaultTime);

        Assert.Equal(1, result.ValidCount);
        var item = result.Items[0];
        Assert.Equal(2, item.DayNumber);
        Assert.Equal("OS Scheduling", item.Title);
        Assert.Equal("https://gateoverflow.in/quiz/?exam_id=1056", item.TestUrl);
        Assert.Equal(new DateTime(2026, 10, 29, 14, 0, 0), item.ScheduledDateTime);
    }

    [Fact]
    public void Parse_DaySkipping_CalculatesCalendarDatesAccurately()
    {
        string input = @"
            Day 1: CN Basics | https://test.com/1
            Day 2: CN Framing | https://test.com/2
            Day 5: CN Network Layer | https://test.com/5 | 06:00 PM
            Day 10: CN Subject Test | https://test.com/10
        ";

        var result = BatchScheduleParser.Parse(input, _anchorDate, _defaultTime);

        Assert.Equal(4, result.ValidCount);
        Assert.Equal(0, result.InvalidCount);

        // Day 1 = Anchor (Oct 28, 10:00 AM)
        Assert.Equal(new DateTime(2026, 10, 28, 10, 0, 0), result.Items[0].ScheduledDateTime);
        // Day 2 = Oct 29, 10:00 AM
        Assert.Equal(new DateTime(2026, 10, 29, 10, 0, 0), result.Items[1].ScheduledDateTime);
        // Day 5 = Oct 28 + 4 days = Nov 01, 6:00 PM (18:00)
        Assert.Equal(new DateTime(2026, 11, 1, 18, 0, 0), result.Items[2].ScheduledDateTime);
        // Day 10 = Oct 28 + 9 days = Nov 06, 10:00 AM
        Assert.Equal(new DateTime(2026, 11, 6, 10, 0, 0), result.Items[3].ScheduledDateTime);

        Assert.Equal(new DateTime(2026, 10, 28, 10, 0, 0), result.MinDate);
        Assert.Equal(new DateTime(2026, 11, 6, 10, 0, 0), result.MaxDate);
        Assert.Contains("4 tests ready to schedule", result.SummaryText);
    }

    [Fact]
    public void Parse_MissingTime_FallsBackToDefaultTime()
    {
        string input = "Day 3: DBMS Normalization | https://gateoverflow.in/quiz/?exam_id=2001";

        var result = BatchScheduleParser.Parse(input, _anchorDate, new TimeSpan(16, 30, 0)); // Default 4:30 PM

        Assert.Equal(1, result.ValidCount);
        var item = result.Items[0];
        Assert.Null(item.CustomTime);
        Assert.Equal(new DateTime(2026, 10, 30, 16, 30, 0), item.ScheduledDateTime);
    }

    [Fact]
    public void Parse_MissingUrl_ParsesAsValidOfflineTest()
    {
        string input = "Day 4: Solve 45 PYQs on Pipelining & Branch Hazards | 10:00 AM";

        var result = BatchScheduleParser.Parse(input, _anchorDate, _defaultTime);

        Assert.Equal(1, result.ValidCount);
        var item = result.Items[0];
        Assert.Equal("Solve 45 PYQs on Pipelining & Branch Hazards", item.Title);
        Assert.Equal(string.Empty, item.TestUrl);
        Assert.Equal("Offline / Self-Study", item.UrlDisplay);
        Assert.Equal(new DateTime(2026, 10, 31, 10, 0, 0), item.ScheduledDateTime);
    }

    [Fact]
    public void Parse_CommentsAndBlankLines_AreIgnored()
    {
        string input = @"
            # Week 1: Computer Networks Focus
            // Day 0 is invalid comment
            Day 1: CN Part 1 | https://test.com/1

            # Weekend Revision
            Day 7: CN Full Mock | https://test.com/7
        ";

        var result = BatchScheduleParser.Parse(input, _anchorDate, _defaultTime);

        Assert.Equal(2, result.ValidCount);
        Assert.Equal(0, result.InvalidCount);
        Assert.Equal("CN Part 1", result.Items[0].Title);
        Assert.Equal("CN Full Mock", result.Items[1].Title);
    }

    [Fact]
    public void Parse_InvalidPrefix_FlagsLineWithDescriptiveError()
    {
        string input = @"
            Day 1: Valid Test | https://test.com/1
            Just some random text without day prefix
            Day 2: Another Valid Test | https://test.com/2
        ";

        var result = BatchScheduleParser.Parse(input, _anchorDate, _defaultTime);

        Assert.Equal(2, result.ValidCount);
        Assert.Equal(1, result.InvalidCount);
        var invalidItem = result.Items.First(i => !i.IsValid);
        Assert.Contains("Missing 'Day N' prefix", invalidItem.ErrorMessage);
        Assert.Contains("2 tests ready", result.SummaryText);
        Assert.Contains("1 line has errors", result.SummaryText);
    }

    [Fact]
    public void Parse_DVariantPrefix_ParsesCorrectly()
    {
        string input = "D3: TOC Finite Automata | https://gateoverflow.in/quiz/?exam_id=3001 | 04:00 PM";

        var result = BatchScheduleParser.Parse(input, _anchorDate, _defaultTime);

        Assert.Equal(1, result.ValidCount);
        var item = result.Items[0];
        Assert.Equal(3, item.DayNumber);
        Assert.Equal("TOC Finite Automata", item.Title);
        Assert.Equal(new DateTime(2026, 10, 30, 16, 0, 0), item.ScheduledDateTime);
    }

    [Fact]
    public void Parse_MultipleTestsOnSameDay_SchedulesBoth()
    {
        string input = @"
            Day 1: Morning Speed Drill | https://test.com/drill | 08:00 AM
            Day 1: Evening Full Mock | https://test.com/mock | 06:00 PM
        ";

        var result = BatchScheduleParser.Parse(input, _anchorDate, _defaultTime);

        Assert.Equal(2, result.ValidCount);
        Assert.Equal(new DateTime(2026, 10, 28, 8, 0, 0), result.Items[0].ScheduledDateTime);
        Assert.Equal(new DateTime(2026, 10, 28, 18, 0, 0), result.Items[1].ScheduledDateTime);
    }

    [Fact]
    public void StorageService_AddScheduledTests_PersistsBatchCorrectly()
    {
        string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "flowmodoro_test_" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(tempDir);
        try
        {
            var storage = new StorageService(tempDir);
            var testsToAdd = new[]
            {
                new ScheduledTestItem { Title = "Test 1", ScheduledTime = DateTime.Today.AddDays(1) },
                new ScheduledTestItem { Title = "Test 2", ScheduledTime = DateTime.Today.AddDays(2) }
            };

            bool eventFired = false;
            storage.ScheduledTestsChanged += () => eventFired = true;

            storage.AddScheduledTests(testsToAdd);

            Assert.True(eventFired);
            Assert.Equal(2, storage.Data.ScheduledTests.Count);

            // Reload from disk to verify persistence
            var reloadedStorage = new StorageService(tempDir);
            Assert.Equal(2, reloadedStorage.Data.ScheduledTests.Count);
            Assert.Equal("Test 1", reloadedStorage.Data.ScheduledTests[0].Title);
            Assert.Equal("Test 2", reloadedStorage.Data.ScheduledTests[1].Title);
        }
        finally
        {
            if (System.IO.Directory.Exists(tempDir))
                System.IO.Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void Parse_GateOverflowExamUrl_NormalizesToDirectQuizUrlAndPreservesPortalUrl()
    {
        string input = "Day 1: CN Quiz 5 | https://gateoverflow.in/exam/1064/go-classes-gate-cs-computer-networks-weekly-quiz-5 | 10:00 AM";

        var result = BatchScheduleParser.Parse(input, _anchorDate, _defaultTime, optimizeGateOverflowUrls: true);

        Assert.Equal(1, result.ValidCount);
        var item = result.Items[0];
        Assert.Equal("https://gateoverflow.in/quiz/?exam_id=1064", item.TestUrl);
        Assert.Equal("https://gateoverflow.in/exam/1064/go-classes-gate-cs-computer-networks-weekly-quiz-5", item.PortalUrl);
    }

    [Fact]
    public void Parse_GateOverflowExamUrl_WhenOptimizationDisabled_PreservesRawUrl()
    {
        string input = "Day 1: CN Quiz 5 | https://gateoverflow.in/exam/1064/go-classes-gate-cs-computer-networks-weekly-quiz-5 | 10:00 AM";

        var result = BatchScheduleParser.Parse(input, _anchorDate, _defaultTime, optimizeGateOverflowUrls: false);

        Assert.Equal(1, result.ValidCount);
        var item = result.Items[0];
        Assert.Equal("https://gateoverflow.in/exam/1064/go-classes-gate-cs-computer-networks-weekly-quiz-5", item.TestUrl);
        Assert.Equal(string.Empty, item.PortalUrl);
    }
}
