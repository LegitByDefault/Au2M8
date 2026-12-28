using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Au2M8;

/// <summary>
/// Narrow execution boundary for AI-issued actions. Every method re-reads
/// the active profile through AiPermissionBroker immediately before acting.
/// All model-issued actions are routed through this class.
/// </summary>
public static class AiActionExecutor
{
    private static int _locked = 1;
    private static readonly string AuditPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Au2M8", "AiActionAudit.jsonl");
    private static readonly object AuditLock = new();

    public static bool IsLocked => Volatile.Read(ref _locked) != 0;

    /// <summary>Emergency stop: blocks all subsequent AI-originated actions immediately.</summary>
    public static void RevokeAll()
    {
        Interlocked.Exchange(ref _locked, 1);
        Audit("GLOBAL_REVOKE", "Denied", "AI action access was globally revoked.");
    }

    /// <summary>Unlocks the execution gate. Profile permissions still apply to every action.</summary>
    public static void EnableGateAfterUserAction()
    {
        Interlocked.Exchange(ref _locked, 0);
        Audit("GLOBAL_ENABLE", "Enabled", "The AI action gate was enabled by an explicit user action.");
    }

    public static async Task<ScreenTextResult> ReadScreenRegionAsync(
        int x, int y, int width, int height,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.ReadScreen, null, approve, cancellationToken);
        var result = await ScreenTextReader.ReadAccessibleTextAsync(x, y, width, height, cancellationToken);
        if (string.IsNullOrWhiteSpace(result.Text))
        {
            var ocr = await ScreenOcrReader.ReadScreenRegionAsync(x, y, width, height, cancellationToken);
            result = result with { Text = ocr.Text, CoverageNote = result.CoverageNote + " " + ocr.CoverageNote };
        }
        var elementCoordinates = result.Regions
            .Where(region => !string.IsNullOrWhiteSpace(region.Text) && !region.Bounds.IsEmpty)
            .Take(100)
            .Select(region =>
                $"[{region.ControlType}] {region.Name}: center=({region.Bounds.Left + region.Bounds.Width / 2:0},{region.Bounds.Top + region.Bounds.Height / 2:0}), bounds=({region.Bounds.Left:0},{region.Bounds.Top:0},{region.Bounds.Width:0},{region.Bounds.Height:0})");
        var coordinateText = string.Join(Environment.NewLine, elementCoordinates);
        if (!string.IsNullOrWhiteSpace(coordinateText))
            result = result with { Text = result.Text + Environment.NewLine + Environment.NewLine + "ACCESSIBLE ELEMENT COORDINATES (screen pixels):" + Environment.NewLine + coordinateText };
        Audit("ReadScreen", "Completed", $"Read selected region ({x},{y},{width},{height}).");
        return result;
    }

    public static async Task MoveMouseAsync(
        int x, int y,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.ControlMouse, null, approve, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!Native.SetCursorPos(x, y))
            throw new InvalidOperationException("Windows rejected the requested mouse movement.");
        Audit("ControlMouse", "Completed", $"Moved pointer to ({x},{y}).");
    }

    public static async Task ClickMouseAsync(
        string button = "Left",
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.ControlMouse, null, approve, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var (down, up) = button.ToUpperInvariant() switch
        {
            "LEFT" => (Native.MouseEventFLeftDown, Native.MouseEventFLeftUp),
            "RIGHT" => (Native.MouseEventFRightDown, Native.MouseEventFRightUp),
            "MIDDLE" => (Native.MouseEventFMiddleDown, Native.MouseEventFMiddleUp),
            _ => throw new ArgumentOutOfRangeException(nameof(button), "Use Left, Right, or Middle.")
        };
        SendMouse(down);
        try { cancellationToken.ThrowIfCancellationRequested(); }
        finally { SendMouse(up); }
        Audit("ControlMouse", "Completed", $"Performed {button} click.");
    }

    public static async Task TypeTextAsync(
        string text,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 100_000) throw new ArgumentOutOfRangeException(nameof(text), "Text is limited to 100,000 characters per action.");
        await AuthorizeAsync(AiPermissionAction.ControlKeyboard, null, approve, cancellationToken);
        for (var offset = 0; offset < text.Length; offset++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsLocked)
                throw new UnauthorizedAccessException("AI keyboard access was revoked during text input.");
            var codeUnit = text[offset];
            var inputs = new[]
            {
                UnicodeInput(codeUnit, false),
                UnicodeInput(codeUnit, true)
            };
            if (Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.INPUT>()) != inputs.Length)
                throw new InvalidOperationException("Windows rejected keyboard text input.");
        }
        Audit("ControlKeyboard", "Completed", $"Sent {text.Length} Unicode character(s).");
    }

    public static async Task PressKeyAsync(
        ushort virtualKey,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.ControlKeyboard, null, approve, cancellationToken);
        if (virtualKey == 0) throw new ArgumentOutOfRangeException(nameof(virtualKey));
        cancellationToken.ThrowIfCancellationRequested();
        var down = VirtualKeyInput(virtualKey, false);
        var up = VirtualKeyInput(virtualKey, true);
        if (Native.SendInput(1, new[] { down }, Marshal.SizeOf<Native.INPUT>()) != 1)
            throw new InvalidOperationException("Windows rejected the requested key press.");
        try { cancellationToken.ThrowIfCancellationRequested(); }
        finally
        {
            if (Native.SendInput(1, new[] { up }, Marshal.SizeOf<Native.INPUT>()) != 1)
                throw new InvalidOperationException("Windows rejected the key-release event.");
        }
        Audit("ControlKeyboard", "Completed", $"Pressed virtual key 0x{virtualKey:X2}.");
    }

    private static Native.INPUT VirtualKeyInput(ushort value, bool keyUp) => new()
    {
        type = Native.InputKeyboard,
        U = new Native.InputUnion
        {
            ki = new Native.KEYBDINPUT
            {
                wVk = value,
                dwFlags = keyUp ? Native.KeyEventFKeyUp : 0u
            }
        }
    };

    public static async Task<string> ReadFileAsync(
        string path,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.ReadFile, path, approve, cancellationToken);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("The requested file does not exist.", path);
        if (info.Length > 4 * 1024 * 1024) throw new IOException("AI file reading is limited to 4 MB per action.");
        var value = await File.ReadAllTextAsync(path, cancellationToken);
        Audit("ReadFile", "Completed", $"Read file '{Path.GetFullPath(path)}'.");
        return value;
    }

    public static async Task CreateFileAsync(
        string path, string content,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        await AuthorizeAsync(AiPermissionAction.CreateOrEditFile, path, approve, cancellationToken);
        var fullPath = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("The parent folder must already exist.");
        if (File.Exists(fullPath) || Directory.Exists(fullPath))
            throw new IOException("The target already exists. This action will not overwrite it.");
        await using var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        await writer.WriteAsync(content.AsMemory(), cancellationToken);
        Audit("CreateFile", "Completed", $"Created new file '{fullPath}'.");
    }

    private static async Task AuthorizeAsync(
        AiPermissionAction action, string? path,
        Func<AiPermissionDecision, Task<bool>>? approve,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsLocked)
        {
            Audit(action.ToString(), "Denied", "The global AI action gate is locked.");
            throw new UnauthorizedAccessException("AI action access is globally revoked. The user must explicitly re-enable it.");
        }

        var decision = AiPermissionBroker.Evaluate(action, path);
        if (decision.Outcome == AiPermissionOutcome.Denied)
        {
            Audit(action.ToString(), "Denied", decision.Reason);
            throw new UnauthorizedAccessException(decision.Reason);
        }
        if (decision.Outcome == AiPermissionOutcome.ApprovalRequired)
        {
            if (approve is null || !await approve(decision))
            {
                Audit(action.ToString(), "Denied", "Required user approval was not granted.");
                throw new UnauthorizedAccessException("The action requires explicit user approval.");
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        // Re-check after any approval dialog: profile changes/revocation while the
        // dialog was open must not leave a stale authorization in force.
        if (IsLocked) throw new UnauthorizedAccessException("AI action access was revoked while awaiting approval.");
        var refreshed = AiPermissionBroker.Evaluate(action, path);
        if (refreshed.Outcome == AiPermissionOutcome.Denied ||
            !string.Equals(refreshed.ProfileName, decision.ProfileName, StringComparison.OrdinalIgnoreCase) ||
            (refreshed.Outcome == AiPermissionOutcome.ApprovalRequired && decision.Outcome != AiPermissionOutcome.ApprovalRequired))
            throw new UnauthorizedAccessException("The active permission profile changed before execution. Review and approve the action again.");
    }

    private static Native.INPUT UnicodeInput(char value, bool keyUp) => new()
    {
        type = Native.InputKeyboard,
        U = new Native.InputUnion
        {
            ki = new Native.KEYBDINPUT
            {
                wVk = 0,
                wScan = value,
                dwFlags = 0x0004u | (keyUp ? Native.KeyEventFKeyUp : 0u)
            }
        }
    };

    private static void SendMouse(uint flags)
    {
        var input = new Native.INPUT
        {
            type = Native.InputMouse,
            U = new Native.InputUnion { mi = new Native.MOUSEINPUT { dwFlags = flags } }
        };
        if (Native.SendInput(1, new[] { input }, Marshal.SizeOf<Native.INPUT>()) != 1)
            throw new InvalidOperationException("Windows rejected the requested mouse input.");
    }

    private static void Audit(string action, string outcome, string detail)
    {
        try
        {
            var folder = Path.GetDirectoryName(AuditPath)!;
            Directory.CreateDirectory(folder);
            var line = System.Text.Json.JsonSerializer.Serialize(new
            {
                timestampUtc = DateTimeOffset.UtcNow,
                action,
                outcome,
                detail
            });
            lock (AuditLock) File.AppendAllText(AuditPath, line + Environment.NewLine);
        }
        catch { /* Audit failure never grants access. */ }
    }
}
