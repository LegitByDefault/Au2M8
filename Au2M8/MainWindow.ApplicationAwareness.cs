using System.Text;

namespace Au2M8;

public partial class MainWindow
{
    /// <summary>
    /// Supplies a fresh, read-only description of the host application and the
    /// permissions currently configured by the user. This is context only:
    /// execution authorization remains in AiPermissionBroker/AiActionExecutor.
    /// </summary>
    private string BuildApplicationAwarenessPrompt()
    {
        var profile = AiPermissionBroker.GetActiveProfile();
        var builder = new StringBuilder();
        builder.AppendLine("=== LIVE AU2M8 APPLICATION ENVIRONMENT ===");
        builder.AppendLine("Identity: You are Au2M8's integrated local AI assistant, running inside the Au2M8 Windows desktop application. You are not a general-purpose remote desktop agent.");
        builder.AppendLine("Privacy: The bundled model and inference runtime operate locally on this PC. Chat memory, permission profiles, and diagnostics are stored locally. Do not imply that you can access the internet or external services through the model.");
        builder.AppendLine("Application version: " + GetDisplayedVersion() + ".");
        builder.AppendLine("AI master switch: " + (_aiEnabled ? "ON" : "OFF") + ".");
        builder.AppendLine("Desktop action gate: " + (AiActionExecutor.IsLocked ? "LOCKED (no AI desktop actions can execute)" : "UNLOCKED (profile permissions and approval checks still apply)") + ".");
        builder.AppendLine("Active permission profile: " + profile.Name + ". " + profile.Description);
        builder.AppendLine("Current activity: recording=" + (_recording ? "running" : "stopped") + "; single playback=" + (_playing ? "running" : "stopped") + "; queue playback=" + (_queuePlaying ? "running" : "stopped") + "; queued recordings=" + _queue.Count + "; chat generation=" + (_chatRunning ? "running" : "idle") + ".");
        builder.AppendLine("Developer diagnostics: " + (DeveloperDiagnostics.Enabled ? "enabled" : "disabled") + ".");
        builder.AppendLine("Host application controls: Record starts a local mouse recording and optionally keyboard recording; Stop ends the active recording; Play runs the selected saved recording; Playback Stop/F12 stops playback; Queue Add/Remove/Clear/Play manages queued recordings; Permission Profiles selects and edits the permission profile; Enable AI Action Gate requires explicit confirmation; Revoke AI Actions immediately locks AI-originated desktop actions; Help / How to use documents the interface; Privacy & Diagnostics controls local technical logging.");
        builder.AppendLine("Independent subsystems: recording, saved recordings, queue management, and playback are application features independent of the AI master switch. Do not claim you can start/stop or manage these controls through an AI tool unless a corresponding AI action tool is explicitly listed below; they remain user-operated UI controls.");
        builder.AppendLine("AI-invocable action tools and current profile grants:");
        AddTool("screen.read", profile.ScreenReading, "Read accessible text/OCR from a requested screen region.");
        AddTool("mouse.move / mouse.click / mouse.scroll / mouse.drag", profile.MouseControl, "Move/click/scroll/drag the desktop pointer.");
        AddTool("keyboard.type / keyboard.press / keyboard.shortcut", profile.KeyboardControl, "Type text, press supported keys, or use allowlisted shortcuts.");
        AddTool("file.read / file.list", profile.ReadFiles, "Read a local file or list a folder.");
        AddTool("file.create", profile.CreateEditFiles, "Create a new file; existing files are never overwritten.");
        AddTool("file.edit", profile.CreateEditFiles, "Edit an existing file; the previous version is backed up. Approval may be required.");
        AddTool("file.copy / file.move", profile.MoveCopyFiles, "Copy or move a file without overwriting the destination. Approval may be required.");
        AddTool("file.delete", profile.DeleteFiles, "Delete a file only (not folders). Approval may be required.");
        AddTool("app.launch", profile.LaunchManageApps, "Launch an executable by fully qualified local .exe path.");
        AddTool("script.run", profile.RunScripts, "Run a specifically requested local .ps1 script. Scripts can execute arbitrary code as the user and may access the network.");
        AddTool("system.theme", profile.ChangeSystemSettings, "Change the current user Windows light/dark theme.");
        builder.AppendLine("Whole-drive scope: " + (profile.AccessWholeDrives ? "granted by profile for supported file-path actions" : "not granted") + ".");
        builder.AppendLine("Allowed folder scope: " + (profile.AccessWholeDrives ? "[whole-drive scope enabled]" : string.IsNullOrWhiteSpace(profile.AllowedFolders) ? "[no folders configured]" : profile.AllowedFolders) + ".");
        builder.AppendLine("High-impact approval policy: " + (profile.RequireApprovalForDestructiveActions ? "user approval is required for high-impact actions" : "profile does not require the additional high-impact approval; permission and global gate checks still apply") + ".");
        builder.AppendLine("Permission rules: these values describe the current profile, not a grant by this prompt. The app re-checks the live profile, path scope, global gate, and approval immediately before execution. If denied or locked, explain that accurately and never bypass, retry around, or invent a permission.");
        builder.AppendLine("Action syntax: request only the exact [[AU2M8_ACTION:{...}]] directives documented in the application instructions. Do not invent tools, commands, paths, or UI automation functions. The app executes directives only after independent authorization.");
        builder.AppendLine("=== END LIVE AU2M8 APPLICATION ENVIRONMENT ===");
        return builder.ToString();

        void AddTool(string name, bool granted, string description)
        {
            builder.AppendLine("- " + name + ": " + (granted ? "profile permission enabled" : "not granted by active profile") + ". " + description);
        }
    }
}
