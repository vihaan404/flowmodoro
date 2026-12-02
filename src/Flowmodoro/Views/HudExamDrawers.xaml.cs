using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Flowmodoro.Models;
using Flowmodoro.Services;

namespace Flowmodoro.Views;

public partial class HudExamDrawers : System.Windows.Controls.UserControl
{
    private readonly List<ScheduledTestItem> _queue = new();
    private StorageService _storage = null!;
    private TimerEngine _engine = null!;
    private NotificationService _notifications = null!;
    private bool _connected;
    private int _selectedIndex;
    private string? _pendingDebriefTestId;
    private string? _pendingPdfPath;

    internal bool HasPendingDebrief => _pendingDebriefTestId != null;
    internal event Action<string>? SubtitleRequested;
    internal event Action<bool>? AttentionRequested;
    internal event Action? AttentionReleased;
    internal event Action? TaskDrawerDismissRequested;
    internal event Action? AppearanceChanged;
    internal event Action<bool>? HazardChanged;

    public HudExamDrawers() => InitializeComponent();

    internal void Connect(StorageService storage, TimerEngine engine, NotificationService notifications)
    {
        _storage = storage;
        _engine = engine;
        _notifications = notifications;
        _connected = true;
        engine.PreFlightTriggered += OnPreFlightTriggered;
        engine.TestIgnitionTriggered += OnTestIgnitionTriggered;
        engine.ExamAttemptStarted += OnExamAttemptStarted;
        engine.TestCompletedPromptRequested += OnTestCompletedPromptRequested;
        engine.TestAbandoned += OnTestAbandoned;
        storage.MeltdownChanged += OnMeltdownChanged;
        storage.ScheduledTestsChanged += OnScheduledTestsChanged;
    }

    internal void Disconnect()
    {
        if (!_connected) return;

        _connected = false;
        _engine.PreFlightTriggered -= OnPreFlightTriggered;
        _engine.TestIgnitionTriggered -= OnTestIgnitionTriggered;
        _engine.ExamAttemptStarted -= OnExamAttemptStarted;
        _engine.TestCompletedPromptRequested -= OnTestCompletedPromptRequested;
        _engine.TestAbandoned -= OnTestAbandoned;
        _storage.MeltdownChanged -= OnMeltdownChanged;
        _storage.ScheduledTestsChanged -= OnScheduledTestsChanged;
    }

    private void OnScheduledTestsChanged() => Dispatcher.Invoke(() => RefreshQueue());

    private void OnMeltdownChanged() => Dispatcher.Invoke(RefreshHazard);

    internal void RefreshQueue(ScheduledTestItem? prioritizeTest = null)
    {
        if (!_connected) return;

        _queue.Clear();
        if (!_storage.Settings.TestArenaEnabled ||
            !string.IsNullOrEmpty(_storage.Data.ActiveScheduledTestId) ||
            HasPendingDebrief)
        {
            ExamPromptDrawer.Visibility = Visibility.Collapsed;
            return;
        }

        DateTime now = DateTime.Now;
        string studyDate = StorageService.GetStudyDateKey(now);
        _queue.AddRange(_storage.GetScheduledTests().Where(test =>
            test.State is TestState.Scheduled or TestState.PreFlight &&
            (test.TestLaunched || (StorageService.GetStudyDateKey(test.ScheduledTime) == studyDate &&
                                  now >= test.ScheduledTime.AddMinutes(-15)))));

        if (prioritizeTest != null)
        {
            int index = _queue.FindIndex(test => test.Id == prioritizeTest.Id);
            if (index >= 0) _selectedIndex = index;
        }
        DisplaySelectedExam();
    }

    private void DisplaySelectedExam()
    {
        if (_queue.Count == 0)
        {
            ExamPromptDrawer.Visibility = Visibility.Collapsed;
            return;
        }

        if (_selectedIndex >= _queue.Count) _selectedIndex = 0;
        bool multipleExams = _queue.Count > 1;
        TxtExamPromptTitle.Text = _queue[_selectedIndex].Title;
        TxtExamPromptHeader.Text = multipleExams
            ? $"⚔️ EXAM READY · [{_selectedIndex + 1} OF {_queue.Count}]"
            : "⚔️ EXAM READY · TIME TO BEGIN";
        BtnExamQueuePrev.Visibility = BtnExamQueueNext.Visibility =
            multipleExams ? Visibility.Visible : Visibility.Collapsed;
        ExamPromptDrawer.Visibility = Visibility.Visible;
        ScorecardDebriefDrawer.Visibility = Visibility.Collapsed;
        MeltdownAlertDrawer.Visibility = Visibility.Collapsed;
        TaskDrawerDismissRequested?.Invoke();
    }

    private void BtnExamQueuePrev_Click(object sender, RoutedEventArgs e) => ChangeExam(-1);

    private void BtnExamQueueNext_Click(object sender, RoutedEventArgs e) => ChangeExam(1);

    private void ChangeExam(int offset)
    {
        if (_queue.Count <= 1) return;
        _selectedIndex = (_selectedIndex + offset + _queue.Count) % _queue.Count;
        DisplaySelectedExam();
    }

    private void OnPreFlightTriggered(ScheduledTestItem test) => Dispatcher.Invoke(() =>
    {
        _notifications.Notify("Pre-Flight Warning ⚔️", $"Log in to portal now. {test.Title} starts in 15 minutes.");
        SubtitleRequested?.Invoke($"PRE-FLIGHT · {test.Title.ToUpper()} IN 15M");
    });

    private void OnTestIgnitionTriggered(ScheduledTestItem test) => Dispatcher.Invoke(() =>
    {
        RefreshQueue(test);
        _notifications.Notify("Exam Ready ⚔️", $"{test.Title} launched in browser. Click 'I Am Attempting' when ready.");
        AttentionRequested?.Invoke(true);
    });

    private void OnExamAttemptStarted(ScheduledTestItem test) => Dispatcher.Invoke(DismissLaunchPrompt);

    private void DismissLaunchPrompt()
    {
        ExamPromptDrawer.Visibility = Visibility.Collapsed;
        _queue.Clear();
        AttentionReleased?.Invoke();
    }

    private void BtnHudAttemptExam_Click(object sender, RoutedEventArgs e)
    {
        var test = _selectedIndex < _queue.Count
            ? _queue[_selectedIndex]
            : _engine.GetActiveOrBreachedTest();
        if (test == null)
            DismissLaunchPrompt();
        else
            _engine.StartExamAttempt(test.Id);
    }

    private void OnTestCompletedPromptRequested(ScheduledTestItem test, long durationMs) =>
        Dispatcher.Invoke(() => OpenDebrief(test, $"{durationMs / 60_000}m logged", showWindow: false));

    internal void PromptDebriefForTest(ScheduledTestItem test) => Dispatcher.Invoke(() =>
    {
        var duration = test.ActualFocusDurationMs > 0
            ? $"{test.ActualFocusDurationMs / 60_000}m logged"
            : "Quiz Finished";
        MeltdownAlertDrawer.Visibility = Visibility.Collapsed;
        OpenDebrief(test, duration, showWindow: true);
    });

    private void OpenDebrief(ScheduledTestItem test, string duration, bool showWindow)
    {
        _pendingDebriefTestId = test.Id;
        ExamPromptDrawer.Visibility = Visibility.Collapsed;
        TxtDebriefTestTitle.Text = test.Title;
        TxtDebriefDuration.Text = duration;
        TxtDebriefScore.Clear();
        TxtDebriefNotes.Clear();
        ClearPdf();
        ScorecardDebriefDrawer.Visibility = Visibility.Visible;
        TaskDrawerDismissRequested?.Invoke();
        AttentionRequested?.Invoke(showWindow);
        TxtDebriefScore.Focus();
    }

    private void BtnAttachPdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Attach Quiz Result PDF (GateOverflow / Exam Proof)",
            Filter = "PDF Files (*.pdf)|*.pdf|All Files (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        _pendingPdfPath = dialog.FileName;
        TxtAttachedPdfName.Text = System.IO.Path.GetFileName(_pendingPdfPath);
        BtnClearPdf.Visibility = Visibility.Visible;
    }

    private void BtnClearPdf_Click(object sender, RoutedEventArgs e) => ClearPdf();

    private void ClearPdf()
    {
        _pendingPdfPath = null;
        TxtAttachedPdfName.Text = "No PDF attached";
        BtnClearPdf.Visibility = Visibility.Collapsed;
    }

    private void BtnSaveDebrief_Click(object sender, RoutedEventArgs e) =>
        SaveDebrief(TxtDebriefScore.Text.Trim(), TxtDebriefNotes.Text.Trim());

    private void BtnSkipDebrief_Click(object sender, RoutedEventArgs e) => SaveDebrief(null, null);

    private void SaveDebrief(string? score, string? notes)
    {
        _engine.CompleteTestDebrief(_pendingDebriefTestId, score, notes, _pendingPdfPath);
        _pendingDebriefTestId = null;
        ClearPdf();
        ScorecardDebriefDrawer.Visibility = Visibility.Collapsed;
        ExamPromptDrawer.Visibility = Visibility.Collapsed;
        AttentionReleased?.Invoke();
        RefreshQueue();
        AppearanceChanged?.Invoke();
    }

    private void OnTestAbandoned(ScheduledTestItem test, bool graceActive) => Dispatcher.Invoke(() =>
    {
        RefreshHazard();
        if (graceActive)
            _notifications.Notify("⚠ Test Abandoned", $"{test.Title} stopped early. 5 minutes to Re-ignite before permanent Meltdown!");
        AppearanceChanged?.Invoke();
    });

    internal void RefreshHazard()
    {
        if (!_connected) return;

        bool grace = _storage.Data.MeltdownGraceExpiryUtc is DateTime expiry && DateTime.UtcNow < expiry;
        bool hazard = string.IsNullOrEmpty(_storage.Data.ActiveScheduledTestId) &&
                      (_storage.Data.IsReactorMeltdownActive || grace);
        MeltdownAlertDrawer.Visibility = hazard ? Visibility.Visible : Visibility.Collapsed;
        if (hazard)
        {
            TxtMeltdownNotice.Text = grace
                ? "Test abandoned early! 5m grace window to re-ignite before permanent meltdown."
                : "System overload active until 4:00 AM daily rollover.";
        }
        HazardChanged?.Invoke(hazard);
    }

    private void BtnHudDoneTest_Click(object sender, RoutedEventArgs e)
    {
        var test = _engine.GetActiveOrBreachedTest();
        if (test != null)
            _engine.FinishExamAttempt(test.Id);
        else
            _engine.ClearMeltdownManual();
    }

    private void BtnHudReignite_Click(object sender, RoutedEventArgs e)
    {
        _engine.ReigniteActiveTest();
        RefreshHazard();
    }

    private void BtnHudResetHazard_Click(object sender, RoutedEventArgs e)
    {
        _engine.ClearMeltdownManual();
        AttentionReleased?.Invoke();
    }
}
