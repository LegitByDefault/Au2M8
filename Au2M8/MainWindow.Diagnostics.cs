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
    private void TestDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (!DeveloperDiagnostics.Enabled)
        {
            StatusText.Text = "Enable technical error / crash logs first, then run the diagnostics test.";
            MessageBox.Show(this,
                "Turn on 'Enable technical error / crash logs' first. Then click this test again.",
                "Diagnostics are disabled", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DeveloperDiagnostics.WriteEvent("DiagnosticsSelfTest",
            "User-triggered diagnostics write test. No chat, screen, recording, or file content included.");
        OpenDiagnosticsFolder_Click(sender, e);
        StatusText.Text = "Diagnostics test event written locally. Check diagnostics.jsonl in the opened folder.";
    }

}
