using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Border = System.Windows.Controls.Border;
using Cursors = System.Windows.Input.Cursors;
using Brushes = System.Windows.Media.Brushes;
using Panel = System.Windows.Controls.Panel;
using TextBox = System.Windows.Controls.TextBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Application = System.Windows.Application;
using FontFamily = System.Windows.Media.FontFamily;
using Orientation = System.Windows.Controls.Orientation;
using Button = System.Windows.Controls.Button;
using Flowmodoro.Models;
using Flowmodoro.Services;

namespace Flowmodoro.Views;

public partial class HudTasksDrawer : System.Windows.Controls.UserControl
{
    private StorageService _storage = null!;
    private TimerEngine _engine = null!;
    private bool _connected;
    private bool _isInlineTodoEditing;
    private bool _todoRefreshQueued;
    private bool? _lastDrawerOpenState;
    private Border? _draggedItem;
    private double _dragStartY;
    private int _dragOldIndex = -1;
    internal bool IsDragging { get; private set; }
    internal bool IsEditingText { get; private set; }
    internal string CountLabel { get; private set; } = "0/0";
    internal string? TopTaskTitle { get; private set; }
    internal event Action? TasksRendered;
    internal event Action? InteractionEnded;
    internal event Action? AnimatedCollapse;
    public HudTasksDrawer()
    {
        InitializeComponent();
        TodoListPanel.PreviewMouseMove += TodoListPanel_PreviewMouseMove;
        TodoListPanel.PreviewMouseLeftButtonUp += TodoListPanel_PreviewMouseUp;
        TodoListPanel.LostMouseCapture += TodoListPanel_LostMouseCapture;
    }

    internal void Connect(StorageService storage, TimerEngine engine)
    {
        _storage = storage;
        _engine = engine;
        _connected = true;
        storage.TodosChanged += RequestRefresh;
        storage.ScheduledTestsChanged += RequestRefresh;
        engine.StudyDayChanged += RequestRefresh;
        RefreshTodoList();
    }

    internal void Disconnect()
    {
        if (!_connected) return;
        _connected = false;
        _storage.TodosChanged -= RequestRefresh;
        _storage.ScheduledTestsChanged -= RequestRefresh;
        _engine.StudyDayChanged -= RequestRefresh;
    }


    private static readonly SolidColorBrush BrushPaper = CreateFrozenBrush("#F4EEE3");
    private static readonly SolidColorBrush BrushPaperDim = CreateFrozenBrush("#8AF4EEE3");
    private static readonly SolidColorBrush BrushTaskText = CreateFrozenBrush("#D9F4EEE3");
    private static readonly SolidColorBrush BrushSeal = CreateFrozenBrush("#D2482A");
    private static readonly SolidColorBrush BrushSealLight = CreateFrozenBrush("#FF9B80");
    private static readonly SolidColorBrush BrushOchreLight = CreateFrozenBrush("#F0C66A");
    private static readonly SolidColorBrush BrushTodoRowIdleBg = Brushes.Transparent;
    private static readonly SolidColorBrush BrushTodoRowTopBg = CreateFrozenBrush("#0AFFFFFF");
    private static readonly SolidColorBrush BrushTodoRowHoverBg = CreateFrozenBrush("#14FFFFFF");
    private static readonly SolidColorBrush BrushTodoRowDragBg = CreateFrozenBrush("#24FFFFFF");
    private static readonly SolidColorBrush BrushSealUncheckedBorder = CreateFrozenBrush("#40FFFFFF");
    private static readonly SolidColorBrush BrushSealHoverBorder = CreateFrozenBrush("#99FFFFFF");
    private static readonly SolidColorBrush BrushSealCheckedInnerBorder = CreateFrozenBrush("#40FFFFFF");
    private static readonly SolidColorBrush BrushGripIdle = CreateFrozenBrush("#40F4EEE3");
    private static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    internal void RequestRefresh()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.InvokeAsync(RequestRefresh);
            return;
        }
        if (_todoRefreshQueued) return;
        _todoRefreshQueued = true;
        Dispatcher.InvokeAsync(() =>
        {
            _todoRefreshQueued = false;
            if (_connected && !_isInlineTodoEditing && !IsDragging)
                RefreshTodoList();
        }, DispatcherPriority.DataBind);
    }

    private void FocusQuickAdd(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        TxtHudQuickAdd.Focus();
    }

    private void TxtHudQuickAdd_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        IsEditingText = true;
    }

    private void TxtHudQuickAdd_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        IsEditingText = false;
        InteractionEnded?.Invoke();
    }

    private void TxtHudQuickAdd_TextChanged(object sender, TextChangedEventArgs e)
    {
        TxtHudQuickAddPlaceholder.Visibility = string.IsNullOrEmpty(TxtHudQuickAdd.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void TxtHudQuickAdd_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            bool pinAndIgniteFlow = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (HabitsTodosCoordinator.AddTask(_storage, _engine, TxtHudQuickAdd.Text, pinAndIgniteFlow))
                TxtHudQuickAdd.Clear();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            TxtHudQuickAdd.Text = string.Empty;
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void TodoScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (TodoScrollViewer != null)
        {
            double step = (e.Delta / 120.0) * 36.0;
            double target = TodoScrollViewer.VerticalOffset - step;
            TodoScrollViewer.ScrollToVerticalOffset(Math.Max(0, Math.Min(TodoScrollViewer.ScrollableHeight, target)));
            e.Handled = true;
        }
    }

    internal void SetOpen(bool open, bool animate = true)
    {
        bool stateChanged = _lastDrawerOpenState != open;
        _lastDrawerOpenState = open;
        if (open)
        {
            Visibility = Visibility.Visible;
            if (animate && stateChanged && this.IsLoaded)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
                {
                    From = 0.0,
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(150),
                    EasingFunction = ease
                });
                TodoDrawerTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
                {
                    From = -6.0,
                    To = 0.0,
                    Duration = TimeSpan.FromMilliseconds(160),
                    EasingFunction = ease
                });
            }
            else
            {
                BeginAnimation(UIElement.OpacityProperty, null);
                TodoDrawerTranslate.BeginAnimation(TranslateTransform.YProperty, null);
                Opacity = 1.0;
                TodoDrawerTranslate.Y = 0.0;
            }
        }
        else
        {
            BeginAnimation(UIElement.OpacityProperty, null);
            TodoDrawerTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            Visibility = Visibility.Collapsed;
            Opacity = 0.0;
            TodoDrawerTranslate.Y = 0.0;
            if (animate && stateChanged && this.IsLoaded)
            {
                AnimatedCollapse?.Invoke();
            }
        }
    }

    private void RefreshTodoList()
    {
        var todos = _storage.GetTodayTodos();
        int completedCount = todos.Count(t => t.IsCompleted);
        var topUncompleted = todos.FirstOrDefault(t => !t.IsCompleted);
        TopTaskTitle = topUncompleted?.Text;
        CountLabel = $"{completedCount}/{todos.Count}";
        TodoListPanel.Children.Clear();
        var upcomingTest = _storage.GetScheduledTests().FirstOrDefault(t =>
            (t.State == TestState.Scheduled || t.State == TestState.PreFlight || t.State == TestState.Active) &&
            t.ScheduledTime.Date == DateTime.Today);
        if (upcomingTest != null)
        {
            var bossCard = CreatePinnedBossTestCard(upcomingTest);
            TodoListPanel.Children.Add(bossCard);
        }
        if (todos.Count == 0 && upcomingTest == null)
        {
            TxtNoTodos.Visibility = Visibility.Visible;
        }
        else
        {
            TxtNoTodos.Visibility = Visibility.Collapsed;
            foreach (var todo in todos)
            {
                bool isFirstUncompleted = topUncompleted != null && todo.Id == topUncompleted.Id;
                var row = CreateTodoRow(todo, isFirstUncompleted);
                TodoListPanel.Children.Add(row);
            }
        }
        TasksRendered?.Invoke();
    }

    private Border CreateTodoRow(TodoItem todo, bool isFirstUncompleted)
    {
        var fontMono = (System.Windows.Media.FontFamily)Application.Current.FindResource("FontMono");
        var geomCheck = (Geometry)Application.Current.FindResource("GeomCheck");
        var geomTarget = (Geometry)Application.Current.FindResource("GeomTarget");
        var geomX = (Geometry)Application.Current.FindResource("GeomX");
        var defaultBg = isFirstUncompleted ? BrushTodoRowTopBg : BrushTodoRowIdleBg;
        var row = new Border
        {
            Tag = todo.Id,
            Background = defaultBg,
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(8, 7, 8, 7),
            RenderTransform = new TranslateTransform()
        };
        row.MouseLeftButtonDown += (s, e) => e.Handled = true;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Grip
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Hanko SealCheck
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Task Text
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // NOW badge / Target-Pin / Delete
        // Col 0: Drag Grip (Fades in on hover)
        var grip = new TextBlock
        {
            Text = "⋮⋮",
            FontSize = 12,
            Foreground = BrushGripIdle,
            Opacity = 0.0,
            Margin = new Thickness(0, 0, 7, 0),
            Cursor = Cursors.SizeNS,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Drag up/down to reorder"
        };
        grip.PreviewMouseLeftButtonDown += Row_DragGrip_MouseDown;
        Grid.SetColumn(grip, 0);
        grid.Children.Add(grip);
        // Col 1: Hanko SealCheck (19x19)
        var chk = new Border
        {
            Width = 19,
            Height = 19,
            Margin = new Thickness(0, 0, 10, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (todo.IsCompleted)
        {
            chk.Background = BrushSeal;
            chk.BorderBrush = BrushSealCheckedInnerBorder;
            chk.BorderThickness = new Thickness(1);
            chk.CornerRadius = new CornerRadius(6.5);
            chk.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            chk.RenderTransform = new RotateTransform(-8);
            var checkIcon = new Viewbox
            {
                Width = 11,
                Height = 11,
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
            chk.Child = checkIcon;
        }
        else
        {
            chk.Background = Brushes.Transparent;
            chk.BorderBrush = BrushSealUncheckedBorder;
            chk.BorderThickness = new Thickness(1.5);
            chk.CornerRadius = new CornerRadius(9.5);
            chk.MouseEnter += (s, e) => chk.BorderBrush = BrushSealHoverBorder;
            chk.MouseLeave += (s, e) => chk.BorderBrush = BrushSealUncheckedBorder;
        }
        chk.MouseLeftButtonDown += (s, e) => e.Handled = true;
        chk.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;
            HabitsTodosCoordinator.ToggleTodo(_storage, todo.Id);
        };
        Grid.SetColumn(chk, 1);
        grid.Children.Add(chk);
        // Col 2: Task Text (Single-click to toggle completion, Double-click to edit inline)
        var txt = new TextBlock
        {
            Text = todo.Text,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Cursor = Cursors.Hand,
            ToolTip = "Click to complete • Double-click to edit"
        };
        if (todo.IsCompleted)
        {
            txt.Foreground = BrushPaperDim;
            txt.TextDecorations = TextDecorations.Strikethrough;
        }
        else
        {
            txt.Foreground = BrushTaskText;
            txt.TextDecorations = null;
        }
        DispatcherTimer? singleClickTimer = null;
        bool suppressSingleClick = false;
        txt.MouseLeftButtonDown += (s, e) =>
        {
            e.Handled = true;
            if (e.ClickCount >= 2)
            {
                suppressSingleClick = true;
                singleClickTimer?.Stop();
                singleClickTimer = null;
                BeginInlineTodoEdit(grid, txt, todo);
            }
            else
            {
                suppressSingleClick = false;
            }
        };
        txt.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;
            if (suppressSingleClick || IsEditingText)
            {
                suppressSingleClick = false;
                return;
            }
            if (singleClickTimer != null) return;
            singleClickTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(220)
            };
            singleClickTimer.Tick += (ts, te) =>
            {
                singleClickTimer?.Stop();
                singleClickTimer = null;
                if (!IsEditingText)
                {
                    HabitsTodosCoordinator.ToggleTodo(_storage, todo.Id);
                }
            };
            singleClickTimer.Start();
        };
        Grid.SetColumn(txt, 2);
        grid.Children.Add(txt);
        // Col 3: Right container (NOW badge on #1 uncompleted task + hover Target-Pin button + hover Delete button)
        var rightStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0)
        };
        TextBlock? nowBadge = null;
        if (isFirstUncompleted)
        {
            nowBadge = new TextBlock
            {
                Text = "NOW",
                FontFamily = fontMono,
                FontSize = 9,
                FontWeight = FontWeights.Medium,
                Foreground = BrushSeal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            rightStack.Children.Add(nowBadge);
        }
        Border? btnTarget = null;
        if (!todo.IsCompleted)
        {
            btnTarget = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(5),
                Background = Brushes.Transparent,
                Opacity = 0.0,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0),
                ToolTip = isFirstUncompleted ? "Start Flow on #1 task" : "Pin as #1 & start Flow",
                Child = new Viewbox
                {
                    Width = 12,
                    Height = 12,
                    Child = new Path
                    {
                        Data = geomTarget,
                        Stroke = BrushOchreLight,
                        StrokeThickness = 1.9,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round
                    }
                }
            };
            btnTarget.MouseLeftButtonDown += (s, e) => e.Handled = true;
            btnTarget.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                HabitsTodosCoordinator.PinTask(_storage, _engine, todo.Id, todo.DateKey, startFocus: true);
            };
            rightStack.Children.Add(btnTarget);
        }
        var btnDel = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(5),
            Background = Brushes.Transparent,
            Opacity = 0.0,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Delete task",
            Child = new Viewbox
            {
                Width = 10,
                Height = 10,
                Child = new Path
                {
                    Data = geomX,
                    Stroke = BrushSealLight,
                    StrokeThickness = 2.0,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                }
            }
        };
        btnDel.MouseLeftButtonDown += (s, e) => e.Handled = true;
        btnDel.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;
            _storage.DeleteTodo(todo.Id);
        };
        rightStack.Children.Add(btnDel);
        Grid.SetColumn(rightStack, 3);
        grid.Children.Add(rightStack);
        row.MouseEnter += (s, e) =>
        {
            if (!IsDragging)
            {
                row.Background = BrushTodoRowHoverBg;
                grip.Opacity = 1.0;
                if (btnTarget != null) btnTarget.Opacity = 0.95;
                btnDel.Opacity = 0.85;
            }
        };
        row.MouseLeave += (s, e) =>
        {
            if (!IsDragging || _draggedItem != row)
            {
                row.Background = defaultBg;
                grip.Opacity = 0.0;
                if (btnTarget != null) btnTarget.Opacity = 0.0;
                btnDel.Opacity = 0.0;
            }
        };
        row.Child = grid;
        return row;
    }

    private void BeginInlineTodoEdit(Grid grid, TextBlock txt, TodoItem todo)
    {
        IsEditingText = true;
        _isInlineTodoEditing = true;
        txt.Visibility = Visibility.Collapsed;
        var editBox = new TextBox
        {
            Text = todo.Text,
            FontSize = 13,
            Foreground = BrushPaper,
            Background = BrushTodoRowHoverBg,
            CaretBrush = BrushSeal,
            BorderBrush = BrushSeal,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 1, 4, 1),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        bool finished = false;
        void Commit(bool save)
        {
            if (finished) return;
            finished = true;
            IsEditingText = false;
            _isInlineTodoEditing = false;
            if (save)
            {
                string updated = editBox.Text.Trim();
                if (!string.IsNullOrEmpty(updated) && updated != todo.Text)
                {
                    _storage.UpdateTodoText(todo.Id, updated);
                }
            }
            RequestRefresh();
            InteractionEnded?.Invoke();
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

    private void Row_DragGrip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        var grip = sender as DependencyObject;
        Border? row = null;
        while (grip != null && grip != TodoListPanel)
        {
            if (grip is Border b && b.Parent == TodoListPanel)
            {
                row = b;
                break;
            }
            grip = VisualTreeHelper.GetParent(grip);
        }
        if (row != null)
        {
            IsDragging = true;
            _draggedItem = row;
            _dragStartY = e.GetPosition(TodoListPanel).Y;
            _dragOldIndex = TodoListPanel.Children.IndexOf(row);
            Panel.SetZIndex(row, 100);
            row.Background = BrushTodoRowDragBg;
            _draggedItem.CaptureMouse();
            e.Handled = true;
        }
    }

    private int FirstTodoRowIndex() =>
        TodoListPanel.Children[0] is Border { Tag: string } ? 0 : 1;
    private void TodoListPanel_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!IsDragging || _draggedItem == null) return;
        double currentY = e.GetPosition(TodoListPanel).Y;
        double deltaY = currentY - _dragStartY;
        ((TranslateTransform)_draggedItem.RenderTransform).Y = deltaY;
        double rowHeight = (_draggedItem.ActualHeight > 0) ? _draggedItem.ActualHeight + 2.0 : 37.0;
        int targetIndex = Math.Clamp(_dragOldIndex + (int)Math.Round(deltaY / rowHeight), FirstTodoRowIndex(), TodoListPanel.Children.Count - 1);
        for (int i = 0; i < TodoListPanel.Children.Count; i++)
        {
            if (i == _dragOldIndex) continue;
            if (TodoListPanel.Children[i] is not Border { RenderTransform: TranslateTransform tt }) continue;
            double shift = 0;
            if (targetIndex > _dragOldIndex && i > _dragOldIndex && i <= targetIndex)
            {
                shift = -rowHeight;
            }
            else if (targetIndex < _dragOldIndex && i < _dragOldIndex && i >= targetIndex)
            {
                shift = rowHeight;
            }
            var anim = new DoubleAnimation
            {
                To = shift,
                Duration = TimeSpan.FromMilliseconds(100),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            tt.BeginAnimation(TranslateTransform.YProperty, anim);
        }
        e.Handled = true;
    }

    private void TodoListPanel_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!IsDragging || _draggedItem == null) return;
        CompleteTodoDrag(commitReorder: true, e);
        e.Handled = true;
    }

    private void TodoListPanel_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!IsDragging || _draggedItem == null) return;
        CompleteTodoDrag(commitReorder: false, e);
    }

    private void CompleteTodoDrag(bool commitReorder, MouseEventArgs? e)
    {
        if (_draggedItem == null)
        {
            IsDragging = false;
            return;
        }
        var dragged = _draggedItem;
        IsDragging = false;
        _draggedItem = null;
        if (dragged.IsMouseCaptured)
        {
            dragged.ReleaseMouseCapture();
        }
        int targetIndex = _dragOldIndex;
        if (commitReorder && e != null && TodoListPanel.Children.Count > 0)
        {
            double currentY = e.GetPosition(TodoListPanel).Y;
            double deltaY = currentY - _dragStartY;
            double rowHeight = (dragged.ActualHeight > 0) ? dragged.ActualHeight + 2.0 : 37.0;
            targetIndex = Math.Clamp(_dragOldIndex + (int)Math.Round(deltaY / rowHeight), FirstTodoRowIndex(), TodoListPanel.Children.Count - 1);
        }
        for (int i = 0; i < TodoListPanel.Children.Count; i++)
        {
            if (TodoListPanel.Children[i] is not Border { RenderTransform: TranslateTransform tt }) continue;
            tt.BeginAnimation(TranslateTransform.YProperty, null);
            tt.Y = 0;
        }
        Panel.SetZIndex(dragged, 0);
        if (commitReorder && dragged.Tag is string taskId)
            HabitsTodosCoordinator.MoveTask(_storage, taskId, targetIndex - _dragOldIndex);
        RequestRefresh();
        InteractionEnded?.Invoke();
    }

    private void InteractiveElement_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void QuickAddContainer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        TxtHudQuickAdd.Focus();
    }

    private Border CreatePinnedBossTestCard(ScheduledTestItem test)
    {
        var card = new Border
        {
            Background = CreateFrozenBrush("#24D2482A"),
            BorderBrush = CreateFrozenBrush("#99FF7A59"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 6)
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        string prefix = test.IsLockedIn ? "🔒 " : "⚔️ ";
        titleRow.Children.Add(new TextBlock
        {
            Text = prefix + test.Title,
            FontFamily = (FontFamily)FindResource("FontSans"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = BrushPaper,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 220
        });
        textStack.Children.Add(titleRow);
        string timeSubtitle = test.State == TestState.Active
            ? "EXAM IN PROGRESS"
            : (test.IsLockedIn
                ? $"🔒 LOCKED IN · {test.ScheduledTime:hh:mm tt}"
                : (test.ScheduledTime > DateTime.Now
                    ? $"Starts at {test.ScheduledTime:hh:mm tt} (in {(int)(test.ScheduledTime - DateTime.Now).TotalMinutes}m)"
                    : "Ready to launch"));
        textStack.Children.Add(new TextBlock
        {
            Text = timeSubtitle,
            FontFamily = (FontFamily)FindResource("FontMono"),
            FontSize = 9.5,
            Foreground = BrushSealLight,
            Margin = new Thickness(0, 2, 0, 0)
        });
        Grid.SetColumn(textStack, 0);
        grid.Children.Add(textStack);
        var btnLaunch = new Button
        {
            Content = test.State == TestState.Active ? "In Flow" : "Launch",
            Style = (Style)FindResource("HudButtonStyle"),
            Padding = new Thickness(8, 3, 8, 3),
            FontSize = 10,
            FontFamily = (FontFamily)FindResource("FontMono"),
            VerticalAlignment = VerticalAlignment.Center
        };
        btnLaunch.Click += (s, e) =>
        {
            test.State = TestState.Active;
            test.TestLaunched = true;
            _storage.Data.ActiveScheduledTestId = test.Id;
            _storage.UpdateScheduledTest(test);
            BrowserLauncher.LaunchFullscreenTest(test.TestUrl);
            _engine.StartFocus();
        };
        Grid.SetColumn(btnLaunch, 1);
        grid.Children.Add(btnLaunch);
        card.Child = grid;
        return card;
    }
}
