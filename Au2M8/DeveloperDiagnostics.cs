using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace Au2M8;

/// <summary>
/// Opt-in, local-only developer diagnostics. Never records user content.
/// </summary>
public static class DeveloperDiagnostics
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Au2M8", "Diagnostics");
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Au2M8", "DeveloperDiagnosticsEnabled.txt");
    private static readonly string LogPath = Path.Combine(Folder, "diagnostics.jsonl");
    private static readonly object Sync = new();

    public static bool Enabled
    {
        get
        {
            try { return File.Exists(SettingsPath) && File.ReadAllText(SettingsPath).Trim() == "true"; }
            catch { return false; }
        }
    }

    public static string DiagnosticsFolder => Folder;

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, enabled ? "true" : "false");
            return Enabled == enabled;
        }
        catch { return false; /* A settings failure must not affect application operation. */ }
    }

    public static bool WriteEvent(string category, string detail)
    {
        if (!Enabled) return false;
        return WriteRecord(category, null, detail);
    }

    public static void WriteException(string category, Exception exception)
    {
        if (!Enabled || exception is null) return;
        // Exception messages are deliberately omitted because they can contain user paths or input.
        _ = WriteRecord(category, exception, null);
    }

    private static bool WriteRecord(string category, Exception? exception, string? detail)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Folder);
                const long maxBytes = 2 * 1024 * 1024;
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > maxBytes)
                {
                    var previous = Path.Combine(Folder, "diagnostics.previous.jsonl");
                    if (File.Exists(previous)) File.Delete(previous);
                    File.Move(LogPath, previous);
                }

                var entry = new
                {
                    timestampUtc = DateTimeOffset.UtcNow,
                    appVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown",
                    category,
                    detail,
                    exceptionType = exception?.GetType().FullName,
                    hResult = exception?.HResult,
                    stackTrace = exception?.StackTrace,
                    innerExceptionType = exception?.InnerException?.GetType().FullName
                };
                var serializedEntry = JsonSerializer.Serialize(entry);
                File.AppendAllText(LogPath, serializedEntry + Environment.NewLine);
                // Verify the actual appended record, not merely that a non-empty file exists.
                // This makes the UI self-test report success only after read-back succeeds.
                return File.ReadLines(LogPath).LastOrDefault() == serializedEntry;
            }
        }
        catch { return false; /* Diagnostics are best-effort and never interfere with safety controls. */ }
    }
}
