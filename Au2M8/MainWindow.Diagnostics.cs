using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Au2M8;

public partial class MainWindow
{
    private void DeveloperDiagnostics_Toggled(object sender, RoutedEventArgs e)
    {
        if (DeveloperDiagnosticsCheck.IsChecked is bool enabled)
        {
            DeveloperDiagnostics.SetEnabled(enabled);
            StatusText.Text = enabled
                ? "Local developer diagnostics enabled. No user content is recorded or uploaded."
                : "Local developer diagnostics disabled. Existing logs remain until you delete them.";
        }
    }

    private void OpenDiagnosticsFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(DeveloperDiagnostics.DiagnosticsFolder);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = DeveloperDiagnostics.DiagnosticsFolder,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            DeveloperDiagnostics.WriteException("OpenDiagnosticsFolder", ex);
            StatusText.Text = "Could not open the diagnostics folder: " + ex.GetType().Name;
        }
    }
}
