using System;



using System.Collections.Generic;



using System.Linq;



using System.Windows;



using System.Windows.Controls;



using System.Windows.Media;



using System.Windows.Shapes;



using Flowmodoro.Models;



using Flowmodoro.Services;



using Color = System.Windows.Media.Color;



using ColorConverter = System.Windows.Media.ColorConverter;



using Brush = System.Windows.Media.Brush;



using Brushes = System.Windows.Media.Brushes;



using Point = System.Windows.Point;



using HorizontalAlignment = System.Windows.HorizontalAlignment;



using Key = System.Windows.Input.Key;



using Cursors = System.Windows.Input.Cursors;



using Application = System.Windows.Application;



using FontFamily = System.Windows.Media.FontFamily;



using UserControl = System.Windows.Controls.UserControl;



using TextBox = System.Windows.Controls.TextBox;







namespace Flowmodoro.Views.Tabs;







public partial class StatsHistoryTabView : UserControl



{



    // Washi & Sumi Static Frozen Palette



    private static readonly SolidColorBrush BrushPaper = CreateFrozenBrush("#F4EEE3");



    private static readonly SolidColorBrush BrushPaper3 = CreateFrozenBrush("#E1D7C4");



    private static readonly SolidColorBrush BrushInk = CreateFrozenBrush("#1D1A16");



    private static readonly SolidColorBrush BrushInk3 = CreateFrozenBrush("#8A8173");



    private static readonly SolidColorBrush BrushRule = CreateFrozenBrush("#D6CBB6");



    private static readonly SolidColorBrush BrushSeal = CreateFrozenBrush("#D2482A");



    private static readonly SolidColorBrush BrushMoss = CreateFrozenBrush("#5F7348");



    private static SolidColorBrush CreateFrozenBrush(string hex)



    {



        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));



        brush.Freeze();



        return brush;



    }







    private StorageService? _storage;



    private TimerEngine? _engine;



    private HudWindow? _hudWindow;



    private bool _isInitializing = true;



    private int _selectedTrendDays = 7;
    private DateTime _lastRibbonRenderUtc = DateTime.MinValue;
    private string? _cachedLedgerDate;
    private long _cachedLedgerRevision = -1;
    private List<SessionRecord> _cachedTodaySessions = new();
    private int _cachedPauseCount;
    private long? _cachedHistoricalAverageMs;
    private TimerState _lastRibbonState = TimerState.Idle;







    public ScrollViewer ScrollViewer => HistoryScrollViewer;



    public Border PanelTrimFocus => TrimFocusControl.ContainerBorder;



    public TextBox TxtTrimMinutes => TrimFocusControl.MinutesTextBox;



    public TextBlock TxtTrimPreview => TrimFocusControl.PreviewTextBlock;



    public void SelectTomorrowTodos() => TaskEditor.SelectTomorrowTodos();
    public void SelectTodayTodos() => TaskEditor.SelectTodayTodos();

    public StatsHistoryTabView()



    {



        InitializeComponent();



    }







    public void Initialize(StorageService storage, TimerEngine engine, HudWindow hudWindow)



    {



        _storage = storage;



        _engine = engine;



        _hudWindow = hudWindow;
        TaskEditor.Initialize(storage, engine, HistoryScrollViewer);







        TrimFocusControl.Initialize(_storage, () =>



        {



            RefreshData();



            _hudWindow?.UpdateVaultDisplay();



        });







        RefreshData();



        _isInitializing = false;



    }

    public void SyncModuleVisibility()
    {
        if (_storage == null) return;

        bool showDrift = _storage.Settings.DriftTrackingEnabled;
        bool showVault = _storage.Settings.VaultEnabled;

        if (RowOvertimeDrift != null)
            RowOvertimeDrift.Visibility = showDrift ? Visibility.Visible : Visibility.Collapsed;
        if (DividerOvertimeDrift != null)
            DividerOvertimeDrift.Visibility = showDrift ? Visibility.Visible : Visibility.Collapsed;

        if (RowVaultBank != null)
            RowVaultBank.Visibility = showVault ? Visibility.Visible : Visibility.Collapsed;
        if (DividerVaultBank != null)
            DividerVaultBank.Visibility = showVault ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ApplyResponsiveLayout(bool compact)
    {
        if (HistoryContentStack != null)
            HistoryContentStack.Margin = compact ? new Thickness(20, 4, 20, 24) : new Thickness(32, 6, 32, 36);
        if (TopLedgerBorder != null)
        {
            TopLedgerBorder.Padding = compact ? new Thickness(0, 0, 0, 18) : new Thickness(0, 0, 0, 26);
            TopLedgerBorder.Margin = compact ? new Thickness(0, 0, 0, 18) : new Thickness(0, 0, 0, 26);
        }

        double heroDigits = compact ? 58 : 82;
        double heroUnits = compact ? 34 : 48;
        double rowMetrics = compact ? 26 : 32;

        if (RunFocusHours != null) RunFocusHours.FontSize = heroDigits;
        if (RunFocusMins != null) RunFocusMins.FontSize = heroDigits;
        if (RunFocusHoursUnit != null) RunFocusHoursUnit.FontSize = heroUnits;
        if (RunFocusMinsUnit != null) RunFocusMinsUnit.FontSize = heroUnits;

        if (TxtTodayBreak != null) TxtTodayBreak.FontSize = rowMetrics;
        if (TxtTodayDrift != null) TxtTodayDrift.FontSize = rowMetrics;
        if (TxtVaultBalance != null) TxtVaultBalance.FontSize = rowMetrics;
        if (TaskEditor != null) TaskEditor.Margin = compact ? new Thickness(0, 0, 0, 18) : new Thickness(0, 0, 0, 26);
    }







    // --- TOP LEDGER & PROPORTIONAL DAY RIBBON ---







    public void UpdateLiveMetricCards(bool forceRibbon = false)



    {



        if (_storage == null || _engine == null) return;







        DateTime studyDate = StorageService.GetStudyDate();



        string todayKey = studyDate.ToString("yyyy-MM-dd");



        TxtLedgerDate.Text = studyDate.ToString("dddd · dd MMMM").ToUpperInvariant();







        long todayFocus = 0;



        long todayBreak = 0;



        long todayDrift = 0;







        if (_storage.Data.DailyStats.TryGetValue(todayKey, out var daily))



        {



            todayFocus = daily.FocusMs;



            todayBreak = daily.BreakMs;



            todayDrift = daily.DriftMs;



        }







        if (_engine.CurrentState == TimerState.Focus || _engine.CurrentState == TimerState.Paused)



        {



            todayFocus += _engine.GetCurrentFocusMs();



        }



        else if (_engine.CurrentState == TimerState.Break)



        {



            todayBreak += _engine.GetElapsedBreakMs();



        }



        else if (_engine.CurrentState == TimerState.Drift)



        {



            todayDrift += _engine.GetCurrentDriftMs();



        }







        // 1. Format Hero Focus Readout (Fraunces 82px numerals + 48px h/m units)



        TimeSpan focusTs = TimeSpan.FromMilliseconds(todayFocus);



        if (focusTs.TotalHours >= 1.0)



        {



            RunFocusHours.Text = $"{(int)focusTs.TotalHours}";



            RunFocusHoursUnit.Text = "h ";



            RunFocusMins.Text = $"{focusTs.Minutes:D2}";



            RunFocusMinsUnit.Text = "m";



        }



        else



        {



            RunFocusHours.Text = string.Empty;



            RunFocusHoursUnit.Text = string.Empty;



            RunFocusMins.Text = $"{focusTs.Minutes}";



            RunFocusMinsUnit.Text = "m";



        }







        // 2. Dynamic Comparison Against Historical Daily Average



        bool ledgerChanged = _cachedLedgerDate != todayKey
            || _cachedLedgerRevision != _storage.DataRevision;
        if (ledgerChanged)
        {
            RefreshLedgerCache(todayKey);
        }







        if (todayFocus <= 0)



        {



            RunFocusComparison.Text = "begin the first stroke when ready.";



        }



        else if (_cachedHistoricalAverageMs is long avgHistoricalMs)
        {



            long diffMs = todayFocus - avgHistoricalMs;



            if (Math.Abs(diffMs) < 5 * 60_000)



            {



                RunFocusComparison.Text = "right on pace with your daily average.";



            }



            else if (diffMs > 0)



            {



                RunFocusComparison.Text = $"steady. {FormatTime(diffMs)} ahead of your daily average.";



            }



            else



            {



                RunFocusComparison.Text = $"steady. {FormatTime(-diffMs)} short of your daily average.";



            }



        }



        else



        {



            RunFocusComparison.Text = "laying down the baseline for your study ledger.";



        }







        // 3. Right Ledger Rows



        int pauseCount = _cachedPauseCount +



                         (_engine.CurrentState == TimerState.Break ? 1 : 0);



        long avgBreakMs = pauseCount > 0 ? todayBreak / pauseCount : 0;







        TxtTodayBreak.Text = FormatTime(todayBreak);



        TxtBreakNote.Text = pauseCount > 0



            ? $"{pauseCount} {(pauseCount == 1 ? "pause" : "pauses")} · avg {FormatTime(avgBreakMs)}"



            : "0 pauses · earned rest";







        TxtTodayDrift.Text = todayDrift > 0 ? FormatTime(todayDrift) : "0m";



        BtnResetDrift.Visibility = todayDrift > 0 ? Visibility.Visible : Visibility.Collapsed;







        TxtVaultBalance.Text = FormatTime(_storage.Data.VaultBalanceMs);

        SyncModuleVisibility();



        if (_storage.IsFirstBloodUnlocked(todayKey))



        {



            long bonusMs = _storage.Data.DailyStats.TryGetValue(todayKey, out var ds) ? ds.FirstBloodBonusMs : 0;



            TxtVaultNote.Text = bonusMs > 0



                ? "First Blood (+1h) unlocked <10 AM"



                : "First Blood done (missed 10 AM +1h)";



        }



        else



        {



            TxtVaultNote.Text = StorageService.IsBeforeFirstBloodCutoff()



                ? "Complete 15m <10 AM for +1h Vault"



                : "10 AM First Blood window passed";



        }







        // 4. Proportional Day Ribbon (throttled to 30s unless state/session count changed or forced)
        DateTime nowUtc = DateTime.UtcNow;
        bool shouldRenderRibbon = forceRibbon || ledgerChanged
            || _engine.CurrentState != _lastRibbonState
            || (nowUtc - _lastRibbonRenderUtc).TotalSeconds >= 30.0;

        if (shouldRenderRibbon)
        {
            _lastRibbonRenderUtc = nowUtc;
            _lastRibbonState = _engine.CurrentState;
            RenderDayRibbon(_cachedTodaySessions);
        }



    }







    private void RefreshLedgerCache(string todayKey)
    {
        var storage = _storage!;
        _cachedTodaySessions = storage.Data.Sessions
            .Where(session => StorageService.GetSessionStudyDateKey(session) == todayKey)
            .OrderBy(session => session.Timestamp)
            .ToList();
        _cachedPauseCount = _cachedTodaySessions.Count(session => session.BreakDurationMs > 0);
        _cachedHistoricalAverageMs = (long?)storage.Data.DailyStats
            .Where(day => day.Key != todayKey && day.Value.FocusMs > 0)
            .Average(day => (long?)day.Value.FocusMs);
        _cachedLedgerDate = todayKey;
        _cachedLedgerRevision = storage.DataRevision;
    }

    private void RenderDayRibbon(List<SessionRecord> todaySessions)



    {



        if (_engine == null) return;







        DayRibbonGrid.Children.Clear();



        DayRibbonGrid.ColumnDefinitions.Clear();







        var segments = new List<(char type, double minutes)>();







        foreach (var s in todaySessions)



        {



            if (s.FocusDurationMs > 0)



                segments.Add(('f', Math.Max(1.0, s.FocusDurationMs / 60000.0)));



            if (s.BreakDurationMs > 0)



                segments.Add(('b', Math.Max(1.0, s.BreakDurationMs / 60000.0)));



            if (s.DriftDurationMs > 0)



                segments.Add(('d', Math.Max(1.0, s.DriftDurationMs / 60000.0)));



        }







        // Append live active session segment



        if ((_engine.CurrentState == TimerState.Focus || _engine.CurrentState == TimerState.Paused) && _engine.GetCurrentFocusMs() > 0)



        {



            segments.Add(('f', Math.Max(1.0, _engine.GetCurrentFocusMs() / 60000.0)));



        }



        else if (_engine.CurrentState == TimerState.Break && _engine.GetElapsedBreakMs() > 0)



        {



            segments.Add(('b', Math.Max(1.0, _engine.GetElapsedBreakMs() / 60000.0)));



        }



        else if (_engine.CurrentState == TimerState.Drift && _engine.GetCurrentDriftMs() > 0)



        {



            segments.Add(('d', Math.Max(1.0, _engine.GetCurrentDriftMs() / 60000.0)));



        }







        var driftBrush = (Brush)Application.Current.FindResource("DriftStripeBrush");







        if (segments.Count > 0)



        {



            double totalSegMins = segments.Sum(x => x.minutes);



            double baselineMins = Math.Max(totalSegMins, 180.0); // Minimum 3-hour visual scale so early sessions don't stretch 100%







            for (int i = 0; i < segments.Count; i++)



            {



                var seg = segments[i];



                DayRibbonGrid.ColumnDefinitions.Add(new ColumnDefinition



                {



                    Width = new GridLength(seg.minutes, GridUnitType.Star)



                });







                Brush fill = seg.type switch



                {



                    'f' => BrushInk,



                    'b' => BrushMoss,



                    _ => driftBrush



                };







                var rect = new Border



                {



                    Background = fill,



                    Margin = new Thickness(0, 0, 0.5, 0)



                };



                Grid.SetColumn(rect, i);



                DayRibbonGrid.Children.Add(rect);



            }







            if (baselineMins > totalSegMins)



            {



                DayRibbonGrid.ColumnDefinitions.Add(new ColumnDefinition



                {



                    Width = new GridLength(baselineMins - totalSegMins, GridUnitType.Star)



                });



            }



        }







        // Time Axis Labels



        DateTime now = DateTime.Now;



        DateTime firstStart = todaySessions.Count > 0



            ? todaySessions[0].Timestamp.ToLocalTime().AddMilliseconds(-todaySessions[0].FocusDurationMs)



            : now.Date.AddHours(8);







        if (firstStart > now) firstStart = now.AddHours(-2);



        TimeSpan span = now - firstStart;



        if (span.TotalMinutes < 60)



        {



            firstStart = now.AddHours(-4);



            span = TimeSpan.FromHours(4);



        }







        TxtRibbonT1.Text = firstStart.ToString("HH:mm");



        TxtRibbonT2.Text = firstStart.AddMinutes(span.TotalMinutes * 0.25).ToString("HH:mm");



        TxtRibbonT3.Text = firstStart.AddMinutes(span.TotalMinutes * 0.50).ToString("HH:mm");



        TxtRibbonT4.Text = firstStart.AddMinutes(span.TotalMinutes * 0.75).ToString("HH:mm");



        TxtRibbonNow.Text = $"{now:HH:mm} · now";



    }







    private void BtnResetDrift_Click(object sender, RoutedEventArgs e)



    {



        if (_storage == null || _hudWindow == null) return;



        _storage.ResetTodayDrift();



        UpdateLiveMetricCards(forceRibbon: true);



        _hudWindow.UpdateDriftDisplay();



    }







    private void BtnToggleTrimFocus_Click(object sender, RoutedEventArgs e)



    {



        TrimFocusControl.Toggle();



    }







    public void RefreshData()



    {



        if (_storage == null || _engine == null) return;



        UpdateLiveMetricCards(forceRibbon: true);



        RenderTrendChart(_selectedTrendDays);



    }







    // --- FOCUS TREND SPLINE LINE CHART (Washi & Sumi Style) ---







    private void RenderTrendChart(int daysCount)



    {



        if (_storage == null || _engine == null) return;







        TrendChartCanvas.Children.Clear();



        TrendYAxisCanvas.Children.Clear();



        TrendXAxisCanvas.Children.Clear();







        var fontMono = (FontFamily)Application.Current.FindResource("FontMono");



        TxtTrendTitle.Text = $"Focus trajectory — last {daysCount} days";







        double canvasWidth = TrendChartCanvas.ActualWidth;



        if (canvasWidth <= 20) canvasWidth = 760;



        double canvasHeight = TrendChartCanvas.ActualHeight;



        if (canvasHeight <= 20) canvasHeight = 156;







        DateTime today = StorageService.GetStudyDate();



        var dataPoints = new List<(DateTime date, long focusMs)>();







        for (int i = daysCount - 1; i >= 0; i--)



        {



            DateTime date = today.AddDays(-i);



            string key = date.ToString("yyyy-MM-dd");



            long focusMs = 0;



            if (_storage.Data.DailyStats.TryGetValue(key, out var stat))



            {



                focusMs = stat.FocusMs;



            }



            if (date == today && (_engine.CurrentState == TimerState.Focus || _engine.CurrentState == TimerState.Paused))



            {



                focusMs += _engine.GetCurrentFocusMs();



            }



            dataPoints.Add((date, focusMs));



        }







        // Key Metrics for the Selected Timeframe



        long totalPeriodFocusMs = dataPoints.Sum(d => d.focusMs);



        int activeDays = dataPoints.Count(d => d.focusMs > 0);



        double dailyAvg = activeDays > 0 ? (totalPeriodFocusMs / (double)activeDays) : 0;







        TxtTrendDailyAvg.Text = FormatTime((long)dailyAvg);



        TxtTrendDailyAvg.ToolTip = activeDays > 0 ? $"Average over {activeDays} active study days" : "No active study recorded in this timeframe";



        TxtTrendTotalTime.Text = FormatTime(totalPeriodFocusMs);



        TxtTrendTotalTime.ToolTip = $"Exact: {FormatDurationDetailed(totalPeriodFocusMs)} ({(totalPeriodFocusMs / 3600000.0):F1} hours total across last {daysCount} days)";







        var trendScale = StatsChartCalculator.CalculateTrendScale(dataPoints.Max(d => d.focusMs));



        long maxFocus = trendScale.MaxFocusMs;



        int gridDivisions = trendScale.Divisions;



        double gridStepY = canvasHeight / gridDivisions;







        // 1. Horizontal Dashed Rules & Y-Axis Labels



        for (int i = 0; i <= gridDivisions; i++)



        {



            double y = canvasHeight - (i * gridStepY);



            long timeAtLevel = trendScale.StepMs * i;







            var line = new Line



            {



                X1 = 0,



                X2 = canvasWidth,



                Y1 = y,



                Y2 = y,



                Stroke = BrushRule,



                StrokeThickness = 1,



                StrokeDashArray = new DoubleCollection { 3, 3 }



            };



            TrendChartCanvas.Children.Add(line);







            var yLabel = new TextBlock



            {



                Text = FormatTimeSimple(timeAtLevel),



                FontFamily = fontMono,



                FontSize = 9.5,



                Foreground = BrushInk3,



                TextAlignment = TextAlignment.Right,



                Width = 54



            };



            Canvas.SetLeft(yLabel, 0);



            Canvas.SetTop(yLabel, Math.Max(0, y - 6));



            TrendYAxisCanvas.Children.Add(yLabel);



        }







        // 2. Compute (x, y) coordinates



        var normPoints = StatsChartCalculator.NormalizeTrendPoints(



            dataPoints.Select(d => d.focusMs).ToList(),



            canvasWidth,



            canvasHeight,



            maxFocus);



        var points = normPoints.Select(p => new Point(p.X, p.Y)).ToList();







        if (points.Count > 1)



        {



            var splineGeom = new PathGeometry();



            var areaGeom = new PathGeometry();







            var splineFigure = new PathFigure { StartPoint = points[0], IsClosed = false };



            var areaFigure = new PathFigure { StartPoint = points[0], IsClosed = true };







            for (int i = 0; i < points.Count - 1; i++)



            {



                Point p1 = points[i];



                Point p2 = points[i + 1];



                double dx = p2.X - p1.X;







                Point cp1 = new Point(p1.X + dx * 0.45, p1.Y);



                Point cp2 = new Point(p2.X - dx * 0.45, p2.Y);







                var segment = new BezierSegment(cp1, cp2, p2, true);



                splineFigure.Segments.Add(segment);



                areaFigure.Segments.Add(segment);



            }







            areaFigure.Segments.Add(new LineSegment(new Point(canvasWidth, canvasHeight), true));



            areaFigure.Segments.Add(new LineSegment(new Point(0, canvasHeight), true));







            splineGeom.Figures.Add(splineFigure);



            areaGeom.Figures.Add(areaFigure);







            var areaGradient = new LinearGradientBrush



            {



                StartPoint = new Point(0, 0),



                EndPoint = new Point(0, 1)



            };



            areaGradient.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#2AD2482A"), 0.0));



            areaGradient.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#00D2482A"), 1.0));



            areaGradient.Freeze();







            TrendChartCanvas.Children.Add(new Path



            {



                Data = areaGeom,



                Fill = areaGradient



            });







            TrendChartCanvas.Children.Add(new Path



            {



                Data = splineGeom,



                Stroke = BrushInk,



                StrokeThickness = 2.0



            });



        }







        // 3. Draw Data Point Dots (Vermilion Hanko Seal active dots)



        for (int i = 0; i < points.Count; i++)



        {



            var pt = points[i];



            var data = dataPoints[i];







            bool hasData = data.focusMs > 0;



            double dotSize = hasData ? 7.5 : 4.5;







            var dot = new Ellipse



            {



                Width = dotSize,



                Height = dotSize,



                Fill = hasData ? BrushPaper : BrushPaper3,



                Stroke = hasData ? BrushSeal : BrushRule,



                StrokeThickness = hasData ? 2.0 : 1.0,



                Cursor = Cursors.Hand,



                ToolTip = $"{data.date:ddd, dd MMM yyyy}\nFocus: {FormatTime(data.focusMs)}"



            };







            Canvas.SetLeft(dot, pt.X - dotSize / 2);



            Canvas.SetTop(dot, pt.Y - dotSize / 2);



            TrendChartCanvas.Children.Add(dot);



        }







        // 4. Draw X-Axis Date Labels



        int labelSteps = 5;



        for (int i = 0; i <= labelSteps; i++)



        {



            int idx = (int)Math.Round((i / (double)labelSteps) * (dataPoints.Count - 1));



            var date = dataPoints[idx].date;



            double x = (idx / (double)(dataPoints.Count - 1)) * canvasWidth;







            var xLabel = new TextBlock



            {



                Text = date.ToString("dd MMM"),



                FontFamily = fontMono,



                FontSize = 9.5,



                Foreground = BrushInk3,



                HorizontalAlignment = HorizontalAlignment.Center



            };







            Canvas.SetLeft(xLabel, Math.Max(0, x - 22));



            Canvas.SetTop(xLabel, 5);



            TrendXAxisCanvas.Children.Add(xLabel);



        }



    }







    private void TrendChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e)



    {



        if (!_isInitializing)



        {



            RenderTrendChart(_selectedTrendDays);



        }



    }







    private void TrendTimeframe_Checked(object sender, RoutedEventArgs e)



    {



        if (_isInitializing) return;







        if (RadioTrend7?.IsChecked == true) _selectedTrendDays = 7;



        else if (RadioTrend14?.IsChecked == true) _selectedTrendDays = 14;



        else if (RadioTrend30?.IsChecked == true) _selectedTrendDays = 30;



        else if (RadioTrend60?.IsChecked == true) _selectedTrendDays = 60;







        RenderTrendChart(_selectedTrendDays);



    }







    private static string FormatTime(long ms)



    {



        TimeSpan ts = TimeSpan.FromMilliseconds(ms);



        if (ts.TotalHours >= 1)



        {



            return $"{(int)ts.TotalHours}h {ts.Minutes}m";



        }



        return $"{ts.Minutes}m";



    }







    private static string FormatTimeSimple(long ms)



    {



        TimeSpan ts = TimeSpan.FromMilliseconds(ms);



        return $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}";



    }







    private static string FormatDurationDetailed(long ms)



    {



        TimeSpan ts = TimeSpan.FromMilliseconds(ms);



        if (ts.TotalDays >= 1)



        {



            return $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}";



        }



        return $"{ts.Hours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}";



    }



}



