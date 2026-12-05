using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace PcCleaner.App;

public partial class App : System.Windows.Application
{
    private Forms.NotifyIcon? _notifyIcon;
    private DispatcherTimer? _scheduleTimer;
    private AppSettings _settings = new();
    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "PcCleaner", "settings.json");

    public AppSettings Settings => _settings;
    public CleanerService Cleaner { get; } = new();
    public bool IsCleaning { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        _settings = AppSettings.Load(_settingsPath);
        ApplyTheme(_settings.Theme);

        SetupTray();

        _scheduleTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _scheduleTimer.Tick += (_, _) => CheckSchedule();
        _scheduleTimer.Start();

        var window = new MainWindow();
        MainWindow = window;

        bool autostart = e.Args.Any(a => string.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase));
        bool show = e.Args.Any(a => string.Equals(a, "--show", StringComparison.OrdinalIgnoreCase));

        // Normal open shows window. Autostart hides to tray (runs in background).
        if (autostart && !show)
        {
            window.Hide();
            if (_settings.RunOnStartup)
            {
                _ = RunCleanAsync(silent: true);
            }
        }
        else
        {
            window.Show();
            window.Activate();
        }
    }

    public void ApplyTheme(string theme)
    {
        var dicts = Resources.MergedDictionaries;
        dicts.Clear();
        var name = string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase) ? "Themes/Dark.xaml" : "Themes/Light.xaml";
        dicts.Add(new ResourceDictionary { Source = new Uri($"/PcCleaner.App;component/{name}", UriKind.Relative) });
        _settings.Theme = string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase) ? "Dark" : "Light";
    }

    private void SetupTray()
    {
        Icon? icon = null;
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (File.Exists(iconPath)) icon = new Icon(iconPath);
        }
        catch { }
        icon ??= SystemIcons.Application;

        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "PC Cleaner",
            Visible = true,
            Icon = icon
        };

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => ShowMainWindow());
        menu.Items.Add("Run clean now", null, async (_, _) => await RunCleanAsync(silent: true));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());
        _notifyIcon.ContextMenuStrip = menu;
        _notifyIcon.DoubleClick += (_, _) => ShowMainWindow();
    }

    public void ShowMainWindow()
    {
        if (MainWindow == null) return;
        if (!MainWindow.IsVisible) MainWindow.Show();
        if (MainWindow.WindowState == WindowState.Minimized) MainWindow.WindowState = WindowState.Normal;
        MainWindow.Activate();
    }

    private void CheckSchedule()
    {
        if (!_settings.ScheduleEnabled || IsCleaning) return;
        var now = DateTime.Now;

        if (string.Equals(_settings.ScheduleMode, "Interval", StringComparison.OrdinalIgnoreCase))
        {
            var interval = GetInterval();
            if (interval <= TimeSpan.Zero) return;
            if (!_settings.LastRunAt.HasValue || (now - _settings.LastRunAt.Value) >= interval)
            {
                _ = RunCleanAsync(silent: true);
            }
            return;
        }

        // Daily mode
        if (now.Hour == _settings.ScheduleHour && now.Minute == _settings.ScheduleMinute)
        {
            if (_settings.LastRunAt.HasValue && (now - _settings.LastRunAt.Value).TotalMinutes < 2) return;
            _ = RunCleanAsync(silent: true);
        }
    }

    private TimeSpan GetInterval()
    {
        int v = Math.Max(1, _settings.IntervalValue);
        return (_settings.IntervalUnit ?? "Hours").ToLowerInvariant() switch
        {
            "minutes" => TimeSpan.FromMinutes(v),
            "days" => TimeSpan.FromDays(v),
            _ => TimeSpan.FromHours(v)
        };
    }

    public async Task<CleanResult> RunCleanAsync(bool silent, IProgress<CleanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (IsCleaning) return new CleanResult { };
        IsCleaning = true;
        try
        {
            var result = await Task.Run(() => Cleaner.Clean(_settings, progress, cancellationToken), cancellationToken);
            _settings.LastRunAt = DateTime.Now;
            _settings.LastResultSummary = result.Summary;
            SaveSettings();

            if (MainWindow is MainWindow mw)
            {
                Dispatcher.Invoke(mw.RefreshStatus);
            }

            if (silent)
            {
                _notifyIcon?.ShowBalloonTip(3000, "PC Cleaner", result.Summary, Forms.ToolTipIcon.Info);
            }
            return result;
        }
        catch (OperationCanceledException)
        {
            var r = new CleanResult();
            r.Errors.Add("Canceled.");
            _settings.LastResultSummary = "Cleaning canceled.";
            SaveSettings();
            if (MainWindow is MainWindow mw) Dispatcher.Invoke(mw.RefreshStatus);
            return r;
        }
        finally
        {
            IsCleaning = false;
        }
    }

    public void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
            _settings.Save(_settingsPath);
        }
        catch { }
        ApplyStartupRegistration();
    }

    public void ApplyStartupRegistration()
    {
        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string valueName = "PcCleaner";
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(runKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(runKey);
            if (_settings.RunOnStartup)
            {
                var exe = Environment.ProcessPath ?? System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(exe))
                {
                    key.SetValue(valueName, $"\"{exe}\" --autostart");
                }
            }
            else
            {
                key.DeleteValue(valueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Best-effort; lack of permission should not crash the app.
        }
    }

    public void ExitApp()
    {
        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
        base.OnExit(e);
    }
}
