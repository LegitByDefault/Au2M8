using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Windows.Forms;

namespace Au2M8.Updater;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new UpdateForm());
    }
}

internal sealed class UpdateForm : Form
{
    private readonly Label status;
    private readonly Button install;
    private readonly CheckBox deleteUpdater;
    private bool busy;

    public UpdateForm()
    {
        Text = "Au2M8 Update";
        Width = 560;
        Height = 290;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        Controls.Add(new Label {
            Text = "Install Au2M8 update", Left = 22, Top = 18, Width = 500, Height = 32,
            Font = new Font("Segoe UI", 15, FontStyle.Bold)
        });
        Controls.Add(new Label {
            Text = "This updates the application package only. Your local AI model, runtime, recordings, chat memory, settings, and permission profiles are not replaced or deleted.",
            Left = 24, Top = 62, Width = 500, Height = 58, AutoSize = false,
            Font = new Font("Segoe UI", 9)
        });
        status = new Label {
            Text = "Ready. Close Au2M8 before continuing.", Left = 24, Top = 132,
            Width = 500, Height = 48, AutoSize = false, Font = new Font("Segoe UI", 9)
        };
        deleteUpdater = new CheckBox {
            Text = "Delete this updater after a successful installation",
            Left = 24, Top = 178, Width = 360, Height = 24, Checked = true,
            Font = new Font("Segoe UI", 9)
        };
        install = new Button { Text = "Review and install update", Left = 245, Top = 215, Width = 185, Height = 34 };
        var close = new Button { Text = "Close", Left = 440, Top = 215, Width = 84, Height = 34 };
        install.Click += async (_, _) => await InstallAsync();
        close.Click += (_, _) => Close();
        Controls.AddRange([status, deleteUpdater, install, close]);
        CancelButton = close;
    }

    private async Task InstallAsync()
    {
        if (busy) return;
        if (Process.GetProcessesByName("Au2M8").Length != 0)
        {
            status.Text = "Au2M8 is still running. Close it completely, then click Install again.";
            return;
        }

        busy = true;
        install.Enabled = false;
        string? certPath = null;
        string? msixPath = null;
        try
        {
            status.Text = "Checking the included update files…";
            using var certStream = OpenResource("Au2M8.cer");
            using var packageStream = OpenResource("Au2M8.msix");
            certPath = Path.Combine(Path.GetTempPath(), "Au2M8-" + Guid.NewGuid().ToString("N") + ".cer");
            msixPath = Path.Combine(Path.GetTempPath(), "Au2M8-" + Guid.NewGuid().ToString("N") + ".msix");
            await File.WriteAllBytesAsync(certPath, ReadAll(certStream));
            await File.WriteAllBytesAsync(msixPath, ReadAll(packageStream));

            using var cert = new X509Certificate2(certPath);
            var answer = MessageBox.Show(this,
                "This self-signed development certificate will be added to Windows Local Machine\\Trusted People before installing the app. Only approve a certificate included with an Au2M8 updater obtained from a source you trust.\n\n" +
                "Subject: " + cert.Subject + "\nThumbprint: " + cert.Thumbprint + "\n\nContinue?",
                "Review Au2M8 signing certificate", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes)
            {
                status.Text = "Cancelled. No changes were made.";
                return;
            }

            status.Text = "Trusting the reviewed certificate…";
            using (var store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine))
            {
                store.Open(OpenFlags.ReadWrite);
                var found = store.Certificates.Find(X509FindType.FindByThumbprint, cert.Thumbprint, false);
                if (found.Count == 0) store.Add(cert);
            }

            status.Text = "Installing Au2M8…";
            using var versionStream = OpenResource("Au2M8.version.txt");
            using var versionReader = new StreamReader(versionStream);
            var expectedVersion = versionReader.ReadToEnd().Trim();
            if (string.IsNullOrWhiteSpace(expectedVersion))
                throw new InvalidDataException("The updater does not contain the expected package version.");

            var safePath = msixPath.Replace("'", "''");
            var command = "$ErrorActionPreference='Stop'; try { Add-AppxPackage -Path '" + safePath +
                "' -ForceUpdateFromAnyVersion; $pkg = Get-AppxPackage -Name 'LegitByDefault.Au2M8'; " +
                "if (-not $pkg) { throw 'Windows does not report Au2M8 as installed.' }; " +
                "if ($pkg.Version.ToString() -ne '" + expectedVersion.Replace("'", "''") +
                "') { throw ('Installed version ' + $pkg.Version + ' does not match expected version " + expectedVersion + ".') }; " +
                "Write-Output ('Verified installed package version ' + $pkg.Version); exit 0 } " +
                "catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }";
            using var child = new Process();
            child.StartInfo = new ProcessStartInfo {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"),
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", command })
                child.StartInfo.ArgumentList.Add(arg);
            child.Start();
            var stdout = child.StandardOutput.ReadToEndAsync();
            var stderr = child.StandardError.ReadToEndAsync();
            await child.WaitForExitAsync();
            var detail = (await stdout) + Environment.NewLine + (await stderr);
            if (child.ExitCode != 0)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail)
                    ? "Windows package installation failed (exit code " + child.ExitCode + ")."
                    : detail.Trim());

            status.Text = "Update installed successfully. Your local data and AI assets were left untouched. Launch Au2M8 from Start.";
            bool removeUpdater = deleteUpdater.Checked;
            MessageBox.Show(this,
                status.Text + (removeUpdater
                    ? "\\n\\nThis updater will now close and remove its own EXE. The downloaded ZIP, if you kept one, is not deleted."
                    : "\\n\\nThe updater file will be kept."),
                "Au2M8 update complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            install.Enabled = false;
            if (removeUpdater) ScheduleSelfRemoval();
        }
        catch (Exception ex)
        {
            status.Text = "Update failed: " + ex.Message;
            MessageBox.Show(this, status.Text, "Au2M8 update failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            install.Enabled = true;
        }
        finally
        {
            busy = false;
            if (certPath is not null) try { File.Delete(certPath); } catch { }
            if (msixPath is not null) try { File.Delete(msixPath); } catch { }
        }
    }

    private void ScheduleSelfRemoval()
    {
        try
        {
            var updaterPath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(updaterPath) || !File.Exists(updaterPath)) return;
            var scriptPath = Path.Combine(Path.GetTempPath(), "Au2M8-cleanup-" + Guid.NewGuid().ToString("N") + ".cmd");
            var script = "@echo off\r\ntimeout /t 3 /nobreak >nul\r\ndel /f /q \"" + updaterPath + "\"\r\ndel /f /q \"%~f0\"\r\n";
            File.WriteAllText(scriptPath, script, System.Text.Encoding.ASCII);
            Process.Start(new ProcessStartInfo
            {
                FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
                Arguments = "/c \"" + scriptPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            Close();
        }
        catch
        {
            // A cleanup failure must never turn a successful application update into a failure.
            status.Text = "Update installed. You can delete Au2M8-Updater.exe manually if desired.";
        }
    }

    private static Stream OpenResource(string suffix)
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().SingleOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            ?? throw new FileNotFoundException("Missing updater resource: " + suffix);
        return asm.GetManifestResourceStream(name) ?? throw new FileNotFoundException("Cannot read updater resource: " + suffix);
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
