using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Point = System.Windows.Point;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Key = System.Windows.Input.Key;
using Cursors = System.Windows.Input.Cursors;
using MouseWheelEventArgs = System.Windows.Input.MouseWheelEventArgs;
using Keyboard = System.Windows.Input.Keyboard;
using ModifierKeys = System.Windows.Input.ModifierKeys;
using Application = System.Windows.Application;
using FontFamily = System.Windows.Media.FontFamily;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;
using TextBox = System.Windows.Controls.TextBox;

namespace Flowmodoro.Views.Tabs;

public partial class TasksHabitsView : UserControl
{
    // Washi & Sumi Static Frozen Palette
    private static readonly SolidColorBrush BrushPaper = CreateFrozenBrush("#F4EEE3");
    private static readonly SolidColorBrush BrushPaper3 = CreateFrozenBrush("#E1D7C4");
    private static readonly SolidColorBrush BrushInk = CreateFrozenBrush("#1D1A16");
    private static readonly SolidColorBrush BrushInk2 = CreateFrozenBrush("#4A443B");
    private static readonly SolidColorBrush BrushInk3 = CreateFrozenBrush("#8A8173");
    private static readonly SolidColorBrush BrushRule = CreateFrozenBrush("#D6CBB6");
    private static readonly SolidColorBrush BrushRuleSubtle = CreateFrozenBrush("#99D6CBB6");
    private static readonly SolidColorBrush BrushSeal = CreateFrozenBrush("#D2482A");
    private static readonly SolidColorBrush BrushSealSoft = CreateFrozenBrush("#F1D3C6");
    private static readonly SolidColorBrush BrushMoss = CreateFrozenBrush("#5F7348");
    private static readonly SolidColorBrush BrushMossSoft = CreateFrozenBrush("#DFE4CF");
    private static readonly SolidColorBrush BrushMossBorder = CreateFrozenBrush("#665F7348");
    private static readonly SolidColorBrush BrushOchre = CreateFrozenBrush("#C08A26");
    // Habit & Todo Row Brushes
    private static readonly SolidColorBrush BrushHabitRowBg = CreateFrozenBrush("#99F4EEE3");
    private static readonly SolidColorBrush BrushHabitRowBorder = CreateFrozenBrush("#99D6CBB6");
    private static readonly SolidColorBrush BrushSealUncheckedBorder = CreateFrozenBrush("#998A8173");
    private static readonly SolidColorBrush BrushSealCheckedInner = CreateFrozenBrush("#40FFFFFF");
    private static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private StorageService? _storage;
    private TimerEngine? _engine;
    private ScrollViewer? _parentScrollViewer;
    private bool _isEditingRow;
    private bool _showingTomorrowTodos;
    private bool _refreshQueued;

    public TasksHabitsView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && !_isEditingRow)
                RenderTodosAndHabits();
        };
    }

    public void Initialize(StorageService storage, TimerEngine engine, ScrollViewer parentScrollViewer)
    {
        _storage = storage;
        _engine = engine;
        _parentScrollViewer = parentScrollViewer;
        storage.TodosChanged += RequestRefresh;
        engine.StudyDayChanged += RequestRefresh;
        if (IsVisible)
            RenderTodosAndHabits();
    }

    private void RequestRefresh()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.InvokeAsync(RequestRefresh);
            return;
        }

        if (!IsVisible || _refreshQueued) return;

        _refreshQueued = true;
        Dispatcher.InvokeAsync(() =>
        {
            _refreshQueued = false;
            if (IsVisible && !_isEditingRow)
                RenderTodosAndHabits();
        }, DispatcherPriority.DataBind);
    }

    public void SelectTomorrowTodos() => RadioTodoTomorrow.IsChecked = true;
    public void SelectTodayTodos() => RadioTodoToday.IsChecked = true;

    private void ChildScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer sv)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && sv.ScrollableWidth > 0)
            {
                double targetH = sv.HorizontalOffset - ((e.Delta / 120.0) * 48.0);
                sv.ScrollToHorizontalOffset(Math.Max(0, Math.Min(sv.ScrollableWidth, targetH)));
                e.Handled = true;
                return;
            }
            bool canScrollUp = e.Delta > 0 && sv.VerticalOffset > 0;
            bool canScrollDown = e.Delta < 0 && sv.VerticalOffset < sv.ScrollableHeight;
            if (!canScrollUp && !canScrollDown)
            {
                var targetParent = _parentScrollViewer;
                if (targetParent != null)
                {
                    double targetOffset = targetParent.VerticalOffset - ((e.Delta / 120.0) * 48.0);
                    targetParent.ScrollToVerticalOffset(Math.Max(0, Math.Min(targetParent.ScrollableHeight, targetOffset)));
                    e.Handled = true;
                }
            }
        }
    }

    // --- TODAY'S TASKS & HABITS MANAGEMENT (Hanko SealCheck & Numbered List) ---
    private void TxtNewTodo_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (TxtNewTodoWatermark != null)
        {
            TxtNewTodoWatermark.Visibility = string.IsNullOrEmpty(TxtNewTodo.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private void TxtNewTodo_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            bool igniteFlow = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            AddTodoFromInput(igniteFlow);
        }
    }

    private void TodoTimeframe_Checked(object sender, RoutedEventArgs e)
    {
        if (RadioTodoTomorrow == null) return;
        _showingTomorrowTodos = RadioTodoTomorrow.IsChecked == true;
        RenderTodosAndHabits();
    }

    private void BtnAddTodo_Click(object sender, RoutedEventArgs e)
    {
        AddTodoFromInput(false);
    }

    private void AddTodoFromInput(bool igniteFlow)
    {
        if (_storage == null || _engine == null) return;

        if (HabitsTodosCoordinator.AddTask(_storage, _engine, TxtNewTodo.Text, igniteFlow, _showingTomorrowTodos))
            TxtNewTodo.Clear();
    }

    private void TxtNewHabit_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (TxtNewHabitWatermark != null)
        {
            TxtNewHabitWatermark.Visibility = string.IsNullOrEmpty(TxtNewHabit.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private void TxtNewHabit_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddHabitFromInput();
        }
    }

    private void BtnAddHabit_Click(object sender, RoutedEventArgs e)
    {
        AddHabitFromInput();
    }

    private void AddHabitFromInput()
    {
        if (_storage == null) return;
        string text = HabitsTodosCoordinator.SanitizeTitle(TxtNewHabit.Text);
        if (string.IsNullOrWhiteSpace(text)) return;
        _storage.AddRecurringTemplate(text);
        TxtNewHabit.Text = string.Empty;

    }

    private void RenderTodosAndHabits()
    {
        if (_storage == null) return;
        string targetKey = _showingTomorrowTodos
            ? StorageService.GetTomorrowStudyDateKey()
            : StorageService.GetStudyDateKey();
        if (_showingTomorrowTodos)
        {
            TxtTodoCategory.Text = "NIGHTLY PRE-PLAN";
            TxtTodoCategory.Foreground = BrushOchre;
            TxtTodoTitle.Text = "Tomorrow's Battle Roll";
            TxtTodoSubtitle.Text = "Pre-planned tonight · activates at 4:00 AM";
            if (TxtNewTodoWatermark != null)
                TxtNewTodoWatermark.Text = "What's on deck for tomorrow?";
            TxtDashNoTodos.Text = "No tasks pre-planned for tomorrow yet. Add your priorities above!";
        }
        else
        {
            TxtTodoCategory.Text = "TODAY'S FOCUS";
            TxtTodoCategory.Foreground = BrushSeal;
            TxtTodoTitle.Text = "Tasks for the day";
            TxtTodoSubtitle.Text = "Planned for today · mirrored on the floating timer";
            if (TxtNewTodoWatermark != null)
                TxtNewTodoWatermark.Text = "What deserves your attention?";
            TxtDashNoTodos.Text = "No tasks planned yet for today. Add one above and press Enter.";
        }
        // 1. Render Tasks (Today or Tomorrow)
        var todos = _showingTomorrowTodos
            ? _storage.GetTomorrowTodos()
            : _storage.GetTodayTodos();
        if (_showingTomorrowTodos)
        {
            RunTodoDone.Text = todos.Count.ToString();
            RunTodoSlash.Text = "";
            RunTodoTotal.Text = " queued";
            TodoDotsPanel.Visibility = Visibility.Collapsed;
        }
        else
        {
            int completedCount = todos.Count(t => t.IsCompleted);
            RunTodoDone.Text = completedCount.ToString();
            RunTodoSlash.Text = "/";
            RunTodoTotal.Text = todos.Count.ToString();
            TodoDotsPanel.Visibility = Visibility.Visible;
            TodoDotsPanel.Children.Clear();
            int maxDots = Math.Min(todos.Count, 18);
            for (int i = 0; i < maxDots; i++)
            {
                TodoDotsPanel.Children.Add(new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = todos[i].IsCompleted ? BrushSeal : BrushRule,
                    Margin = new Thickness(3, 0, 0, 0)
                });
            }
        }
        DashTodoListPanel.Children.Clear();
        if (todos.Count == 0)
        {
            TxtDashNoTodos.Visibility = Visibility.Visible;
        }
        else
        {
            TxtDashNoTodos.Visibility = Visibility.Collapsed;
            for (int i = 0; i < todos.Count; i++)
            {
                var todo = todos[i];
                int currentIndex = i;
                var row = CreateDashTodoRow(todo, currentIndex, todos.Count, targetKey);
                DashTodoListPanel.Children.Add(row);
            }
        }
        // 2. Render Habit Templates
        var templates = _storage.GetRecurringTemplates();
        DashHabitListPanel.Children.Clear();
        if (templates.Count == 0)
        {
            TxtDashNoHabits.Visibility = Visibility.Visible;
        }
        else
        {
            TxtDashNoHabits.Visibility = Visibility.Collapsed;
            foreach (var template in templates)
            {
                var row = CreateDashHabitRow(template);
                DashHabitListPanel.Children.Add(row);
            }
        }
    }

    private static Border CreateHankoSealCheck(bool isChecked, double size, Geometry geomCheck)
    {
        var chk = new Border
        {
            Width = size,
            Height = size,
            Margin = new Thickness(0, 0, 12, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (isChecked)
        {
            chk.Background = BrushSeal;
            chk.BorderBrush = BrushSealCheckedInner;
            chk.BorderThickness = new Thickness(1.2);
            chk.CornerRadius = new CornerRadius(size * 0.36);
            chk.RenderTransformOrigin = new Point(0.5, 0.5);
            chk.RenderTransform = new RotateTransform(-8);
            chk.Child = new Viewbox
            {
                Width = size * 0.56,
                Height = size * 0.56,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Path
                {
                    Data = geomCheck,
                    Stroke = BrushPaper,
                    StrokeThickness = 3.0,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                }
            };
        }
        else
        {
            chk.Background = Brushes.Transparent;
            chk.BorderBrush = BrushSealUncheckedBorder;
            chk.BorderThickness = new Thickness(1.5);
            chk.CornerRadius = new CornerRadius(size / 2.0);
            chk.MouseEnter += (s, e) => chk.BorderBrush = BrushInk;
            chk.MouseLeave += (s, e) => chk.BorderBrush = BrushSealUncheckedBorder;
        }
        return chk;
    }

    private Border CreateDashTodoRow(TodoItem todo, int index, int totalCount, string targetKey)
    {
        var fontMono = (FontFamily)Application.Current.FindResource("FontMono");
        var geomCheck = (Geometry)Application.Current.FindResource("GeomCheck");
        var geomUp = (Geometry)Application.Current.FindResource("GeomUp");
        var geomDown = (Geometry)Application.Current.FindResource("GeomDown");
        var geomX = (Geometry)Application.Current.FindResource("GeomX");
        var row = new Border
        {
            Background = Brushes.Transparent,
            BorderBrush = BrushRuleSubtle,
            BorderThickness = new Thickness(0, 0, 0, index < totalCount - 1 ? 1 : 0),
            Padding = new Thickness(2, 10, 4, 10)
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) }); // 01, 02 Index
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Hanko SealCheck
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Text
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Habit Tag
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Hover Actions
        // Col 0: Two-Digit Monospace Index (01, 02...)
        var idxText = new TextBlock
        {
            Text = (index + 1).ToString("D2"),
            FontFamily = fontMono,
            FontSize = 10.5,
            Foreground = BrushInk3,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(idxText, 0);
        grid.Children.Add(idxText);
        // Col 1: Hanko SealCheck
        var chk = CreateHankoSealCheck(todo.IsCompleted, 20.0, geomCheck);
        chk.MouseLeftButtonUp += (s, e) =>
        {
            if (_storage == null) return;
            e.Handled = true;
            HabitsTodosCoordinator.ToggleTodo(_storage, todo.Id);
        };
        Grid.SetColumn(chk, 1);
        grid.Children.Add(chk);
        // Col 2: Task Text (Single-click to complete, Double-click to edit inline)
        var txt = new TextBlock
        {
            Text = todo.Text,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Cursor = Cursors.Hand,
            ToolTip = "Click to complete • Double-click to edit"
        };
        if (todo.IsCompleted)
        {
            txt.Foreground = BrushInk3;
            txt.TextDecorations = TextDecorations.Strikethrough;
        }
        else
        {
            txt.Foreground = BrushInk;
            txt.TextDecorations = null;
        }
        DispatcherTimer? singleClickTimer = null;
        bool suppressSingleClick = false;
        txt.MouseLeftButtonDown += (s, e) =>
        {
            if (e.ClickCount == 2)
            {
                e.Handled = true;
                suppressSingleClick = true;
                singleClickTimer?.Stop();
                singleClickTimer = null;
                BeginDashInlineTodoEdit(grid, txt, todo);
            }
            else if (e.ClickCount == 1)
            {
                suppressSingleClick = false;
            }
        };
        txt.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;
            if (suppressSingleClick || _isEditingRow)
            {
                suppressSingleClick = false;
                return;
            }
            if (singleClickTimer != null) return;
            singleClickTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(180)
            };
            singleClickTimer.Tick += (ts, te) =>
            {
                singleClickTimer?.Stop();
                singleClickTimer = null;
                if (suppressSingleClick || _isEditingRow || _storage == null) return;
                HabitsTodosCoordinator.ToggleTodo(_storage, todo.Id);
            };
            singleClickTimer.Start();
        };
        Grid.SetColumn(txt, 2);
        grid.Children.Add(txt);
        // Col 3: Moss HABIT Badge
        if (!string.IsNullOrEmpty(todo.RecurringTemplateId))
        {
            var badge = new Border
            {
                Background = BrushMossSoft,
                BorderBrush = BrushMossBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Recurring daily habit"
            };
            badge.Child = new TextBlock
            {
                Text = "HABIT",
                FontFamily = fontMono,
                FontSize = 9.5,
                FontWeight = FontWeights.Medium,
                Foreground = BrushMoss
            };
            Grid.SetColumn(badge, 3);
            grid.Children.Add(badge);
        }
        // Col 4: Hover Action Buttons (Target-Pin, Up, Down, Delete)
        var actionsPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.0,
            Margin = new Thickness(4, 0, 0, 0)
        };
        if (!todo.IsCompleted && index > 0)
        {
            var btnPin = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Margin = new Thickness(2, 0, 0, 0),
                ToolTip = _showingTomorrowTodos ? "Pin as #1 priority" : "Pin as #1 target task (Shift+Click to also start Flow)",
                Child = new TextBlock
                {
                    Text = "🎯",
                    FontSize = 11,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            btnPin.MouseEnter += (s, e) => btnPin.Background = BrushPaper3;
            btnPin.MouseLeave += (s, e) => btnPin.Background = Brushes.Transparent;
            btnPin.MouseLeftButtonUp += (s, e) =>
            {
                if (_storage == null) return;
                e.Handled = true;
                bool startFlowToo = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
                if (_engine != null)
                    HabitsTodosCoordinator.PinTask(_storage, _engine, todo.Id, targetKey, startFlowToo && !_showingTomorrowTodos);
            };
            actionsPanel.Children.Add(btnPin);
        }
        if (index > 0)
        {
            var btnUp = CreateRowIconButton(geomUp, BrushInk3, BrushPaper3, BrushInk, "Move Up");
            btnUp.MouseLeftButtonUp += (s, e) =>
            {
                if (_storage == null) return;
                e.Handled = true;
                HabitsTodosCoordinator.MoveTask(_storage, todo.Id, -1, _showingTomorrowTodos);
            };
            actionsPanel.Children.Add(btnUp);
        }
        if (index < totalCount - 1)
        {
            var btnDown = CreateRowIconButton(geomDown, BrushInk3, BrushPaper3, BrushInk, "Move Down");
            btnDown.MouseLeftButtonUp += (s, e) =>
            {
                if (_storage == null) return;
                e.Handled = true;
                HabitsTodosCoordinator.MoveTask(_storage, todo.Id, 1, _showingTomorrowTodos);
            };
            actionsPanel.Children.Add(btnDown);
        }
        var btnDel = CreateRowIconButton(geomX, BrushInk3, BrushSealSoft, BrushSeal, "Delete Task");
        btnDel.MouseLeftButtonUp += (s, e) =>
        {
            if (_storage == null) return;
            e.Handled = true;
            _storage.DeleteTodo(todo.Id);
        };
        actionsPanel.Children.Add(btnDel);
        Grid.SetColumn(actionsPanel, 4);
        grid.Children.Add(actionsPanel);
        row.MouseEnter += (s, e) => actionsPanel.Opacity = 1.0;
        row.MouseLeave += (s, e) => actionsPanel.Opacity = 0.0;
        row.Child = grid;
        return row;
    }

    private static Border CreateRowIconButton(Geometry geom, Brush idleStroke, Brush hoverBg, Brush hoverStroke, string tooltip)
    {
        var path = new Path
        {
            Data = geom,
            Stroke = idleStroke,
            StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        };
        var bdr = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(5),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Margin = new Thickness(1, 0, 1, 0),
            ToolTip = tooltip,
            Child = new Viewbox
            {
                Width = 12,
                Height = 12,
                Child = path
            }
        };
        bdr.MouseEnter += (s, e) =>
        {
            bdr.Background = hoverBg;
            path.Stroke = hoverStroke;
        };
        bdr.MouseLeave += (s, e) =>
        {
            bdr.Background = Brushes.Transparent;
            path.Stroke = idleStroke;
        };
        return bdr;
    }

    private void BeginDashInlineTodoEdit(Grid grid, TextBlock txt, TodoItem todo)
    {
        if (_isEditingRow) return;
        _isEditingRow = true;
        txt.Visibility = Visibility.Collapsed;
        var editBox = new System.Windows.Controls.TextBox
        {
            Text = todo.Text,
            FontSize = 14,
            Foreground = BrushInk,
            Background = BrushPaper,
            CaretBrush = BrushSeal,
            BorderBrush = BrushInk,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 2, 6, 2),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        bool finished = false;
        void Commit(bool save)
        {
            if (finished) return;
            finished = true;
            _isEditingRow = false;
            if (save && _storage != null)
            {
                string updated = editBox.Text.Trim();
                if (!string.IsNullOrEmpty(updated) && updated != todo.Text)
                {
                    _storage.UpdateTodoText(todo.Id, updated);
                }
            }
            RequestRefresh();
        }
        editBox.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Commit(save: true);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Commit(save: false);
            }
        };
        editBox.LostKeyboardFocus += (s, e) => Commit(save: true);
        Grid.SetColumn(editBox, 2);
        grid.Children.Add(editBox);
        editBox.Focus();
        editBox.SelectAll();
    }

    private Border CreateDashHabitRow(RecurringTodoTemplate template)
    {
        var geomCheck = (Geometry)Application.Current.FindResource("GeomCheck");
        var geomX = (Geometry)Application.Current.FindResource("GeomX");
        var row = new Border
        {
            Background = BrushHabitRowBg,
            BorderBrush = BrushHabitRowBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(0, 0, 0, 7),
            Padding = new Thickness(12, 9, 10, 9)
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Active Hanko SealCheck
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Text
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Delete button
        // Col 0: Hanko SealCheck (Active Toggle)
        var chk = CreateHankoSealCheck(template.IsActive, 20.0, geomCheck);
        chk.ToolTip = template.IsActive ? "Habit Active (Click to Pause)" : "Habit Paused (Click to Activate)";
        chk.MouseLeftButtonUp += (s, e) =>
        {
            if (_storage == null) return;
            e.Handled = true;
            _storage.ToggleRecurringTemplate(template.Id);

        };
        Grid.SetColumn(chk, 0);
        grid.Children.Add(chk);
        // Col 1: Text (double-click to edit inline)
        var txt = new TextBlock
        {
            Text = template.Text,
            FontSize = 13.5,
            Foreground = template.IsActive ? BrushInk2 : BrushInk3,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Cursor = Cursors.Hand,
            ToolTip = "Double-click to edit habit"
        };
        txt.MouseLeftButtonDown += (s, e) =>
        {
            if (e.ClickCount == 2)
            {
                e.Handled = true;
                BeginDashInlineHabitEdit(grid, txt, template);
            }
        };
        Grid.SetColumn(txt, 1);
        grid.Children.Add(txt);
        // Col 2: Hover Delete Button
        var btnDel = CreateRowIconButton(geomX, BrushInk3, BrushSealSoft, BrushSeal, "Delete Habit Template");
        btnDel.Opacity = 0.0;
        btnDel.MouseLeftButtonUp += (s, e) =>
        {
            if (_storage == null) return;
            e.Handled = true;
            _storage.DeleteRecurringTemplate(template.Id);

        };
        Grid.SetColumn(btnDel, 2);
        grid.Children.Add(btnDel);
        row.MouseEnter += (s, e) => btnDel.Opacity = 1.0;
        row.MouseLeave += (s, e) => btnDel.Opacity = 0.0;
        row.Child = grid;
        return row;
    }

    private void BeginDashInlineHabitEdit(Grid grid, TextBlock txt, RecurringTodoTemplate template)
    {
        if (_isEditingRow) return;
        _isEditingRow = true;
        txt.Visibility = Visibility.Collapsed;
        var editBox = new System.Windows.Controls.TextBox
        {
            Text = template.Text,
            FontSize = 13.5,
            Foreground = BrushInk,
            Background = BrushPaper,
            CaretBrush = BrushSeal,
            BorderBrush = BrushInk,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 2, 6, 2),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        bool finished = false;
        void Commit(bool save)
        {
            if (finished) return;
            finished = true;
            _isEditingRow = false;
            if (save && _storage != null)
            {
                string updated = editBox.Text.Trim();
                if (!string.IsNullOrEmpty(updated) && updated != template.Text)
                {
                    _storage.UpdateRecurringTemplateText(template.Id, updated);
                }
            }
            RequestRefresh();
        }

        editBox.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Commit(save: true);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Commit(save: false);
            }
        };
        editBox.LostKeyboardFocus += (s, e) => Commit(save: true);
        Grid.SetColumn(editBox, 1);
        grid.Children.Add(editBox);
        editBox.Focus();
        editBox.SelectAll();
    }
}
