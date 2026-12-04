using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;
using Cursors = System.Windows.Input.Cursors;
using FontFamily = System.Windows.Media.FontFamily;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using UserControl = System.Windows.Controls.UserControl;
using TextBox = System.Windows.Controls.TextBox;
using Brushes = System.Windows.Media.Brushes;

namespace Flowmodoro.Views.Tabs;

public partial class TestArenaTabView : UserControl
{
    private enum HistoryFilterMode
    {
        Completed,
        WithPdf,
        Shelved,
        Failed,
        All
    }

    private StorageService? _storage;
    private TimerEngine? _engine;
    private DateTime _currentCalendarMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime? _selectedCalendarFilterDate = null;
    private HistoryFilterMode _historyFilter = HistoryFilterMode.Completed;
    private string _historySearchQuery = string.Empty;
    private bool _needsRefresh = true;
    private bool _refreshQueued;
    private DateTime _lastRenderDate;

    private bool CanRender => IsVisible && Window.GetWindow(this)?.WindowState != WindowState.Minimized;

    public ScrollViewer ScrollViewer => TestArenaView;
    public void ScrollToTop() => TestArenaView.ScrollToTop();
    public void ScrollToVerticalOffset(double offset) => TestArenaView.ScrollToVerticalOffset(offset);

    public void SetSchedulerVisible(bool visible)
    {
        if (PanelSchedulerCard == null) return;
        PanelSchedulerCard.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (BtnToggleScheduler != null)
        {
            BtnToggleScheduler.Content = visible ? "✕ Close Scheduler" : "+ Schedule Test";
        }
    }

    private void BtnToggleScheduler_Click(object sender, RoutedEventArgs e)
    {
        if (PanelSchedulerCard == null) return;
        SetSchedulerVisible(PanelSchedulerCard.Visibility != Visibility.Visible);
    }

    private void HistoryFilter_Checked(object sender, RoutedEventArgs e)
    {
        if (RbHistoryCompleted?.IsChecked == true) _historyFilter = HistoryFilterMode.Completed;
        else if (RbHistoryPdf?.IsChecked == true) _historyFilter = HistoryFilterMode.WithPdf;
        else if (RbHistoryShelved?.IsChecked == true) _historyFilter = HistoryFilterMode.Shelved;
        else if (RbHistoryFailed?.IsChecked == true) _historyFilter = HistoryFilterMode.Failed;
        else if (RbHistoryAll?.IsChecked == true) _historyFilter = HistoryFilterMode.All;

        if (CanRender && !_needsRefresh && _storage != null) RenderExamArchive();
    }

    private void TxtHistorySearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _historySearchQuery = TxtHistorySearch?.Text?.Trim() ?? string.Empty;
        if (TxtHistorySearchWatermark != null)
        {
            TxtHistorySearchWatermark.Visibility = string.IsNullOrEmpty(_historySearchQuery) ? Visibility.Visible : Visibility.Collapsed;
        }
        if (BtnClearHistorySearch != null)
        {
            BtnClearHistorySearch.Visibility = string.IsNullOrEmpty(_historySearchQuery) ? Visibility.Collapsed : Visibility.Visible;
        }
        if (CanRender && !_needsRefresh && _storage != null) RenderExamArchive();
    }

    private void BtnClearHistorySearch_Click(object sender, RoutedEventArgs e)
    {
        if (TxtHistorySearch != null) TxtHistorySearch.Text = string.Empty;
    }

    public TestArenaTabView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => RefreshIfVisible();
    }

    public void Initialize(StorageService storage, TimerEngine engine)
    {
        _storage = storage;
        _engine = engine;

        InitTestArenaTimePickers();
        storage.ScheduledTestsChanged += RequestRefresh;
        storage.MeltdownChanged += RequestRefresh;
        engine.StudyDayChanged += RequestRefresh;
        RefreshIfVisible();
    }

    private void InitTestArenaTimePickers()
    {
        if (CboTestHour == null || CboTestMinute == null) return;

        if (DpTestDate != null && !DpTestDate.SelectedDate.HasValue)
        {
            DpTestDate.SelectedDate = DateTime.Today;
        }

        if (DpBatchAnchorDate != null && !DpBatchAnchorDate.SelectedDate.HasValue)
        {
            DpBatchAnchorDate.SelectedDate = DateTime.Today.AddDays(1);
        }

        PopulateHourAndMinute(CboTestHour, CboTestMinute);
        if (CboBatchHour != null && CboBatchMinute != null)
        {
            PopulateHourAndMinute(CboBatchHour, CboBatchMinute);
            if (CboBatchHour.SelectedIndex < 0) CboBatchHour.SelectedIndex = 10;
            if (CboBatchMinute.SelectedIndex < 0) CboBatchMinute.SelectedIndex = 0;
        }

        if (CboTestHour.SelectedIndex < 0)
        {
            DateTime nextSlot = DateTime.Now.AddMinutes(15);
            CboTestHour.SelectedIndex = nextSlot.Hour;
            CboTestMinute.SelectedIndex = Math.Clamp(nextSlot.Minute / 5, 0, 11);
        }
    }

    private static void PopulateHourAndMinute(ComboBox cboHour, ComboBox cboMinute)
    {
        if (cboHour.Items.Count == 0)
        {
            for (int h = 0; h < 24; h++)
            {
                cboHour.Items.Add($"{h:D2}:00 ({FormatHour12(h)})");
            }
        }

        if (cboMinute.Items.Count == 0)
        {
            for (int m = 0; m < 60; m += 5)
            {
                cboMinute.Items.Add($":{m:D2}");
            }
        }
    }

    private static string FormatHour12(int h24)
    {
        int h12 = h24 % 12;
        if (h12 == 0) h12 = 12;
        string ampm = h24 < 12 ? "AM" : "PM";
        return $"{h12} {ampm}";
    }

    private void RequestRefresh()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.InvokeAsync(RequestRefresh);
            return;
        }

        _needsRefresh = true;
        if (!CanRender || _refreshQueued) return;

        _refreshQueued = true;
        Dispatcher.InvokeAsync(() =>
        {
            _refreshQueued = false;
            RefreshIfVisible();
        }, DispatcherPriority.Background);
    }

    internal void RefreshIfVisible()
    {
        var today = DateTime.Today;
        if (!CanRender || _storage == null || (!_needsRefresh && _lastRenderDate == today)) return;

        _needsRefresh = false;
        _lastRenderDate = today;
        RenderTestArena();
    }

    private void RenderTestArena()
    {
        if (_storage == null || ScheduledTestsPanel == null || TestScorecardHistoryPanel == null) return;

        bool isMeltdown = _storage.Data.IsReactorMeltdownActive;
        if (MeltdownHazardBanner != null)
        {
            MeltdownHazardBanner.Visibility = isMeltdown ? Visibility.Visible : Visibility.Collapsed;
        }

        RenderBattleCalendar();

        var allTests = _storage.GetScheduledTests();
        var upcoming = allTests.Where(t => t.State == TestState.Scheduled || t.State == TestState.PreFlight || t.State == TestState.Active).ToList();
        var completed = allTests.Where(t => t.State == TestState.Completed || t.State == TestState.Breached || t.State == TestState.Missed || t.State == TestState.Shelved || t.State == TestState.Forfeited).OrderByDescending(t => t.CompletedAt ?? t.ScheduledTime).ToList();

        // Handle Active Calendar Filter
        if (CalendarFilterStrip != null && TxtCalendarFilterStatus != null)
        {
            if (_selectedCalendarFilterDate.HasValue)
            {
                CalendarFilterStrip.Visibility = Visibility.Visible;
                TxtCalendarFilterStatus.Text = $"Showing tests for {_selectedCalendarFilterDate.Value:ddd, MMM dd, yyyy}";
                upcoming = upcoming.Where(t => (t.CompletedAt?.Date ?? t.ScheduledTime.Date) == _selectedCalendarFilterDate.Value.Date).ToList();
                completed = completed.Where(t => (t.CompletedAt?.Date ?? t.ScheduledTime.Date) == _selectedCalendarFilterDate.Value.Date).ToList();
            }
            else
            {
                CalendarFilterStrip.Visibility = Visibility.Collapsed;
            }
        }

        // Upcoming section
        ScheduledTestsPanel.Children.Clear();
        if (TxtUpcomingCount != null)
        {
            TxtUpcomingCount.Text = _selectedCalendarFilterDate.HasValue
                ? $"{upcoming.Count} on {_selectedCalendarFilterDate.Value:MMM dd}"
                : $"{upcoming.Count} scheduled";
        }
        if (TxtNoScheduledTests != null)
        {
            TxtNoScheduledTests.Visibility = upcoming.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_selectedCalendarFilterDate.HasValue && upcoming.Count == 0)
            {
                TxtNoScheduledTests.Text = $"No tests scheduled on {_selectedCalendarFilterDate.Value:MMMM dd, yyyy}. Use the form above to lock one in.";
            }
            else if (upcoming.Count == 0)
            {
                TxtNoScheduledTests.Text = "No tests currently scheduled. Add one above to lock in your next exam.";
            }
        }

        // Group upcoming tests into day swimlanes with monthly headers
        if (!_selectedCalendarFilterDate.HasValue)
        {
            var monthGroups = upcoming
                .GroupBy(t => new DateTime(t.ScheduledTime.Year, t.ScheduledTime.Month, 1))
                .OrderBy(g => g.Key);

            foreach (var monthGroup in monthGroups)
            {
                var monthHeader = new Border
                {
                    Background = Brushes.Transparent,
                    BorderBrush = (SolidColorBrush)FindResource("RuleBrush"),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(0, 8, 0, 8),
                    Margin = new Thickness(0, 4, 0, 16)
                };
                string monthLabel = monthGroup.Count() == 1 ? "TEST" : "TESTS";
                var headerText = new TextBlock
                {
                    Text = $"{monthGroup.Key:MMMM yyyy} · {monthGroup.Count()} {monthLabel} SCHEDULED".ToUpperInvariant(),
                    FontFamily = (FontFamily)FindResource("FontMono"),
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    Foreground = (SolidColorBrush)FindResource("Ink3Brush")
                };
                monthHeader.Child = headerText;
                ScheduledTestsPanel.Children.Add(monthHeader);

                var dayGroups = monthGroup
                    .GroupBy(t => t.ScheduledTime.Date)
                    .OrderBy(g => g.Key);

                foreach (var dayGroup in dayGroups)
                {
                    ScheduledTestsPanel.Children.Add(CreateDaySwimlane(dayGroup.Key, dayGroup.ToList()));
                }
            }
        }
        else
        {
            var dayGroups = upcoming
                .GroupBy(t => t.ScheduledTime.Date)
                .OrderBy(g => g.Key);

            foreach (var dayGroup in dayGroups)
            {
                ScheduledTestsPanel.Children.Add(CreateDaySwimlane(dayGroup.Key, dayGroup.ToList()));
            }
        }

        // History section (Categorized, Searchable, Sequentially Numbered)
        RenderExamArchive(completed);
    }

    private void RenderExamArchive(List<ScheduledTestItem>? preloadedArchive = null)
    {
        if (_storage == null || TestScorecardHistoryPanel == null) return;

        var completed = preloadedArchive;
        if (completed == null)
        {
            var allTests = _storage.GetScheduledTests();
            completed = allTests
                .Where(t => t.State == TestState.Completed || t.State == TestState.Breached || t.State == TestState.Missed || t.State == TestState.Shelved || t.State == TestState.Forfeited)
                .OrderByDescending(t => t.CompletedAt ?? t.ScheduledTime)
                .ToList();

            if (_selectedCalendarFilterDate.HasValue)
            {
                completed = completed
                    .Where(t => (t.CompletedAt?.Date ?? t.ScheduledTime.Date) == _selectedCalendarFilterDate.Value.Date)
                    .ToList();
            }
        }

        TestScorecardHistoryPanel.Children.Clear();

        static bool IsCompletedClean(ScheduledTestItem t) =>
            t.State == TestState.Completed && !TestArenaCoordinator.IsPixie(t);
        static bool HasPdfAttachment(ScheduledTestItem t) =>
            !string.IsNullOrWhiteSpace(t.ResultPdfPath);
        static bool IsFailedOrMissed(ScheduledTestItem t) =>
            t.State == TestState.Forfeited || t.State == TestState.Breached || t.State == TestState.Missed || TestArenaCoordinator.IsPixie(t);

        int countCompleted = completed.Count(IsCompletedClean);
        int countPdf = completed.Count(HasPdfAttachment);
        int countShelved = completed.Count(t => t.State == TestState.Shelved);
        int countFailed = completed.Count(IsFailedOrMissed);
        int countAll = completed.Count;

        if (RbHistoryCompleted != null) RbHistoryCompleted.Content = $"Completed ({countCompleted})";
        if (RbHistoryPdf != null) RbHistoryPdf.Content = $"With PDF ({countPdf})";
        if (RbHistoryShelved != null) RbHistoryShelved.Content = $"Shelved ({countShelved})";
        if (RbHistoryFailed != null) RbHistoryFailed.Content = $"Missed / Failed ({countFailed})";
        if (RbHistoryAll != null) RbHistoryAll.Content = $"All ({countAll})";

        IEnumerable<ScheduledTestItem> filteredHistory = _historyFilter switch
        {
            HistoryFilterMode.Completed => completed.Where(IsCompletedClean),
            HistoryFilterMode.WithPdf => completed.Where(HasPdfAttachment),
            HistoryFilterMode.Shelved => completed.Where(t => t.State == TestState.Shelved),
            HistoryFilterMode.Failed => completed.Where(IsFailedOrMissed),
            _ => completed
        };

        if (!string.IsNullOrWhiteSpace(_historySearchQuery))
        {
            string q = _historySearchQuery;
            filteredHistory = filteredHistory.Where(t =>
                (t.Title?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (t.Notes?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (t.Score?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var visibleHistory = filteredHistory.ToList();

        if (TxtCompletedCount != null)
        {
            TxtCompletedCount.Text = visibleHistory.Count == countAll
                ? $"{countAll} recorded"
                : $"{visibleHistory.Count} shown of {countAll}";
        }

        if (TxtNoScorecardHistory != null)
        {
            TxtNoScorecardHistory.Visibility = visibleHistory.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (visibleHistory.Count == 0)
            {
                TxtNoScorecardHistory.Text = !string.IsNullOrWhiteSpace(_historySearchQuery)
                    ? $"No tests match \"{_historySearchQuery}\" in this category."
                    : "No tests in this category yet.";
            }
        }

        int rowNumber = visibleHistory.Count;
        foreach (var test in visibleHistory)
        {
            TestScorecardHistoryPanel.Children.Add(CreateScorecardHistoryRow(test, rowNumber--));
        }
    }

    private void RenderBattleCalendar()
    {
        if (_storage == null || CalendarMonthGrid == null || TxtCalendarMonthTitle == null) return;

        CalendarMonthGrid.Children.Clear();
        TxtCalendarMonthTitle.Text = _currentCalendarMonth.ToString("MMMM yyyy").ToUpper();

        var allTests = _storage.GetScheduledTests();
        var calendarTests = allTests.Where(t =>
        {
            DateTime itemDate = t.CompletedAt?.Date ?? t.ScheduledTime.Date;
            if (itemDate < DateTime.Today)
            {
                // Past days: ONLY tests where user actually gave/saved the scorecard PDF count as attempted!
                return !string.IsNullOrWhiteSpace(t.ResultPdfPath);
            }
            else
            {
                // Today and future: active battle plan (Scheduled, PreFlight, Active) or completed today with PDF
                return t.State == TestState.Scheduled
                    || t.State == TestState.PreFlight
                    || t.State == TestState.Active
                    || (itemDate == DateTime.Today && !string.IsNullOrWhiteSpace(t.ResultPdfPath));
            }
        });

        var testsByDate = calendarTests
            .GroupBy(t => (t.CompletedAt?.Date ?? t.ScheduledTime.Date))
            .ToDictionary(g => g.Key, g => g.ToList());

        DateTime firstDayOfMonth = new DateTime(_currentCalendarMonth.Year, _currentCalendarMonth.Month, 1);
        int daysInMonth = DateTime.DaysInMonth(_currentCalendarMonth.Year, _currentCalendarMonth.Month);

        int startDayOffset = ((int)firstDayOfMonth.DayOfWeek + 6) % 7;

        DateTime prevMonth = firstDayOfMonth.AddMonths(-1);
        int daysInPrevMonth = DateTime.DaysInMonth(prevMonth.Year, prevMonth.Month);
        for (int i = startDayOffset - 1; i >= 0; i--)
        {
            DateTime d = new DateTime(prevMonth.Year, prevMonth.Month, daysInPrevMonth - i);
            CalendarMonthGrid.Children.Add(CreateCalendarDayCell(d, isCurrentMonth: false, testsByDate));
        }

        for (int day = 1; day <= daysInMonth; day++)
        {
            DateTime d = new DateTime(_currentCalendarMonth.Year, _currentCalendarMonth.Month, day);
            CalendarMonthGrid.Children.Add(CreateCalendarDayCell(d, isCurrentMonth: true, testsByDate));
        }

        int totalRendered = startDayOffset + daysInMonth;
        int trailingDays = (7 - (totalRendered % 7)) % 7;
        for (int day = 1; day <= trailingDays; day++)
        {
            DateTime d = firstDayOfMonth.AddMonths(1).AddDays(day - 1);
            CalendarMonthGrid.Children.Add(CreateCalendarDayCell(d, isCurrentMonth: false, testsByDate));
        }
    }

    private Border CreateCalendarDayCell(DateTime date, bool isCurrentMonth, Dictionary<DateTime, List<ScheduledTestItem>> testsByDate)
    {
        bool hasTests = testsByDate.TryGetValue(date.Date, out var dayTests) && dayTests.Count > 0;
        bool isToday = date.Date == DateTime.Today;
        bool isSelected = _selectedCalendarFilterDate.HasValue && date.Date == _selectedCalendarFilterDate.Value.Date;

        var cell = new Border
        {
            Background = isSelected
                ? (SolidColorBrush)FindResource("Paper3Brush")
                : (isCurrentMonth ? (SolidColorBrush)FindResource("PaperBrush") : (SolidColorBrush)FindResource("Paper2Brush")),
            BorderBrush = isSelected
                ? (SolidColorBrush)FindResource("InkBrush")
                : (isToday ? (SolidColorBrush)FindResource("InkBrush") : (hasTests ? (SolidColorBrush)FindResource("MossBrush") : (SolidColorBrush)FindResource("RuleBrush"))),
            BorderThickness = isSelected || isToday ? new Thickness(1.5) : (hasTests ? new Thickness(1.2) : new Thickness(0.8)),
            CornerRadius = new CornerRadius(hasTests || isToday || isSelected ? 8 : 4),
            MinHeight = 52,
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(1.5),
            Opacity = isCurrentMonth || hasTests || isToday || isSelected ? 1.0 : 0.55,
            Cursor = Cursors.Hand
        };

        var cellStack = new StackPanel();

        var headerGrid = new Grid();
        var txtDayNum = new TextBlock
        {
            Text = date.Day.ToString(),
            FontFamily = (FontFamily)FindResource("FontMono"),
            FontSize = 11,
            FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
            Foreground = isToday ? (SolidColorBrush)FindResource("OchreBrush") : (SolidColorBrush)FindResource("InkBrush"),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        headerGrid.Children.Add(txtDayNum);

        if (hasTests && dayTests != null)
        {
            var countPill = new Border
            {
                Background = (SolidColorBrush)FindResource("InkBrush"),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(4, 1, 4, 1),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            countPill.Child = new TextBlock
            {
                Text = dayTests.Count.ToString(),
                FontFamily = (FontFamily)FindResource("FontMono"),
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = (SolidColorBrush)FindResource("PaperBrush")
            };
            headerGrid.Children.Add(countPill);
        }

        cellStack.Children.Add(headerGrid);

        if (hasTests && dayTests != null)
        {
            var previewsStack = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            int shown = 0;
            foreach (var test in dayTests)
            {
                if (shown >= 2)
                {
                    previewsStack.Children.Add(new TextBlock
                    {
                        Text = $"+{dayTests.Count - 2} more",
                        FontFamily = (FontFamily)FindResource("FontMono"),
                        FontSize = 9,
                        Foreground = (SolidColorBrush)FindResource("Ink3Brush")
                    });
                    break;
                }

                bool isPastAttempt = date.Date < DateTime.Today && !string.IsNullOrWhiteSpace(test.ResultPdfPath);

                var previewChip = new Border
                {
                    Background = isPastAttempt
                        ? (SolidColorBrush)FindResource("Paper2Brush")
                        : (test.IsLockedIn ? (SolidColorBrush)FindResource("OchreSoftBrush") : (SolidColorBrush)FindResource("PaperBrush")),
                    BorderBrush = isPastAttempt
                        ? (SolidColorBrush)FindResource("MossBrush")
                        : (test.IsLockedIn ? (SolidColorBrush)FindResource("OchreBrush") : (SolidColorBrush)FindResource("RuleBrush")),
                    BorderThickness = new Thickness(0.8),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(4, 1, 4, 1),
                    Margin = new Thickness(0, 1, 0, 1)
                };

                string chipText;
                if (isPastAttempt)
                {
                    string scorePart = !string.IsNullOrWhiteSpace(test.Score) && test.Score != "Reset (Dev Mode)"
                        ? $"[{test.Score}] "
                        : "";
                    chipText = $"📄 {scorePart}{test.Title}";
                }
                else
                {
                    string lockGlyph = test.IsLockedIn ? "🔒 " : "";
                    chipText = $"{lockGlyph}{test.ScheduledTime:HH:mm} {test.Title}";
                }

                previewChip.Child = new TextBlock
                {
                    Text = chipText,
                    FontFamily = (FontFamily)FindResource("FontSans"),
                    FontSize = 9.5,
                    Foreground = (SolidColorBrush)FindResource("InkBrush"),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                previewsStack.Children.Add(previewChip);
                shown++;
            }
            cellStack.Children.Add(previewsStack);
        }

        cell.Child = cellStack;

        cell.MouseLeftButtonUp += (s, e) =>
        {
            if (_selectedCalendarFilterDate.HasValue && _selectedCalendarFilterDate.Value.Date == date.Date)
            {
                _selectedCalendarFilterDate = null;
            }
            else
            {
                _selectedCalendarFilterDate = date.Date;
            }
            RequestRefresh();
        };

        return cell;
    }

    private FrameworkElement CreateDaySwimlane(DateTime date, List<ScheduledTestItem> dayTests)
    {
        var group = new StackPanel
        {
            Margin = new Thickness(0, 0, 0, 22)
        };

        var headerGrid = new Grid
        {
            Margin = new Thickness(0, 0, 0, 12)
        };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        bool isToday = date.Date == DateTime.Today;
        bool isTomorrow = date.Date == DateTime.Today.AddDays(1);

        var leftStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        string tagText = isToday ? "TODAY" : (isTomorrow ? "TOMORROW" : date.ToString("dddd").ToUpperInvariant());
        var tagBorder = new Border
        {
            Background = isToday ? (SolidColorBrush)FindResource("OchreSoftBrush") :
                         (isTomorrow ? (SolidColorBrush)FindResource("MossSoftBrush") : (SolidColorBrush)FindResource("Paper2Brush")),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 2, 7, 2),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        tagBorder.Child = new TextBlock
        {
            Text = tagText,
            FontFamily = (FontFamily)FindResource("FontMono"),
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = isToday ? (SolidColorBrush)FindResource("OchreBrush") :
                         (isTomorrow ? (SolidColorBrush)FindResource("MossBrush") : (SolidColorBrush)FindResource("Ink2Brush"))
        };
        leftStack.Children.Add(tagBorder);

        var dateBlock = new TextBlock
        {
            Text = date.ToString("MMM dd · dddd"),
            FontFamily = (FontFamily)FindResource("FontDisplay"),
            FontSize = 15.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (SolidColorBrush)FindResource("InkBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        leftStack.Children.Add(dateBlock);

        Grid.SetColumn(leftStack, 0);
        headerGrid.Children.Add(leftStack);

        var divider = new Border
        {
            Height = 1,
            Background = (SolidColorBrush)FindResource("RuleBrush"),
            Margin = new Thickness(16, 0, 16, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.65
        };
        Grid.SetColumn(divider, 1);
        headerGrid.Children.Add(divider);

        var countPill = new Border
        {
            Background = (SolidColorBrush)FindResource("Paper2Brush"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 2.5, 9, 2.5),
            VerticalAlignment = VerticalAlignment.Center
        };
        string testLabel = dayTests.Count == 1 ? "test" : "tests";
        countPill.Child = new TextBlock
        {
            Text = $"{dayTests.Count} {testLabel}",
            FontFamily = (FontFamily)FindResource("FontMono"),
            FontSize = 10.5,
            Foreground = (SolidColorBrush)FindResource("Ink3Brush")
        };
        Grid.SetColumn(countPill, 2);
        headerGrid.Children.Add(countPill);

        group.Children.Add(headerGrid);

        var wrapTrack = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Top
        };

        foreach (var test in dayTests.OrderBy(t => t.ScheduledTime))
        {
            wrapTrack.Children.Add(CreateBentoTestCard(test));
        }

        group.Children.Add(wrapTrack);
        return group;
    }

    private static string GetFriendlyTestBadge(string? url)
    {
        return TestArenaCoordinator.FormatPortalDisplay(url ?? string.Empty);
    }

    private Border CreateBentoTestCard(ScheduledTestItem test)
    {
        var card = new Border
        {
            Width = 276,
            Background = (SolidColorBrush)FindResource("PaperBrush"),
            BorderBrush = (SolidColorBrush)FindResource(test.IsLockedIn ? "InkBrush" : "RuleBrush"),
            BorderThickness = new Thickness(test.IsLockedIn ? 1.5 : 1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 14, 16, 14),
            Margin = new Thickness(0, 0, 14, 14)
        };

        var mainStack = new StackPanel();

        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        string timeText = test.State switch
        {
            TestState.Active => "IN PROGRESS",
            TestState.PreFlight => "PRE-FLIGHT",
            _ => test.ScheduledTime.ToString("hh:mm tt")
        };

        bool isPreFlight = test.State == TestState.PreFlight;
        bool canNudgeTime = !test.IsLockedIn && (test.State == TestState.Scheduled || isPreFlight);

        var timeBadge = new Border
        {
            Background = test.State == TestState.Active
                ? (SolidColorBrush)FindResource("MossSoftBrush")
                : (test.IsLockedIn || test.State == TestState.PreFlight ? (SolidColorBrush)FindResource("OchreSoftBrush") : (SolidColorBrush)FindResource("Paper2Brush")),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8, 3, 8, 3),
            HorizontalAlignment = HorizontalAlignment.Left
        };

        var timeStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        timeStack.Children.Add(new TextBlock
        {
            Text = "● ",
            FontSize = 9,
            Foreground = test.State == TestState.Active
                ? (SolidColorBrush)FindResource("MossBrush")
                : (SolidColorBrush)FindResource("OchreBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        timeStack.Children.Add(new TextBlock
        {
            Text = timeText,
            FontFamily = (FontFamily)FindResource("FontMono"),
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (SolidColorBrush)FindResource("InkBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        timeBadge.Child = timeStack;

        var headerLeftStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        headerLeftStack.Children.Add(timeBadge);

        if (canNudgeTime)
        {
            var stepperPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };

            var btnEarlier = new Border
            {
                Background = (SolidColorBrush)FindResource("Paper2Brush"),
                BorderBrush = (SolidColorBrush)FindResource("RuleBrush"),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 3, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Move 1 hour earlier (-1h)"
            };
            var txtEarlier = new TextBlock
            {
                Text = "‹",
                FontFamily = (FontFamily)FindResource("FontSans"),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = (SolidColorBrush)FindResource("Ink2Brush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            btnEarlier.Child = txtEarlier;
            btnEarlier.MouseEnter += (s, e) =>
            {
                btnEarlier.Background = (SolidColorBrush)FindResource("Paper3Brush");
                txtEarlier.Foreground = (SolidColorBrush)FindResource("InkBrush");
            };
            btnEarlier.MouseLeave += (s, e) =>
            {
                btnEarlier.Background = (SolidColorBrush)FindResource("Paper2Brush");
                txtEarlier.Foreground = (SolidColorBrush)FindResource("Ink2Brush");
            };
            btnEarlier.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (_storage == null) return;
                DateTime newTime = test.ScheduledTime.AddHours(-1);
                if (newTime < DateTime.Now)
                {
                    newTime = DateTime.Now;
                }
                test.ScheduledTime = newTime;
                test.TestLaunched = false;
                test.PreFlightLaunched = false;
                test.State = TestState.Scheduled;
                _storage.UpdateScheduledTest(test);
            };
            stepperPanel.Children.Add(btnEarlier);

            var btnLater = new Border
            {
                Background = (SolidColorBrush)FindResource("Paper2Brush"),
                BorderBrush = (SolidColorBrush)FindResource("RuleBrush"),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2, 6, 2),
                Cursor = Cursors.Hand,
                ToolTip = "Push 1 hour later (+1h)"
            };
            var txtLater = new TextBlock
            {
                Text = "›",
                FontFamily = (FontFamily)FindResource("FontSans"),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = (SolidColorBrush)FindResource("Ink2Brush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            btnLater.Child = txtLater;
            btnLater.MouseEnter += (s, e) =>
            {
                btnLater.Background = (SolidColorBrush)FindResource("Paper3Brush");
                txtLater.Foreground = (SolidColorBrush)FindResource("InkBrush");
            };
            btnLater.MouseLeave += (s, e) =>
            {
                btnLater.Background = (SolidColorBrush)FindResource("Paper2Brush");
                txtLater.Foreground = (SolidColorBrush)FindResource("Ink2Brush");
            };
            btnLater.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (_storage == null) return;
                test.ScheduledTime = test.ScheduledTime.AddHours(1);
                test.TestLaunched = false;
                test.PreFlightLaunched = false;
                test.State = TestState.Scheduled;
                _storage.UpdateScheduledTest(test);
            };
            stepperPanel.Children.Add(btnLater);

            headerLeftStack.Children.Add(stepperPanel);
        }

        Grid.SetColumn(headerLeftStack, 0);
        headerGrid.Children.Add(headerLeftStack);

        var headerRightStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        if (test.IsLockedIn)
        {
            var btnBailOut = new Button
            {
                Content = "Bail Out",
                ToolTip = "Forfeit Iron Oath (Stamps 'What a Pixie' to scorecard)",
                Style = (Style)FindResource("ActionButtonStyle"),
                Padding = new Thickness(8, 3, 8, 3),
                FontSize = 10,
                FontWeight = FontWeights.Normal,
                Foreground = (SolidColorBrush)FindResource("Ink3Brush"),
                BorderBrush = (SolidColorBrush)FindResource("RuleBrush"),
                Cursor = Cursors.Hand
            };
            btnBailOut.MouseEnter += (s, e) => btnBailOut.Foreground = (SolidColorBrush)FindResource("SealBrush");
            btnBailOut.MouseLeave += (s, e) => btnBailOut.Foreground = (SolidColorBrush)FindResource("Ink3Brush");
            btnBailOut.Click += (s, e) =>
            {
                if (_storage == null) return;
                var confirm = MessageBox.Show(
                    "This test is locked under the Iron Oath!\n\nBailing out will mark your scorecard with 'What a Pixie' forfeiture and strip 1-click rescheduling.\n\nAre you sure you want to bail out?",
                    "Iron Oath Bail-Out",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (confirm == MessageBoxResult.Yes)
                {
                    TestArenaCoordinator.BailOut(test);
                    _storage.UpdateScheduledTest(test);
                }
            };
            headerRightStack.Children.Add(btnBailOut);
        }
        else
        {
            if (test.State == TestState.Scheduled || isPreFlight)
            {
                var btnShelve = new Button
                {
                    Content = "📦 Shelve",
                    ToolTip = "Shelve this test to scorecard history without penalty",
                    Style = (Style)FindResource("ActionButtonStyle"),
                    Padding = new Thickness(6, 2, 6, 2),
                    Margin = new Thickness(0, 0, 4, 0),
                    FontSize = 10,
                    Foreground = (SolidColorBrush)FindResource("Ink3Brush"),
                    Cursor = Cursors.Hand
                };
                btnShelve.MouseEnter += (s, e) => btnShelve.Foreground = (SolidColorBrush)FindResource("InkBrush");
                btnShelve.MouseLeave += (s, e) => btnShelve.Foreground = (SolidColorBrush)FindResource("Ink3Brush");
                btnShelve.Click += (s, e) =>
                {
                    if (_storage == null) return;
                    TestArenaCoordinator.Shelve(test);
                    _storage.UpdateScheduledTest(test);
                };
                headerRightStack.Children.Add(btnShelve);
            }

            var btnDelete = new Button
            {
                Content = "✕",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4, 2, 4, 2),
                FontSize = 11,
                FontFamily = (FontFamily)FindResource("FontMono"),
                Foreground = (SolidColorBrush)FindResource("Ink3Brush"),
                Cursor = Cursors.Hand,
                ToolTip = "Delete test from schedule"
            };
            btnDelete.MouseEnter += (s, e) => btnDelete.Foreground = (SolidColorBrush)FindResource("SealBrush");
            btnDelete.MouseLeave += (s, e) => btnDelete.Foreground = (SolidColorBrush)FindResource("Ink3Brush");
            btnDelete.Click += (s, e) =>
            {
                if (_storage == null) return;
                bool wasActive = _storage.Data.ActiveScheduledTestId == test.Id;
                _storage.DeleteScheduledTest(test.Id);
                if (wasActive)
                {
                    _engine?.ReconcileModuleSettings();
                }
            };
            headerRightStack.Children.Add(btnDelete);
        }

        Grid.SetColumn(headerRightStack, 1);
        headerGrid.Children.Add(headerRightStack);
        mainStack.Children.Add(headerGrid);

        var titleBlock = new TextBlock
        {
            Text = test.Title,
            FontFamily = (FontFamily)FindResource("FontDisplay"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = (SolidColorBrush)FindResource("InkBrush"),
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MinHeight = 38,
            MaxHeight = 44,
            LineHeight = 19,
            Margin = new Thickness(0, 0, 0, 8)
        };
        mainStack.Children.Add(titleBlock);

        // Single Clickable Portal Scouting Pill
        string scoutUrl = TestArenaCoordinator.GetScoutPortalUrl(test);
        var scoutPill = new Border
        {
            Background = (SolidColorBrush)FindResource("Paper2Brush"),
            BorderBrush = (SolidColorBrush)FindResource("RuleBrush"),
            BorderThickness = new Thickness(0.8),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(0, 0, 0, 14),
            HorizontalAlignment = HorizontalAlignment.Left,
            Cursor = Cursors.Hand,
            ToolTip = !string.IsNullOrWhiteSpace(scoutUrl)
                ? $"Click to scout exam pre-flight portal:\n{scoutUrl}"
                : "Self-Study / Offline Test"
        };
        var scoutText = new TextBlock
        {
            Text = $"{GetFriendlyTestBadge(test.TestUrl)} ↗",
            FontFamily = (FontFamily)FindResource("FontMono"),
            FontSize = 10,
            Foreground = (SolidColorBrush)FindResource("Ink2Brush")
        };
        scoutPill.Child = scoutText;
        scoutPill.MouseEnter += (s, e) =>
        {
            scoutPill.Background = (SolidColorBrush)FindResource("Paper3Brush");
            scoutText.Foreground = (SolidColorBrush)FindResource("InkBrush");
        };
        scoutPill.MouseLeave += (s, e) =>
        {
            scoutPill.Background = (SolidColorBrush)FindResource("Paper2Brush");
            scoutText.Foreground = (SolidColorBrush)FindResource("Ink2Brush");
        };
        if (!string.IsNullOrWhiteSpace(scoutUrl))
        {
            scoutPill.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                BrowserLauncher.LaunchPortal(scoutUrl);
            };
        }
        mainStack.Children.Add(scoutPill);

        var footerGrid = new Grid();
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var btnLaunch = new Button
        {
            Content = "🚀 Launch",
            Style = (Style)FindResource("AccentButtonStyle"),
            Padding = new Thickness(14, 6, 14, 6),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        btnLaunch.Click += (s, e) =>
        {
            if (_storage == null || _engine == null) return;
            if (_engine.StartExamAttempt(test.Id))
            {
                BrowserLauncher.LaunchFullscreenTest(test.TestUrl);
            }
        };
        Grid.SetColumn(btnLaunch, 0);
        footerGrid.Children.Add(btnLaunch);

        if (test.IsLockedIn)
        {
            var oathPlaque = new Border
            {
                Background = (SolidColorBrush)FindResource("OchreSoftBrush"),
                BorderBrush = (SolidColorBrush)FindResource("OchreBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 5, 10, 5),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            oathPlaque.Child = new TextBlock
            {
                Text = "🔒 IRON OATH",
                FontFamily = (FontFamily)FindResource("FontMono"),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = (SolidColorBrush)FindResource("InkBrush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(oathPlaque, 1);
            footerGrid.Children.Add(oathPlaque);
        }
        else if (test.State == TestState.Scheduled || test.State == TestState.PreFlight)
        {
            var btnLockIn = new Button
            {
                Content = "🔒 Lock In",
                ToolTip = "Take the Iron Oath — freeze date & forbid shelving",
                Style = (Style)FindResource("ActionButtonStyle"),
                Padding = new Thickness(10, 6, 10, 6),
                FontSize = 11,
                Foreground = (SolidColorBrush)FindResource("Ink3Brush"),
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            btnLockIn.MouseEnter += (s, e) => btnLockIn.Foreground = (SolidColorBrush)FindResource("OchreBrush");
            btnLockIn.MouseLeave += (s, e) => btnLockIn.Foreground = (SolidColorBrush)FindResource("Ink3Brush");
            btnLockIn.Click += (s, e) =>
            {
                if (_storage == null) return;
                var confirm = MessageBox.Show(
                    "Take the Iron Oath for this exam?\n\nOnce locked in, you cannot reschedule or shelve this test without an official bail-out ('What a Pixie').",
                    "Take the Iron Oath",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (confirm == MessageBoxResult.Yes)
                {
                    TestArenaCoordinator.LockIn(test);
                    _storage.UpdateScheduledTest(test);
                }
            };
            Grid.SetColumn(btnLockIn, 1);
            footerGrid.Children.Add(btnLockIn);
        }

        mainStack.Children.Add(footerGrid);
        card.Child = mainStack;
        return card;
    }

    private Border CreateScorecardHistoryRow(ScheduledTestItem test, int indexNumber)
    {
        var row = new Border
        {
            Background = (SolidColorBrush)FindResource("Paper2Brush"),
            BorderBrush = (SolidColorBrush)FindResource("RuleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 12, 16, 12),
            Margin = new Thickness(0, 0, 0, 10)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });

        // Column 0: Sequential Mono Index (#01 .. #N)
        var indexBadge = new Border
        {
            Background = (SolidColorBrush)FindResource("PaperBrush"),
            BorderBrush = (SolidColorBrush)FindResource("RuleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            MinWidth = 38,
            Padding = new Thickness(7, 4, 7, 4),
            Margin = new Thickness(0, 0, 14, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        indexBadge.Child = new TextBlock
        {
            Text = $"#{indexNumber:D2}",
            FontFamily = (FontFamily)FindResource("FontMono"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = (SolidColorBrush)FindResource("Ink3Brush"),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Grid.SetColumn(indexBadge, 0);
        grid.Children.Add(indexBadge);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var titleBlock = new TextBlock
        {
            Text = test.Title,
            FontFamily = (FontFamily)FindResource("FontDisplay"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = (SolidColorBrush)FindResource("InkBrush")
        };
        titleStack.Children.Add(titleBlock);

        if (!string.IsNullOrWhiteSpace(test.Notes))
        {
            titleStack.Children.Add(new TextBlock
            {
                Text = test.Notes,
                FontSize = 12,
                Foreground = (SolidColorBrush)FindResource("Ink3Brush"),
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        if (!string.IsNullOrWhiteSpace(test.ResultPdfPath))
        {
            bool pdfExists = TestArenaCoordinator.HasPdfResult(test);
            var pdfBtn = new Button
            {
                Content = pdfExists ? "📎 Open Result PDF" : "📎 Result PDF (Missing)",
                Style = (Style)FindResource("ActionButtonStyle"),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                FontSize = 11,
                Foreground = pdfExists ? (SolidColorBrush)FindResource("InkBrush") : (SolidColorBrush)FindResource("Ink3Brush"),
                Cursor = pdfExists ? Cursors.Hand : Cursors.Arrow,
                IsEnabled = pdfExists
            };
            if (pdfExists)
            {
                pdfBtn.Click += (s, e) =>
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(test.ResultPdfPath) { UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Could not open PDF: {ex.Message}", "Flowmodoro", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                };
            }
            titleStack.Children.Add(pdfBtn);
        }
        Grid.SetColumn(titleStack, 1);
        grid.Children.Add(titleStack);

        var scoreStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        string scoreText;
        bool isLoss = false;
        bool isShelved = false;

        if (TestArenaCoordinator.IsPixie(test))
        {
            scoreText = "Score: What a Pixie";
            isLoss = true;
        }
        else if (test.State == TestState.Shelved)
        {
            scoreText = "Shelved (Parked)";
            isShelved = true;
        }
        else if (test.State == TestState.Missed)
        {
            scoreText = "Missed (Unattempted)";
            isLoss = true;
        }
        else if (test.State == TestState.Breached)
        {
            scoreText = "Abandoned (<10m)";
            isLoss = true;
        }
        else if (!string.IsNullOrWhiteSpace(test.Score))
        {
            scoreText = $"Score: {test.Score}";
            isLoss = false;
        }
        else
        {
            scoreText = "Completed";
            isLoss = false;
        }

        var scoreBlock = new TextBlock
        {
            Text = scoreText,
            FontFamily = (FontFamily)FindResource("FontMono"),
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = isLoss
                ? (SolidColorBrush)FindResource("SealBrush")
                : (isShelved ? (SolidColorBrush)FindResource("OchreBrush") : (SolidColorBrush)FindResource("MossBrush"))
        };
        scoreStack.Children.Add(scoreBlock);

        long focusMins = test.ActualFocusDurationMs / 60_000;
        scoreStack.Children.Add(new TextBlock
        {
            Text = isShelved ? "Parked for later" : $"{focusMins}m focus logged",
            FontFamily = (FontFamily)FindResource("FontMono"),
            FontSize = 11,
            Foreground = (SolidColorBrush)FindResource("Ink3Brush"),
            Margin = new Thickness(0, 2, 0, 0)
        });
        Grid.SetColumn(scoreStack, 2);
        grid.Children.Add(scoreStack);

        var dateStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        dateStack.Children.Add(new TextBlock
        {
            Text = (test.CompletedAt ?? test.ScheduledTime).ToLocalTime().ToString("MMM dd, yyyy · hh:mm tt"),
            FontFamily = (FontFamily)FindResource("FontMono"),
            FontSize = 11,
            Foreground = (SolidColorBrush)FindResource("Ink3Brush")
        });

        if (TestArenaCoordinator.CanReschedule(test))
        {
            if (test.State == TestState.Shelved)
            {
                var btnReschedule = new Button
                {
                    Content = "↺ Re-schedule (Tomorrow)",
                    ToolTip = "Restore this shelved test to tomorrow's schedule",
                    Style = (Style)FindResource("ActionButtonStyle"),
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(0, 4, 0, 0),
                    FontSize = 11,
                    Foreground = (SolidColorBrush)FindResource("OchreBrush")
                };
                btnReschedule.Click += (s, e) =>
                {
                    if (_storage == null) return;
                    TestArenaCoordinator.RescheduleForTomorrow(test);
                    _storage.UpdateScheduledTest(test);
                };
                dateStack.Children.Add(btnReschedule);
            }
            else if (test.State == TestState.Completed || test.State == TestState.Breached)
            {
                var btnRestore = new Button
                {
                    Content = "↺ Restore to Upcoming",
                    ToolTip = "Restore this test back to the Upcoming Battle Map as scheduled",
                    Style = (Style)FindResource("ActionButtonStyle"),
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(0, 4, 0, 0),
                    FontSize = 11,
                    Foreground = (SolidColorBrush)FindResource("OchreBrush")
                };
                btnRestore.Click += (s, e) =>
                {
                    if (_storage == null) return;
                    DateTime target = test.ScheduledTime < DateTime.Now ? DateTime.Now.AddHours(1) : test.ScheduledTime;
                    TestArenaCoordinator.RescheduleForDate(test, target);
                    _storage.UpdateScheduledTest(test);
                };
                dateStack.Children.Add(btnRestore);
            }
            else if (test.State == TestState.Missed)
            {
                var btnRebook = new Button
                {
                    Content = "↺ Re-schedule (+15m)",
                    ToolTip = "Re-schedule this missed test for +15m",
                    Style = (Style)FindResource("ActionButtonStyle"),
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(0, 4, 0, 0),
                    FontSize = 11,
                    Foreground = (SolidColorBrush)FindResource("OchreBrush")
                };
                btnRebook.Click += (s, e) =>
                {
                    if (_storage == null) return;
                    TestArenaCoordinator.RescheduleForDate(test, DateTime.Now.AddMinutes(15));
                    _storage.UpdateScheduledTest(test);
                };
                dateStack.Children.Add(btnRebook);
            }
        }
        else
        {
            var pixiePill = new Border
            {
                Background = (SolidColorBrush)FindResource("SealSoftBrush"),
                BorderBrush = (SolidColorBrush)FindResource("SealBrush"),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            pixiePill.Child = new TextBlock
            {
                Text = "⚡ Iron Oath Forfeited",
                FontFamily = (FontFamily)FindResource("FontMono"),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = (SolidColorBrush)FindResource("SealBrush")
            };
            dateStack.Children.Add(pixiePill);
        }
        Grid.SetColumn(dateStack, 3);
        grid.Children.Add(dateStack);

        row.Child = grid;
        return row;
    }

    private void TxtTestTitle_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (TxtTestTitleWatermark != null)
        {
            TxtTestTitleWatermark.Visibility = string.IsNullOrEmpty(TxtTestTitle.Text) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void TxtTestUrl_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (TxtTestUrlWatermark != null)
        {
            TxtTestUrlWatermark.Visibility = string.IsNullOrEmpty(TxtTestUrl.Text) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void TxtPortalUrl_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (TxtPortalUrlWatermark != null)
        {
            TxtPortalUrlWatermark.Visibility = string.IsNullOrEmpty(TxtPortalUrl.Text) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void BtnPasteFromClipboard_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string clip = Clipboard.GetText()?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(clip)) return;

            if (clip.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || clip.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                TxtTestUrl.Text = clip;
                if (string.IsNullOrWhiteSpace(TxtTestTitle.Text))
                {
                    try
                    {
                        var uri = new Uri(clip);
                        TxtTestTitle.Text = uri.Host;
                    }
                    catch { }
                }

                if (clip.Contains("gateoverflow", StringComparison.OrdinalIgnoreCase))
                {
                    TxtPortalUrl.Text = "https://gateoverflow.in";
                }
            }
            else
            {
                TxtTestTitle.Text = clip;
            }
        }
        catch { }
    }

    private void BtnAddScheduledTest_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;

        string title = TxtTestTitle.Text.Trim();
        string url = TxtTestUrl.Text.Trim();
        string portalUrl = TxtPortalUrl.Text.Trim();

        if (string.IsNullOrWhiteSpace(title))
        {
            MessageBox.Show("Please enter a title for the test or quiz.", "Flowmodoro Test Arena", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            MessageBox.Show("Please enter the test URL.", "Flowmodoro Test Arena", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        int hour = CboTestHour.SelectedIndex >= 0 ? CboTestHour.SelectedIndex : DateTime.Now.Hour;
        int minute = CboTestMinute.SelectedIndex >= 0 ? CboTestMinute.SelectedIndex * 5 : DateTime.Now.Minute;

        DateTime selectedDate = DpTestDate?.SelectedDate ?? TestArenaCoordinator.GetToday();
        DateTime targetTime = TestArenaCoordinator.CombineDateAndTime(selectedDate, hour, minute);

        var newTest = new ScheduledTestItem
        {
            Title = title,
            TestUrl = url,
            PortalUrl = portalUrl,
            ScheduledTime = targetTime,
            State = TestState.Scheduled
        };

        _storage.AddScheduledTest(newTest);

        TxtTestTitle.Text = string.Empty;
        TxtTestUrl.Text = string.Empty;
        TxtPortalUrl.Text = string.Empty;
    }

    private void BtnDateToday_Click(object sender, RoutedEventArgs e)
    {
        if (DpTestDate != null) DpTestDate.SelectedDate = TestArenaCoordinator.GetToday();
    }

    private void BtnDateTomorrow_Click(object sender, RoutedEventArgs e)
    {
        if (DpTestDate != null) DpTestDate.SelectedDate = TestArenaCoordinator.GetTomorrow();
    }

    private void BtnDateThisSunday_Click(object sender, RoutedEventArgs e)
    {
        if (DpTestDate != null) DpTestDate.SelectedDate = TestArenaCoordinator.GetThisSunday();
    }

    private void BtnDateNextSunday_Click(object sender, RoutedEventArgs e)
    {
        if (DpTestDate != null) DpTestDate.SelectedDate = TestArenaCoordinator.GetNextSunday();
    }

    private void BtnTime10am_Click(object sender, RoutedEventArgs e)
    {
        if (CboTestHour != null) CboTestHour.SelectedIndex = 10;
        if (CboTestMinute != null) CboTestMinute.SelectedIndex = 0;
    }

    private void BtnTime2pm_Click(object sender, RoutedEventArgs e)
    {
        if (CboTestHour != null) CboTestHour.SelectedIndex = 14;
        if (CboTestMinute != null) CboTestMinute.SelectedIndex = 0;
    }

    private void BtnTime6pm_Click(object sender, RoutedEventArgs e)
    {
        if (CboTestHour != null) CboTestHour.SelectedIndex = 18;
        if (CboTestMinute != null) CboTestMinute.SelectedIndex = 0;
    }

    private void ScheduleMode_Checked(object sender, RoutedEventArgs e)
    {
        if (PanelSingleSchedule == null || PanelBatchSchedule == null) return;

        bool isSingle = RbScheduleSingle?.IsChecked == true;
        PanelSingleSchedule.Visibility = isSingle ? Visibility.Visible : Visibility.Collapsed;
        PanelBatchSchedule.Visibility = isSingle ? Visibility.Collapsed : Visibility.Visible;

        if (!isSingle)
        {
            UpdateBatchPreview();
        }
    }

    private void BatchParams_Changed(object sender, RoutedEventArgs e)
    {
        UpdateBatchPreview();
    }

    private void TxtBatchInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateBatchPreview();
    }

    private void UpdateBatchPreview()
    {
        if (TxtBatchInput == null || IcBatchPreview == null || TxtBatchSummary == null || BtnBatchScheduleAll == null)
            return;

        DateTime anchorDate = DpBatchAnchorDate?.SelectedDate ?? DateTime.Today.AddDays(1);
        int hour = (CboBatchHour?.SelectedIndex >= 0) ? CboBatchHour.SelectedIndex : 10;
        int minute = (CboBatchMinute?.SelectedIndex >= 0) ? CboBatchMinute.SelectedIndex * 5 : 0;
        TimeSpan defaultTime = new TimeSpan(hour, minute, 0);
        bool optimizeGate = ChkOptimizeGateOverflow?.IsChecked != false;

        var parseResult = BatchScheduleParser.Parse(TxtBatchInput.Text, anchorDate, defaultTime, optimizeGate);

        TxtBatchSummary.Text = parseResult.SummaryText;
        IcBatchPreview.ItemsSource = parseResult.Items;

        BtnBatchScheduleAll.IsEnabled = parseResult.ValidCount > 0;
        BtnBatchScheduleAll.Content = parseResult.ValidCount > 0
            ? $"🚀 Schedule All {parseResult.ValidCount} Tests"
            : "🚀 Schedule All Tests";
    }

    private void BtnShiftMinus1d_Click(object sender, RoutedEventArgs e)
    {
        if (DpBatchAnchorDate != null)
        {
            DpBatchAnchorDate.SelectedDate = TestArenaCoordinator.ShiftDate(DpBatchAnchorDate.SelectedDate ?? TestArenaCoordinator.GetToday(), -1);
        }
    }

    private void BtnShiftPlus1d_Click(object sender, RoutedEventArgs e)
    {
        if (DpBatchAnchorDate != null)
        {
            DpBatchAnchorDate.SelectedDate = TestArenaCoordinator.ShiftDate(DpBatchAnchorDate.SelectedDate ?? TestArenaCoordinator.GetToday(), 1);
        }
    }

    private void BtnShiftPlus2d_Click(object sender, RoutedEventArgs e)
    {
        if (DpBatchAnchorDate != null)
        {
            DpBatchAnchorDate.SelectedDate = TestArenaCoordinator.ShiftDate(DpBatchAnchorDate.SelectedDate ?? TestArenaCoordinator.GetToday(), 2);
        }
    }

    private void BtnRowDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not ParsedBatchItem item || TxtBatchInput == null)
            return;

        var lines = TxtBatchInput.Text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None).ToList();
        int targetIndex = item.LineNumber - 1;
        if (targetIndex >= 0 && targetIndex < lines.Count && lines[targetIndex].Trim() == item.RawLine.Trim())
        {
            lines.RemoveAt(targetIndex);
        }
        else
        {
            int found = lines.FindIndex(l => l.Trim() == item.RawLine.Trim());
            if (found >= 0)
            {
                lines.RemoveAt(found);
            }
        }

        TxtBatchInput.Text = string.Join(Environment.NewLine, lines);
    }

    private void BtnRowDayBack_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not ParsedBatchItem item || TxtBatchInput == null)
            return;

        var lines = TxtBatchInput.Text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None).ToList();
        int targetIndex = item.LineNumber - 1;
        if (targetIndex < 0 || targetIndex >= lines.Count || lines[targetIndex].Trim() != item.RawLine.Trim())
        {
            targetIndex = lines.FindIndex(l => l.Trim() == item.RawLine.Trim());
        }

        if (targetIndex >= 0 && targetIndex < lines.Count)
        {
            string oldLine = lines[targetIndex];
            var dayRegex = new Regex(@"^(?<prefix>\s*(?:Day\s*|D))(?<num>\d+)(?<rest>.*)$", RegexOptions.IgnoreCase);
            var match = dayRegex.Match(oldLine);
            if (match.Success && int.TryParse(match.Groups["num"].Value, out int currentDay))
            {
                if (currentDay > 1)
                {
                    int prevDay = currentDay - 1;
                    lines[targetIndex] = $"{match.Groups["prefix"].Value}{prevDay}{match.Groups["rest"].Value}";
                    TxtBatchInput.Text = string.Join(Environment.NewLine, lines);
                }
            }
        }
    }

    private void BtnRowDayForward_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not ParsedBatchItem item || TxtBatchInput == null)
            return;

        var lines = TxtBatchInput.Text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None).ToList();
        int targetIndex = item.LineNumber - 1;
        if (targetIndex < 0 || targetIndex >= lines.Count || lines[targetIndex].Trim() != item.RawLine.Trim())
        {
            targetIndex = lines.FindIndex(l => l.Trim() == item.RawLine.Trim());
        }

        if (targetIndex >= 0 && targetIndex < lines.Count)
        {
            string oldLine = lines[targetIndex];
            var dayRegex = new Regex(@"^(?<prefix>\s*(?:Day\s*|D))(?<num>\d+)(?<rest>.*)$", RegexOptions.IgnoreCase);
            var match = dayRegex.Match(oldLine);
            if (match.Success && int.TryParse(match.Groups["num"].Value, out int currentDay))
            {
                int nextDay = currentDay + 1;
                lines[targetIndex] = $"{match.Groups["prefix"].Value}{nextDay}{match.Groups["rest"].Value}";
                TxtBatchInput.Text = string.Join(Environment.NewLine, lines);
            }
        }
    }

    private void BtnBatchDateTomorrow_Click(object sender, RoutedEventArgs e)
    {
        if (DpBatchAnchorDate != null) DpBatchAnchorDate.SelectedDate = TestArenaCoordinator.GetTomorrow();
    }

    private void BtnBatchDateToday_Click(object sender, RoutedEventArgs e)
    {
        if (DpBatchAnchorDate != null) DpBatchAnchorDate.SelectedDate = TestArenaCoordinator.GetToday();
    }

    private void BtnBatchDateNextMon_Click(object sender, RoutedEventArgs e)
    {
        if (DpBatchAnchorDate != null) DpBatchAnchorDate.SelectedDate = TestArenaCoordinator.GetNextMonday();
    }

    private void BtnBatchTime10am_Click(object sender, RoutedEventArgs e)
    {
        if (CboBatchHour != null) CboBatchHour.SelectedIndex = 10;
        if (CboBatchMinute != null) CboBatchMinute.SelectedIndex = 0;
    }

    private void BtnBatchTime2pm_Click(object sender, RoutedEventArgs e)
    {
        if (CboBatchHour != null) CboBatchHour.SelectedIndex = 14;
        if (CboBatchMinute != null) CboBatchMinute.SelectedIndex = 0;
    }

    private void BtnBatchTime6pm_Click(object sender, RoutedEventArgs e)
    {
        if (CboBatchHour != null) CboBatchHour.SelectedIndex = 18;
        if (CboBatchMinute != null) CboBatchMinute.SelectedIndex = 0;
    }

    private void BtnBatchPasteSample_Click(object sender, RoutedEventArgs e)
    {
        if (TxtBatchInput == null) return;
        TxtBatchInput.Text = @"# 60-Day GATE Revision Campaign (Sample)
Day 1: CN #1 Basics & Framing | https://gateoverflow.in/quiz/?exam_id=1055 | 10:00 AM
Day 2: CN #2 Flow & Error Control | https://gateoverflow.in/quiz/?exam_id=1056 | 10:00 AM
Day 4: CN #3 IP Addressing & Routing | https://gateoverflow.in/quiz/?exam_id=1057 | 02:00 PM
Day 6: CN #4 Transport & TCP Congestion | https://gateoverflow.in/quiz/?exam_id=1058 | 10:00 AM
Day 8: CN #5 Application Layer (DNS/HTTP) | https://gateoverflow.in/quiz/?exam_id=1059 | 10:00 AM
Day 11: CN Subject Grand Mock | https://gateoverflow.in/quiz/?exam_id=1060 | 02:00 PM
Day 14: OS #1 CPU Scheduling Drills | https://gateoverflow.in/quiz/?exam_id=1061 | 10:00 AM
Day 16: OS #2 Synchronization & Semaphores | https://gateoverflow.in/quiz/?exam_id=1062 | 10:00 AM
Day 19: OS #3 Virtual Memory & Page Replacement | https://gateoverflow.in/quiz/?exam_id=1063 | 06:00 PM
Day 23: OS Subject Grand Mock | https://gateoverflow.in/quiz/?exam_id=1064 | 02:00 PM
Day 27: Solve 50 PYQs on Pipelining & Cache Memory | 10:00 AM
Day 30: Full Length Mock Exam #1 | https://gateoverflow.in/quiz/?exam_id=2001 | 02:00 PM";
    }

    private void BtnBatchPasteClipboard_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                string text = Clipboard.GetText();
                if (TxtBatchInput != null) TxtBatchInput.Text = text;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not paste from clipboard: {ex.Message}", "Flowmodoro", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnBatchClear_Click(object sender, RoutedEventArgs e)
    {
        if (TxtBatchInput != null)
        {
            TxtBatchInput.Text = string.Empty;
        }
    }

    private void BtnBatchScheduleAll_Click(object sender, RoutedEventArgs e)
    {
        if (TxtBatchInput == null || _storage == null || _engine == null) return;

        DateTime anchorDate = DpBatchAnchorDate?.SelectedDate ?? DateTime.Today.AddDays(1);
        int hour = (CboBatchHour?.SelectedIndex >= 0) ? CboBatchHour.SelectedIndex : 10;
        int minute = (CboBatchMinute?.SelectedIndex >= 0) ? CboBatchMinute.SelectedIndex * 5 : 0;
        TimeSpan defaultTime = new TimeSpan(hour, minute, 0);
        bool optimizeGate = ChkOptimizeGateOverflow?.IsChecked != false;

        var parseResult = BatchScheduleParser.Parse(TxtBatchInput.Text, anchorDate, defaultTime, optimizeGate);
        if (parseResult.ValidCount == 0)
        {
            MessageBox.Show("No valid test entries found to schedule. Please check the syntax.", "Flowmodoro Test Arena", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string warning = parseResult.InvalidCount > 0
            ? $"\n\nNote: {parseResult.InvalidCount} invalid line(s) will be skipped."
            : "";

        var confirm = MessageBox.Show(
            $"Schedule {parseResult.ValidCount} tests from {parseResult.MinDate:MMM dd, yyyy} to {parseResult.MaxDate:MMM dd, yyyy}?{warning}",
            "Confirm Battle Campaign Scheduling",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        var itemsToAdd = parseResult.Items
            .Where(i => i.IsValid)
            .Select(i => new ScheduledTestItem
            {
                Title = i.Title,
                TestUrl = i.TestUrl,
                PortalUrl = i.PortalUrl,
                ScheduledTime = i.ScheduledDateTime,
                State = TestState.Scheduled
            })
            .ToList();

        _storage.AddScheduledTests(itemsToAdd);

        TxtBatchInput.Text = string.Empty;

        _engine.SendNotification("Battle Campaign Scheduled", $"Successfully scheduled {itemsToAdd.Count} tests spanning until {parseResult.MaxDate:MMM dd}!");
    }

    private void BtnPrevMonth_Click(object sender, RoutedEventArgs e)
    {
        _currentCalendarMonth = _currentCalendarMonth.AddMonths(-1);
        RenderBattleCalendar();
    }

    private void BtnNextMonth_Click(object sender, RoutedEventArgs e)
    {
        _currentCalendarMonth = _currentCalendarMonth.AddMonths(1);
        RenderBattleCalendar();
    }

    private void BtnCalendarToday_Click(object sender, RoutedEventArgs e)
    {
        _currentCalendarMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        _selectedCalendarFilterDate = DateTime.Today;
        if (DpTestDate != null) DpTestDate.SelectedDate = DateTime.Today;
        RequestRefresh();
    }

    private void BtnClearCalendarFilter_Click(object sender, RoutedEventArgs e)
    {
        _selectedCalendarFilterDate = null;
        RequestRefresh();
    }

    private void BtnPreset15m_Click(object sender, RoutedEventArgs e) => SetPresetTime(DateTime.Now.AddMinutes(15));
    private void BtnPreset30m_Click(object sender, RoutedEventArgs e) => SetPresetTime(DateTime.Now.AddMinutes(30));
    private void BtnPresetToday6pm_Click(object sender, RoutedEventArgs e) => SetPresetTime(DateTime.Today.AddHours(18));
    private void BtnPresetTomorrow10am_Click(object sender, RoutedEventArgs e) => SetPresetTime(DateTime.Today.AddDays(1).AddHours(10));

    private void SetPresetTime(DateTime dt)
    {
        InitTestArenaTimePickers();
        if (CboTestHour != null) CboTestHour.SelectedIndex = dt.Hour;
        if (CboTestMinute != null) CboTestMinute.SelectedIndex = Math.Clamp(dt.Minute / 5, 0, 11);
    }

    private void BtnDashboardReignite_Click(object sender, RoutedEventArgs e)
    {
        if (_engine == null) return;
        _engine.ReigniteActiveTest();
    }

    private void BtnDashboardDoneTest_Click(object sender, RoutedEventArgs e)
    {
        if (_engine == null) return;
        var test = _engine.GetActiveOrBreachedTest();
        if (test != null)
        {
            _engine.FinishExamAttempt(test.Id);
        }
        else
        {
            _engine.ClearMeltdownManual();
        }
    }

    private void BtnDashboardClearHazard_Click(object sender, RoutedEventArgs e)
    {
        if (_engine == null) return;
        _engine.ClearMeltdownManual();
    }

    public void ClearMeltdownDevMode()
    {
        if (_engine == null) return;
        _engine.ClearMeltdownManual();
        MessageBox.Show("Meltdown hazard state cleared. Normal interface restored.", "Flowmodoro Dev Mode", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
