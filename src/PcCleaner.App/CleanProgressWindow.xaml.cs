using System.Windows;

namespace PcCleaner.App;

public partial class CleanProgressWindow : Window
{
    private bool _canClose;

    public CleanProgressWindow()
    {
        InitializeComponent();
    }

    public void UpdateProgress(CleanProgress p)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => UpdateProgress(p));
            return;
        }
        if (!IsLoaded && !_canClose) { /* allow early updates */ }

        double pct = p.TargetCount <= 0 ? 0 : (double)p.TargetIndex / p.TargetCount * 100;
        ProgressBar.IsIndeterminate = p.TargetCount <= 0 && !string.Equals(p.CurrentTarget, "Done", StringComparison.OrdinalIgnoreCase);
        if (p.TargetCount > 0) ProgressBar.Value = Math.Max(0, Math.Min(100, pct));
        MessageText.Text = string.IsNullOrWhiteSpace(p.Message) ? "Working..." : p.Message;
        DetailText.Text = p.TargetCount > 0
            ? $"Target {p.TargetIndex}/{p.TargetCount} | Files deleted: {p.FilesDeleted} | Freed: {CleanResult.FormatBytes(p.BytesFreed)}"
            : "";
    }

    public void Complete(CleanResult result)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => Complete(result)); return; }
        _canClose = true;
        TitleText.Text = "Clean complete";
        MessageText.Text = result.Summary;
        ProgressBar.IsIndeterminate = false;
        ProgressBar.Value = 100;
        DetailText.Text = result.Errors.Count > 0 ? $"Skipped {result.Errors.Count} item(s) (locked/in-use/permission)." : "All selected targets finished.";
        CloseBtn.IsEnabled = true;
        CloseBtn.Content = "Close";
    }

    public void ShowError(string message)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => ShowError(message)); return; }
        _canClose = true;
        TitleText.Text = "Cleanup failed";
        MessageText.Text = message;
        ProgressBar.IsIndeterminate = false;
        DetailText.Text = "";
        CloseBtn.IsEnabled = true;
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Allow closing anytime; cleaning continues in background if still running.
        base.OnClosing(e);
    }
}
