using System.IO;
using System.Windows;
using Forms = System.Windows.Forms;

namespace PcCleaner.App;

public partial class AddCustomPathWindow : Window
{
    public string SelectedPath => (PathBox.Text ?? "").Trim().Trim('"');
    public string SelectedName => (NameBox.Text ?? "").Trim();

    public AddCustomPathWindow()
    {
        InitializeComponent();
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new Forms.FolderBrowserDialog
        {
            Description = "Select a folder to clean",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        if (dlg.ShowDialog() == Forms.DialogResult.OK)
        {
            PathBox.Text = dlg.SelectedPath;
            if (string.IsNullOrWhiteSpace(NameBox.Text))
                NameBox.Text = Path.GetFileName(dlg.SelectedPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SelectedPath))
        {
            System.Windows.MessageBox.Show(this, "Enter or browse to a folder path first.", "PC Cleaner", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
        Close();
    }
}
