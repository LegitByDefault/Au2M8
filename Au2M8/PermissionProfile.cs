using System.IO;
using System.Text.Json;

namespace Au2M8;

public sealed class PermissionProfile
{
    public string Name { get; set; } = "Restricted";
    public string Description { get; set; } = "";
    public bool IsBuiltIn { get; set; }
    public bool ScreenReading { get; set; }
    public bool MouseControl { get; set; }
    public bool KeyboardControl { get; set; }
    public bool ReadFiles { get; set; }
    public bool CreateEditFiles { get; set; }
    public bool MoveCopyFiles { get; set; }
    public bool DeleteFiles { get; set; }
    public bool AccessWholeDrives { get; set; }
    public bool LaunchManageApps { get; set; }
    public bool RunScripts { get; set; }
    public bool ChangeSystemSettings { get; set; }
    public bool NetworkAccess { get; set; }
    public bool RequireApprovalForDestructiveActions { get; set; } = true;
    public string AllowedFolders { get; set; } = "";

    public PermissionProfile Copy(string name, bool builtIn = false) => new()
    {
        Name = name, Description = Description, IsBuiltIn = builtIn,
        ScreenReading = ScreenReading, MouseControl = MouseControl, KeyboardControl = KeyboardControl,
        ReadFiles = ReadFiles, CreateEditFiles = CreateEditFiles, MoveCopyFiles = MoveCopyFiles,
        DeleteFiles = DeleteFiles, AccessWholeDrives = AccessWholeDrives, LaunchManageApps = LaunchManageApps,
        RunScripts = RunScripts, ChangeSystemSettings = ChangeSystemSettings, NetworkAccess = NetworkAccess,
        RequireApprovalForDestructiveActions = RequireApprovalForDestructiveActions, AllowedFolders = AllowedFolders
    };
}

public static class PermissionProfileStore
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Au2M8");
    private static readonly string FilePath = Path.Combine(Folder, "PermissionProfiles.json");
    private static readonly string ActivePath = Path.Combine(Folder, "ActivePermissionProfile.txt");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static List<PermissionProfile> Load()
    {
        List<PermissionProfile>? saved = null;
        try
        {
            if (File.Exists(FilePath))
                saved = JsonSerializer.Deserialize<List<PermissionProfile>>(File.ReadAllText(FilePath));
        }
        catch { /* Keep the app usable if a local settings file is damaged. */ }

        if (saved is { Count: > 0 }) return saved;
        var profiles = CreateDefaults();
        Save(profiles);
        return profiles;
    }

    public static string GetActiveName(IEnumerable<PermissionProfile> profiles)
    {
        try
        {
            var name = File.Exists(ActivePath) ? File.ReadAllText(ActivePath).Trim() : "";
            if (profiles.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))) return name;
        }
        catch { }
        return profiles.FirstOrDefault()?.Name ?? "Restricted";
    }

    public static void SetActiveName(string name)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(ActivePath, name);
    }

    public static void Save(IEnumerable<PermissionProfile> profiles)
    {
        Directory.CreateDirectory(Folder);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(profiles, Options));
        File.Move(temporary, FilePath, true);
    }

    private static List<PermissionProfile> CreateDefaults()
    {
        var restricted = new PermissionProfile
        {
            Name = "Restricted", Description = "Read-only assistance. No desktop input or file changes.",
            IsBuiltIn = true, ScreenReading = true, ReadFiles = true,
            RequireApprovalForDestructiveActions = true
        };
        var desktop = restricted.Copy("Desktop Assistant", true);
        desktop.Description = "Screen reading and desktop input. No file or system changes.";
        desktop.MouseControl = true; desktop.KeyboardControl = true;
        var files = desktop.Copy("File Assistant", true);
        files.Description = "Work with files in approved folders. Deletion requires approval.";
        files.ReadFiles = true; files.CreateEditFiles = true; files.MoveCopyFiles = true;
        files.AllowedFolders = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var autonomous = files.Copy("Autonomous Assistant", true);
        autonomous.Description = "Broader desktop and file task access, with destructive-action approval.";
        autonomous.DeleteFiles = true; autonomous.LaunchManageApps = true;
        var power = autonomous.Copy("Advanced / Power User", true);
        power.Description = "Expanded drive, script and system capabilities. High-impact actions still require approval.";
        power.AccessWholeDrives = true; power.RunScripts = true; power.ChangeSystemSettings = true;
        return new() { restricted, desktop, files, autonomous, power };
    }
}
