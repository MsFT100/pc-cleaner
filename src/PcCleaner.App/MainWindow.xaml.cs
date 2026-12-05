using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace PcCleaner.App;

public partial class MainWindow : Window
{
    private App AppInstance => (App)System.Windows.Application.Current;
    private readonly ObservableCollection<CleanTarget> _targets = new();
    private bool _loading;

    public MainWindow()
    {
        InitializeComponent();
        _loading = true;

        for (int h = 0; h < 24; h++) HourBox.Items.Add(h.ToString("00"));
        for (int m = 0; m < 60; m += 5) MinuteBox.Items.Add(m.ToString("00"));
        IntervalUnitBox.Items.Add("Minutes");
        IntervalUnitBox.Items.Add("Hours");
        IntervalUnitBox.Items.Add("Days");

        TargetsItems.ItemsSource = _targets;
        LoadSettingsToUi();
        RefreshStatus();

        _loading = false;
    }

    private void LoadSettingsToUi()
    {
        var s = AppInstance.Settings;

        _targets.Clear();
        foreach (var t in s.Targets.OrderBy(t => GroupOrder(t.Group)).ThenBy(t => t.Name))
            _targets.Add(t);

        RunOnStartupCheck.IsChecked = s.RunOnStartup;
        StartMinimizedCheck.IsChecked = s.StartMinimized;
        ScheduleEnabledCheck.IsChecked = s.ScheduleEnabled;
        HourBox.SelectedItem = s.ScheduleHour.ToString("00");
        MinuteBox.SelectedItem = (s.ScheduleMinute - (s.ScheduleMinute % 5)).ToString("00");
        if (HourBox.SelectedItem == null) HourBox.SelectedIndex = 12;
        if (MinuteBox.SelectedItem == null) MinuteBox.SelectedIndex = 0;

        DailyModeRadio.IsChecked = !string.Equals(s.ScheduleMode, "Interval", StringComparison.OrdinalIgnoreCase);
        IntervalModeRadio.IsChecked = string.Equals(s.ScheduleMode, "Interval", StringComparison.OrdinalIgnoreCase);
        IntervalValueBox.Text = Math.Max(1, s.IntervalValue).ToString();
        IntervalUnitBox.SelectedItem = s.IntervalUnit switch { "Minutes" => "Minutes", "Days" => "Days", _ => "Hours" };

        UpdateThemeIcon(s.Theme);
        UpdateScheduleUi();
    }

    private void UpdateThemeIcon(string theme)
    {
        ThemeIconText.Text = string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase) ? "?" : "?";
        ThemeToggleBtn.ToolTip = string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase) ? "Switch to light mode" : "Switch to dark mode";
    }

    private static int GroupOrder(string group) => group switch
    {
        "System" => 0,
        "Browsers" => 1,
        "Dev Caches" => 2,
        "Android" => 3,
        "Agent Caches" => 4,
        "Custom" => 9,
        _ => 5
    };

    private void SaveUiToSettings()
    {
        var s = AppInstance.Settings;
        s.Targets = _targets.ToList();
        s.RunOnStartup = RunOnStartupCheck.IsChecked == true;
        s.StartMinimized = StartMinimizedCheck.IsChecked == true;
        s.ScheduleEnabled = ScheduleEnabledCheck.IsChecked == true;
        s.ScheduleHour = int.TryParse(HourBox.SelectedItem?.ToString(), out var h) ? h : 12;
        s.ScheduleMinute = int.TryParse(MinuteBox.SelectedItem?.ToString(), out var m) ? m : 0;
        s.ScheduleMode = IntervalModeRadio.IsChecked == true ? "Interval" : "Daily";
        s.IntervalValue = int.TryParse(IntervalValueBox.Text, out var iv) ? Math.Max(1, iv) : 24;
        s.IntervalUnit = IntervalUnitBox.SelectedItem?.ToString() ?? "Hours";
        AppInstance.SaveSettings();
    }

    public void RefreshStatus()
    {
        var s = AppInstance.Settings;
        LastRunText.Text = s.LastRunAt.HasValue ? $"Last run: {s.LastRunAt.Value:g}" : "Last run: never";
        LastResultText.Text = string.IsNullOrWhiteSpace(s.LastResultSummary) ? "No runs yet." : s.LastResultSummary;
    }

    private async void RunNowBtn_Click(object sender, RoutedEventArgs e)
    {
        if (AppInstance.IsCleaning) return;
        SaveUiToSettings();

        RunNowBtn.IsEnabled = false;
        RunNowBtn.Content = "Cleaning...";

        CleanProgressWindow? progressWindow = null;
        if (IsVisible)
        {
            progressWindow = new CleanProgressWindow { Owner = this };
            progressWindow.Show();
        }

        var progress = new Progress<CleanProgress>(p => progressWindow?.UpdateProgress(p));

        try
        {
            var result = await AppInstance.RunCleanAsync(silent: true, progress: progress);
            progressWindow?.Complete(result);
            RefreshStatus();
        }
        catch (Exception ex)
        {
            progressWindow?.ShowError(ex.Message);
            if (progressWindow == null)
                System.Windows.MessageBox.Show(this, ex.Message, "PC Cleaner", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            RunNowBtn.Content = "Clean now";
            RunNowBtn.IsEnabled = true;
        }
    }

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        SaveUiToSettings();
        RefreshStatus();
        System.Windows.MessageBox.Show(this, "Settings saved.", "PC Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ThemeToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        var next = string.Equals(AppInstance.Settings.Theme, "Dark", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";
        AppInstance.ApplyTheme(next);
        AppInstance.Settings.Theme = next;
        AppInstance.SaveSettings();
        UpdateThemeIcon(next);
    }

    private void AddCustomPathWindowBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new AddCustomPathWindow { Owner = this };
        var result = dlg.ShowDialog();
        if (result != true) return;

        var path = dlg.SelectedPath;
        var name = dlg.SelectedName;
        if (string.IsNullOrWhiteSpace(name))
        {
            name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(name)) name = "Custom path";
        }

        if (_targets.Any(t => string.Equals(t.Path, path, StringComparison.OrdinalIgnoreCase)))
        {
            System.Windows.MessageBox.Show(this, "This path is already in the list.", "PC Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var target = new CleanTarget
        {
            Name = name,
            Path = path,
            Group = "Custom",
            IsEnabled = false, // not on by default
            IsCustom = true,
            Note = "custom"
        };
        _targets.Add(target);
        SaveUiToSettings();
        LoadSettingsToUi();
    }

    private void OpenDataBtn_Click(object sender, RoutedEventArgs e)
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PcCleaner");
        Directory.CreateDirectory(dir);
        try { Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true }); }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "PC Cleaner", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void ScheduleMode_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        UpdateScheduleUi();
    }

    private void UpdateScheduleUi()
    {
        bool interval = IntervalModeRadio.IsChecked == true;
        DailyPanel.Visibility = interval ? Visibility.Collapsed : Visibility.Visible;
        IntervalPanel.Visibility = interval ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        SaveUiToSettings();
        Hide();
    }
}
