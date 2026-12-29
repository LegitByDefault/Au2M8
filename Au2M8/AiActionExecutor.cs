using System.IO;
using System.Diagnostics;
using Microsoft.Win32;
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
        EnsureGateOpen(cancellationToken);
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
        EnsureGateOpen(cancellationToken);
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
        EnsureGateOpen(cancellationToken);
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

    public static async Task ScrollMouseAsync(
        int wheelSteps,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.ControlMouse, null, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        if (wheelSteps is < -10 or > 10 || wheelSteps == 0)
            throw new ArgumentOutOfRangeException(nameof(wheelSteps), "Scroll steps must be between -10 and 10, excluding zero.");
        SendMouse(Native.MouseEventFWheel, unchecked((uint)(wheelSteps * 120)));
        Audit("ControlMouse", "Completed", $"Scrolled {wheelSteps} wheel step(s).");
    }

    public static async Task DragMouseAsync(
        int startX, int startY, int endX, int endY, string button = "Left",
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.ControlMouse, null, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        var (down, up) = button.ToUpperInvariant() switch
        {
            "LEFT" => (Native.MouseEventFLeftDown, Native.MouseEventFLeftUp),
            "RIGHT" => (Native.MouseEventFRightDown, Native.MouseEventFRightUp),
            "MIDDLE" => (Native.MouseEventFMiddleDown, Native.MouseEventFMiddleUp),
            _ => throw new ArgumentOutOfRangeException(nameof(button), "Use Left, Right, or Middle.")
        };
        if (!Native.SetCursorPos(startX, startY))
            throw new InvalidOperationException("Windows rejected the drag start position.");
        SendMouse(down);
        try
        {
            const int steps = 20;
            for (var i = 1; i <= steps; i++)
            {
                EnsureGateOpen(cancellationToken);
                var x = startX + (int)Math.Round((endX - startX) * (i / (double)steps));
                var y = startY + (int)Math.Round((endY - startY) * (i / (double)steps));
                if (!Native.SetCursorPos(x, y))
                    throw new InvalidOperationException("Windows rejected a drag movement.");
                await Task.Delay(12, cancellationToken);
            }
        }
        finally
        {
            SendMouse(up);
        }
        Audit("ControlMouse", "Completed", $"Dragged with {button} from ({startX},{startY}) to ({endX},{endY}).");
    }

    public static async Task TypeTextAsync(
        string text,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 100_000) throw new ArgumentOutOfRangeException(nameof(text), "Text is limited to 100,000 characters per action.");
        await AuthorizeAsync(AiPermissionAction.ControlKeyboard, null, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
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
        EnsureGateOpen(cancellationToken);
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

    public static async Task PressShortcutAsync(
        string shortcut,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        var (modifiers, key) = shortcut.ToUpperInvariant() switch
        {
            "CTRL+C" => (new ushort[] { 0x11 }, (ushort)0x43),
            "CTRL+V" => (new ushort[] { 0x11 }, (ushort)0x56),
            "CTRL+X" => (new ushort[] { 0x11 }, (ushort)0x58),
            "CTRL+S" => (new ushort[] { 0x11 }, (ushort)0x53),
            "CTRL+F" => (new ushort[] { 0x11 }, (ushort)0x46),
            "CTRL+A" => (new ushort[] { 0x11 }, (ushort)0x41),
            "CTRL+Z" => (new ushort[] { 0x11 }, (ushort)0x5A),
            "CTRL+Y" => (new ushort[] { 0x11 }, (ushort)0x59),
            "CTRL+SHIFT+S" => (new ushort[] { 0x11, 0x10 }, (ushort)0x53),
            "ALT+TAB" => (new ushort[] { 0x12 }, (ushort)0x09),
            "WIN+E" => (new ushort[] { 0x5B }, (ushort)0x45),
            _ => throw new ArgumentOutOfRangeException(nameof(shortcut), "Allowed shortcuts: Ctrl+C, Ctrl+V, Ctrl+X, Ctrl+S, Ctrl+F, Ctrl+A, Ctrl+Z, Ctrl+Y, Ctrl+Shift+S, Alt+Tab, Win+E.")
        };
        await AuthorizeAsync(AiPermissionAction.ControlKeyboard, null, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        var pressed = new List<ushort>();
        var keyDown = false;
        try
        {
            foreach (var modifier in modifiers)
            {
                EnsureGateOpen(cancellationToken);
                if (Native.SendInput(1, new[] { VirtualKeyInput(modifier, false) }, Marshal.SizeOf<Native.INPUT>()) != 1)
                    throw new InvalidOperationException("Windows rejected a keyboard shortcut modifier.");
                pressed.Add(modifier);
            }
            EnsureGateOpen(cancellationToken);
            if (Native.SendInput(1, new[] { VirtualKeyInput(key, false) }, Marshal.SizeOf<Native.INPUT>()) != 1)
                throw new InvalidOperationException("Windows rejected the keyboard shortcut key.");
            keyDown = true;
            if (Native.SendInput(1, new[] { VirtualKeyInput(key, true) }, Marshal.SizeOf<Native.INPUT>()) != 1)
                throw new InvalidOperationException("Windows rejected the keyboard shortcut key-release event.");
            keyDown = false;
        }
        finally
        {
            if (keyDown)
            {
                try { Native.SendInput(1, new[] { VirtualKeyInput(key, true) }, Marshal.SizeOf<Native.INPUT>()); }
                catch { /* Best-effort key release during cancellation or failure. */ }
            }
            foreach (var modifier in pressed.AsEnumerable().Reverse())
            {
                try { Native.SendInput(1, new[] { VirtualKeyInput(modifier, true) }, Marshal.SizeOf<Native.INPUT>()); }
                catch { /* Best-effort modifier release during cancellation or failure. */ }
            }
        }
        Audit("ControlKeyboard", "Completed", $"Pressed shortcut '{shortcut}'.");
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
        EnsureGateOpen(cancellationToken);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("The requested file does not exist.", path);
        if (info.Length > 4 * 1024 * 1024) throw new IOException("AI file reading is limited to 4 MB per action.");
        var value = await File.ReadAllTextAsync(path, cancellationToken);
        Audit("ReadFile", "Completed", $"Read file '{Path.GetFullPath(path)}'.");
        return value;
    }

    public static async Task<string> ListDirectoryAsync(
        string path,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.ReadFile, path, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        var fullPath = Path.GetFullPath(path);
        if (!Directory.Exists(fullPath)) throw new DirectoryNotFoundException("The requested folder does not exist.");
        var builder = new StringBuilder();
        builder.AppendLine($"Folder: {fullPath}");
        var count = 0;
        foreach (var entry in Directory.EnumerateFileSystemEntries(fullPath, "*", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (count >= 200)
            {
                builder.AppendLine("[Listing truncated at 200 entries.]");
                break;
            }
            FileAttributes attributes;
            try { attributes = File.GetAttributes(entry); }
            catch { continue; }
            if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
            var isDirectory = (attributes & FileAttributes.Directory) != 0;
            var size = isDirectory ? "" : $" ({new FileInfo(entry).Length:N0} bytes)";
            builder.AppendLine((isDirectory ? "[DIR] " : "[FILE] ") + Path.GetFileName(entry) + size);
            count++;
        }
        Audit("ListDirectory", "Completed", $"Listed '{fullPath}' ({count} entries).");
        return builder.ToString();
    }

    public static async Task CreateFileAsync(
        string path, string content,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (System.Text.Encoding.UTF8.GetByteCount(content) > 4 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(content), "AI file creation is limited to 4 MB per action.");
        await AuthorizeAsync(AiPermissionAction.CreateOrEditFile, path, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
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

    public static async Task EditFileAsync(
        string path, string content,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (System.Text.Encoding.UTF8.GetByteCount(content) > 4 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(content), "AI file editing is limited to 4 MB per action.");
        await AuthorizeAsync(AiPermissionAction.EditFile, path, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("The file to edit does not exist. Use file.create for a new file.", fullPath);
        var directory = Path.GetDirectoryName(fullPath)!;
        var tempPath = Path.Combine(directory, "." + Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        var backupPath = fullPath + ".au2m8.bak";
        if (File.Exists(backupPath))
            backupPath += "." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
        try
        {
            await File.WriteAllTextAsync(tempPath, content, new UTF8Encoding(false), cancellationToken);
            EnsureGateOpen(cancellationToken);
            File.Replace(tempPath, fullPath, backupPath, ignoreMetadataErrors: true);
            Audit("EditFile", "Completed", $"Edited '{fullPath}' and preserved the previous contents at '{backupPath}'.");
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }

    public static async Task CopyFileAsync(
        string sourcePath, string destinationPath,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.MoveOrCopyFile, sourcePath, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        await AuthorizeAsync(AiPermissionAction.MoveOrCopyFile, destinationPath, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        var source = Path.GetFullPath(sourcePath);
        var destination = Path.GetFullPath(destinationPath);
        if (!File.Exists(source)) throw new FileNotFoundException("The source file does not exist.", source);
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("The destination already exists. Copy will not overwrite it.");
        var parent = Path.GetDirectoryName(destination);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("The destination folder must already exist.");
        cancellationToken.ThrowIfCancellationRequested();
        File.Copy(source, destination, overwrite: false);
        Audit("CopyFile", "Completed", $"Copied '{source}' to '{destination}'.");
    }

    public static async Task MoveFileAsync(
        string sourcePath, string destinationPath,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.MoveOrCopyFile, sourcePath, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        await AuthorizeAsync(AiPermissionAction.MoveOrCopyFile, destinationPath, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        var source = Path.GetFullPath(sourcePath);
        var destination = Path.GetFullPath(destinationPath);
        if (!File.Exists(source)) throw new FileNotFoundException("The source file does not exist.", source);
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("The destination already exists. Move will not overwrite it.");
        var parent = Path.GetDirectoryName(destination);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("The destination folder must already exist.");
        cancellationToken.ThrowIfCancellationRequested();
        File.Move(source, destination);
        Audit("MoveFile", "Completed", $"Moved '{source}' to '{destination}'.");
    }

    public static async Task DeleteFileAsync(
        string path,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.DeleteFile, path, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("The target file does not exist. Directory deletion is not supported.", fullPath);
        cancellationToken.ThrowIfCancellationRequested();
        File.Delete(fullPath);
        Audit("DeleteFile", "Completed", $"Deleted file '{fullPath}'.");
    }

    public static async Task LaunchApplicationAsync(
        string executablePath,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.LaunchOrManageApplication, executablePath, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        if (!Path.IsPathFullyQualified(executablePath) ||
            executablePath.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(executablePath), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Provide a fully qualified local path to an .exe file; network paths and command strings are not accepted.", nameof(executablePath));
        var fullPath = Path.GetFullPath(executablePath);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("The application executable was not found.", fullPath);
        cancellationToken.ThrowIfCancellationRequested();
        var process = Process.Start(new ProcessStartInfo { FileName = fullPath, UseShellExecute = true });
        if (process is null) throw new InvalidOperationException("Windows did not start the requested application.");
        Audit("LaunchApplication", "Completed", $"Launched '{fullPath}' (PID {process.Id}).");
    }

    public static async Task<string> RunPowerShellScriptAsync(
        string scriptPath,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.RunScript, scriptPath, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        if (!Path.IsPathFullyQualified(scriptPath) ||
            !string.Equals(Path.GetExtension(scriptPath), ".ps1", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Provide a fully qualified path to a local .ps1 file.", nameof(scriptPath));
        var fullPath = Path.GetFullPath(scriptPath);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("The PowerShell script was not found.", fullPath);
        var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(powershell)) throw new FileNotFoundException("Windows PowerShell could not be found.", powershell);
        var start = new ProcessStartInfo
        {
            FileName = powershell,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(fullPath)!
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-ExecutionPolicy");
        start.ArgumentList.Add("Bypass");
        start.ArgumentList.Add("-File");
        start.ArgumentList.Add(fullPath);
        using var process = new Process { StartInfo = start };
        if (!process.Start()) throw new InvalidOperationException("Windows PowerShell did not start.");
        using var registration = cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        });
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var output = await outputTask;
        var error = await errorTask;
        var combined = (output + Environment.NewLine + error).Trim();
        if (combined.Length > 12000) combined = combined[..12000] + Environment.NewLine + "[Output truncated]";
        Audit("RunScript", process.ExitCode == 0 ? "Completed" : "Failed",
            $"Ran '{fullPath}' with exit code {process.ExitCode}.");
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"PowerShell script failed with exit code {process.ExitCode}. {combined}");
        return string.IsNullOrWhiteSpace(combined) ? "Script completed without console output." : combined;
    }

    public static async Task SetWindowsThemeAsync(
        string mode,
        Func<AiPermissionDecision, Task<bool>>? approve = null,
        CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(AiPermissionAction.ChangeSystemSettings, null, approve, cancellationToken);
        EnsureGateOpen(cancellationToken);
        var value = mode.ToLowerInvariant() switch
        {
            "light" => 1,
            "dark" => 0,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), "Theme mode must be light or dark.")
        };
        cancellationToken.ThrowIfCancellationRequested();
        const string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        using (var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true)
            ?? throw new InvalidOperationException("Windows could not open the current-user theme settings."))
        {
            key.SetValue("AppsUseLightTheme", value, RegistryValueKind.DWord);
            key.SetValue("SystemUsesLightTheme", value, RegistryValueKind.DWord);
            key.Flush();
        }
        Native.SendMessageTimeout(new nint(0xFFFF), 0x001A, 0,
            "ImmersiveColorSet", 0x0002, 2000, out _);
        Audit("ChangeSystemTheme", "Completed", $"Changed the current-user Windows theme to {mode}.");
    }

    private static void EnsureGateOpen(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsLocked)
            throw new UnauthorizedAccessException("AI action access was revoked before the action could execute.");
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

    private static void SendMouse(uint flags, uint mouseData = 0)
    {
        var input = new Native.INPUT
        {
            type = Native.InputMouse,
            U = new Native.InputUnion { mi = new Native.MOUSEINPUT { dwFlags = flags, mouseData = mouseData } }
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
