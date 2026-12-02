using System;
using System.Windows;
using System.Windows.Controls;
using Flowmodoro.Services;
using UserControl = System.Windows.Controls.UserControl;
using TextBox = System.Windows.Controls.TextBox;
using Button = System.Windows.Controls.Button;

namespace Flowmodoro.Views.Tabs;

public partial class TrimFocusPanel : UserControl
{
    private StorageService? _storage;
    private Action? _onTrimConfirmed;

    public Border ContainerBorder => PanelTrimFocus;
    public TextBox MinutesTextBox => TxtTrimMinutes;
    public TextBlock PreviewTextBlock => TxtTrimPreview;

    public TrimFocusPanel()
    {
        InitializeComponent();
    }

    public void Initialize(StorageService storage, Action? onTrimConfirmed = null)
    {
        _storage = storage;
        _onTrimConfirmed = onTrimConfirmed;
        UpdateTrimPreview();
    }

    public void Toggle()
    {
        PanelTrimFocus.Visibility = PanelTrimFocus.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;

        if (PanelTrimFocus.Visibility == Visibility.Visible)
        {
            UpdateTrimPreview();
        }
    }

    public void Open()
    {
        PanelTrimFocus.Visibility = Visibility.Visible;
        UpdateTrimPreview();
    }

    public void Close()
    {
        PanelTrimFocus.Visibility = Visibility.Collapsed;
    }

    private void BtnCloseTrimFocus_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void BtnTrimChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tagStr && int.TryParse(tagStr, out int mins))
        {
            TxtTrimMinutes.Text = mins.ToString();
        }
    }

    private void TxtTrimMinutes_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateTrimPreview();
    }

    public void UpdateTrimPreview()
    {
        if (TxtTrimPreview == null || TxtTrimMinutes == null || _storage == null) return;
        bool isValid = int.TryParse(TxtTrimMinutes.Text, out int m) && m > 0;
        if (BtnConfirmTrimFocus != null)
        {
            BtnConfirmTrimFocus.IsEnabled = isValid;
        }

        if (!isValid)
        {
            TxtTrimPreview.Text = "Enter positive minutes to deduct (e.g. 15).";
            return;
        }

        int mins = m;
        long currentFocusMs = _storage.GetTodayFocusMs();
        long newFocusMs = Math.Max(0, currentFocusMs - (long)mins * 60_000);
        string curStr = TimeSpan.FromMilliseconds(currentFocusMs).TotalHours >= 1
            ? $"{(int)TimeSpan.FromMilliseconds(currentFocusMs).TotalHours}h {TimeSpan.FromMilliseconds(currentFocusMs).Minutes}m"
            : $"{TimeSpan.FromMilliseconds(currentFocusMs).Minutes}m";
        string newStr = TimeSpan.FromMilliseconds(newFocusMs).TotalHours >= 1
            ? $"{(int)TimeSpan.FromMilliseconds(newFocusMs).TotalHours}h {TimeSpan.FromMilliseconds(newFocusMs).Minutes}m"
            : $"{TimeSpan.FromMilliseconds(newFocusMs).Minutes}m";
        TxtTrimPreview.Text = $"Preview: {curStr} \u2794 {newStr} (-{mins}m)";
    }

    private void BtnConfirmTrimFocus_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;
        if (int.TryParse(TxtTrimMinutes?.Text, out int m) && m > 0)
        {
            _storage.TrimTodayFocus((long)m * 60_000);
            Close();
            _onTrimConfirmed?.Invoke();
        }
        else
        {
            UpdateTrimPreview();
        }
    }
}
