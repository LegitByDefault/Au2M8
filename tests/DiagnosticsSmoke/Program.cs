using System.Text.Json;
using Au2M8;

var previousSetting = DeveloperDiagnostics.Enabled;
try
{
    if (!DeveloperDiagnostics.SetEnabled(true) || !DeveloperDiagnostics.Enabled)
        throw new InvalidOperationException("Diagnostics opt-in setting did not persist as enabled.");

    const string category = "DiagnosticsRuntimeSmokeTest";
    const string detail = "Temporary CI test record; contains no user content.";
    if (!DeveloperDiagnostics.WriteEvent(category, detail))
        throw new InvalidOperationException("Diagnostics WriteEvent did not confirm a successful write.");

    var logPath = Path.Combine(DeveloperDiagnostics.DiagnosticsFolder, "diagnostics.jsonl");
    if (!File.Exists(logPath))
        throw new InvalidOperationException("Diagnostics log file was not created.");

    var lastLine = File.ReadLines(logPath).LastOrDefault();
    if (string.IsNullOrWhiteSpace(lastLine))
        throw new InvalidOperationException("Diagnostics log file is empty.");

    using (var record = JsonDocument.Parse(lastLine))
    {
        var root = record.RootElement;
        if (root.GetProperty("category").GetString() != category ||
            root.GetProperty("detail").GetString() != detail)
            throw new InvalidOperationException("Diagnostics read-back did not match the test record.");
    }

    if (!DeveloperDiagnostics.SetEnabled(false) || DeveloperDiagnostics.Enabled)
        throw new InvalidOperationException("Diagnostics opt-out setting did not persist as disabled.");
    if (DeveloperDiagnostics.WriteEvent("DiagnosticsDisabledSmokeTest", "This record must not be written."))
        throw new InvalidOperationException("Diagnostics accepted a write while disabled.");

    Console.WriteLine("Diagnostics runtime smoke test passed: opt-in persistence, append/read-back, and opt-out verified.");
}
finally
{
    if (!DeveloperDiagnostics.SetEnabled(previousSetting))
        throw new InvalidOperationException("Could not restore the previous diagnostics setting.");
}
