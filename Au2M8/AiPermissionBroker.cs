using System.IO;
using System.Text.Json;

namespace Au2M8;

public enum AiPermissionAction
{
    ReadScreen,
    ControlMouse,
    ControlKeyboard,
    ReadFile,
    CreateOrEditFile,
    EditFile,
    MoveOrCopyFile,
    DeleteFile,
    AccessDrive,
    LaunchOrManageApplication,
    RunScript,
    ChangeSystemSettings
}

public enum AiPermissionOutcome
{
    Allowed,
    Denied,
    ApprovalRequired
}

public sealed record AiPermissionDecision(
    AiPermissionOutcome Outcome,
    string ProfileName,
    AiPermissionAction Action,
    string Reason,
    string? TargetPath);

/// <summary>
/// Central policy evaluator for supported AI-issued actions. It never performs the
/// requested operation; callers must obtain an Allowed decision before acting.
/// ApprovalRequired is deliberately not treated as Allowed.
/// </summary>
public static class AiPermissionBroker
{
    private static readonly string AuditFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Au2M8");
    private static readonly string AuditPath = Path.Combine(AuditFolder, "PermissionAudit.jsonl");
    private static readonly object AuditLock = new();

    public static PermissionProfile GetActiveProfile()
    {
        var profiles = PermissionProfileStore.Load();
        var activeName = PermissionProfileStore.GetActiveName(profiles);
        return profiles.FirstOrDefault(p =>
            string.Equals(p.Name, activeName, StringComparison.OrdinalIgnoreCase))
            ?? profiles.FirstOrDefault()
            ?? new PermissionProfile { Name = "Restricted" };
    }

    public static AiPermissionDecision Evaluate(
        AiPermissionAction action,
        string? targetPath = null)
    {
        var profile = GetActiveProfile();
        var outcome = EvaluateAgainst(profile, action, targetPath, out var reason);
        var decision = new AiPermissionDecision(outcome, profile.Name, action, reason, targetPath);
        WriteAudit(decision);
        return decision;
    }

    private static AiPermissionOutcome EvaluateAgainst(
        PermissionProfile profile,
        AiPermissionAction action,
        string? targetPath,
        out string reason)
    {
        bool granted;
        var highImpact = false;
        switch (action)
        {
            case AiPermissionAction.ReadScreen:
                granted = profile.ScreenReading;
                break;
            case AiPermissionAction.ControlMouse:
                granted = profile.MouseControl;
                break;
            case AiPermissionAction.ControlKeyboard:
                granted = profile.KeyboardControl;
                break;
            case AiPermissionAction.ReadFile:
                granted = profile.ReadFiles;
                break;
            case AiPermissionAction.CreateOrEditFile:
                granted = profile.CreateEditFiles;
                break;
            case AiPermissionAction.EditFile:
                granted = profile.CreateEditFiles;
                highImpact = true;
                break;
            case AiPermissionAction.MoveOrCopyFile:
                granted = profile.MoveCopyFiles;
                highImpact = true;
                break;
            case AiPermissionAction.DeleteFile:
                granted = profile.DeleteFiles;
                highImpact = true;
                break;
            case AiPermissionAction.AccessDrive:
                granted = profile.AccessWholeDrives;
                highImpact = true;
                break;
            case AiPermissionAction.LaunchOrManageApplication:
                granted = profile.LaunchManageApps;
                highImpact = true;
                break;
            case AiPermissionAction.RunScript:
                granted = profile.RunScripts;
                highImpact = true;
                break;
            case AiPermissionAction.ChangeSystemSettings:
                granted = profile.ChangeSystemSettings;
                highImpact = true;
                break;
            default:
                granted = false;
                break;
        }

        if (!granted)
        {
            reason = $"The active '{profile.Name}' profile does not grant {Describe(action)}.";
            return AiPermissionOutcome.Denied;
        }

        if (RequiresFolderScope(action) && !IsPathAllowed(profile, targetPath))
        {
            reason = string.IsNullOrWhiteSpace(targetPath)
                ? "A target file or folder path is required."
                : "The target is outside the folders allowed by the active profile.";
            return AiPermissionOutcome.Denied;
        }

        if (highImpact && profile.RequireApprovalForDestructiveActions)
        {
            reason = $"The active profile requires user approval before {Describe(action)}.";
            return AiPermissionOutcome.ApprovalRequired;
        }

        reason = $"Allowed by the active '{profile.Name}' profile.";
        return AiPermissionOutcome.Allowed;
    }

    private static bool RequiresFolderScope(AiPermissionAction action) =>
        action is AiPermissionAction.ReadFile
            or AiPermissionAction.CreateOrEditFile
            or AiPermissionAction.EditFile
            or AiPermissionAction.MoveOrCopyFile
            or AiPermissionAction.DeleteFile
            or AiPermissionAction.RunScript;

    private static bool IsPathAllowed(PermissionProfile profile, string? targetPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath) || !Path.IsPathFullyQualified(targetPath)) return false;
        if (targetPath.StartsWith(@"\\", StringComparison.Ordinal) || targetPath.StartsWith(@"\\?\", StringComparison.Ordinal)) return false;

        string target;
        try { target = Path.GetFullPath(targetPath); }
        catch { return false; }
        if (ContainsReparsePoint(target)) return false;
        if (profile.AccessWholeDrives) return true;

        foreach (var entry in (profile.AllowedFolders ?? "").Split(
            ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string root;
            try { root = Path.GetFullPath(entry); }
            catch { continue; }
            if (!Path.IsPathFullyQualified(entry) || ContainsReparsePoint(root)) continue;

            var relative = Path.GetRelativePath(root, target);
            if (relative == "." ||
                (!Path.IsPathRooted(relative) &&
                 relative != ".." &&
                 !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
                 !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal)))
                return true;
        }
        return false;
    }

    private static bool ContainsReparsePoint(string path)
    {
        var current = path;
        while (!string.IsNullOrEmpty(current))
        {
            try
            {
                if ((File.Exists(current) || Directory.Exists(current)) &&
                    (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    return true;
            }
            catch { return true; }

            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                break;
            current = parent;
        }
        return false;
    }

    private static string Describe(AiPermissionAction action) => action switch
    {
        AiPermissionAction.ReadScreen => "screen reading",
        AiPermissionAction.ControlMouse => "mouse control",
        AiPermissionAction.ControlKeyboard => "keyboard control",
        AiPermissionAction.ReadFile => "file reading",
        AiPermissionAction.CreateOrEditFile => "file creation or editing",
        AiPermissionAction.MoveOrCopyFile => "file moving or copying",
        AiPermissionAction.DeleteFile => "file deletion",
        AiPermissionAction.AccessDrive => "whole-drive access",
        AiPermissionAction.LaunchOrManageApplication => "application management",
        AiPermissionAction.RunScript => "script execution",
        AiPermissionAction.ChangeSystemSettings => "Windows settings changes",
        _ => "this action"
    };

    private static void WriteAudit(AiPermissionDecision decision)
    {
        try
        {
            Directory.CreateDirectory(AuditFolder);
            var line = JsonSerializer.Serialize(new
            {
                timestampUtc = DateTimeOffset.UtcNow,
                decision.ProfileName,
                action = decision.Action.ToString(),
                outcome = decision.Outcome.ToString(),
                decision.Reason,
                decision.TargetPath
            });
            lock (AuditLock) File.AppendAllText(AuditPath, line + Environment.NewLine);
        }
        catch
        {
            // An audit write failure must not turn a denied action into an allowed one.
        }
    }
}
