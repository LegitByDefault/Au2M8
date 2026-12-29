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
            var saved = DeveloperDiagnostics.SetEnabled(enabled);
            StatusText.Text = !saved
                ? "Could not save the diagnostics setting. Check local folder permissions."
                : enabled
                    ? "Local developer diagnostics enabled. No user content is recorded or uploaded."
                    : "Local developer diagnostics disabled. Existing logs remain until you delete them.";
        }
    }

    private void OpenDiagnosticsFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(DeveloperDiagnostics.DiagnosticsFolder);
            var start = new ProcessStartInfo { FileName = "explorer.exe", UseShellExecute = true };
            start.ArgumentList.Add(DeveloperDiagnostics.DiagnosticsFolder);
            Process.Start(start);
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

        var written = DeveloperDiagnostics.WriteEvent("DiagnosticsSelfTest",
            "User-triggered diagnostics write test. No chat, screen, recording, or file content included.");
        if (!written)
        {
            StatusText.Text = "Diagnostics test failed: Au2M8 could not write diagnostics.jsonl.";
            MessageBox.Show(this, "Au2M8 could not write the diagnostics test event. Check permissions for the local Au2M8 application-data folder.",
                "Diagnostics write failed", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        OpenDiagnosticsFolder_Click(sender, e);
        StatusText.Text = "Diagnostics test event successfully written to diagnostics.jsonl.";
    }

}
