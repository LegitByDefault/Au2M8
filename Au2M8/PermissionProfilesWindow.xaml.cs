using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Au2M8;

public partial class PermissionProfilesWindow : Window
{
    private readonly ObservableCollection<PermissionProfile> _profiles = new();

    public PermissionProfilesWindow()
    {
        InitializeComponent();
        foreach (var profile in PermissionProfileStore.Load()) _profiles.Add(profile);
        ProfilesList.ItemsSource = _profiles;
        ActiveProfileText.Text = "Active profile: " + PermissionProfileStore.GetActiveName(_profiles);
        ProfilesList.SelectedItem = _profiles.FirstOrDefault(p => string.Equals(p.Name, PermissionProfileStore.GetActiveName(_profiles), StringComparison.OrdinalIgnoreCase)) ?? _profiles[0];
    }

    private PermissionProfile? Selected => ProfilesList.SelectedItem as PermissionProfile;

    private void ProfilesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Selected is null) return;
        var p = Selected;
        ProfileNameText.Text = p.Name + (p.IsBuiltIn ? " · Built-in" : " · Custom");
        ProfileDescriptionText.Text = p.Description;
        ScreenReadingCheck.IsChecked = p.ScreenReading;
        MouseControlCheck.IsChecked = p.MouseControl;
        KeyboardControlCheck.IsChecked = p.KeyboardControl;
        ReadFilesCheck.IsChecked = p.ReadFiles;
        CreateEditFilesCheck.IsChecked = p.CreateEditFiles;
        MoveCopyFilesCheck.IsChecked = p.MoveCopyFiles;
        DeleteFilesCheck.IsChecked = p.DeleteFiles;
        AccessWholeDrivesCheck.IsChecked = p.AccessWholeDrives;
        LaunchManageAppsCheck.IsChecked = p.LaunchManageApps;
        RunScriptsCheck.IsChecked = p.RunScripts;
        ChangeSystemSettingsCheck.IsChecked = p.ChangeSystemSettings;
        RequireApprovalCheck.IsChecked = p.RequireApprovalForDestructiveActions;
        AllowedFoldersBox.Text = p.AllowedFolders.Replace(";", Environment.NewLine);
        StatusText.Text = p.IsBuiltIn ? "Built-in profile. Duplicate it to create an editable custom profile." : "Custom profile selected.";
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null) return;
        var p = Selected;
        if (p.IsBuiltIn)
        {
            StatusText.Text = "Built-in profiles are templates. Duplicate this profile to edit a custom copy.";
            return;
        }
        p.ScreenReading = ScreenReadingCheck.IsChecked == true;
        p.MouseControl = MouseControlCheck.IsChecked == true;
        p.KeyboardControl = KeyboardControlCheck.IsChecked == true;
        p.ReadFiles = ReadFilesCheck.IsChecked == true;
        p.CreateEditFiles = CreateEditFilesCheck.IsChecked == true;
        p.MoveCopyFiles = MoveCopyFilesCheck.IsChecked == true;
        p.DeleteFiles = DeleteFilesCheck.IsChecked == true;
        p.AccessWholeDrives = AccessWholeDrivesCheck.IsChecked == true;
        p.LaunchManageApps = LaunchManageAppsCheck.IsChecked == true;
        p.RunScripts = RunScriptsCheck.IsChecked == true;
        p.ChangeSystemSettings = ChangeSystemSettingsCheck.IsChecked == true;
        p.RequireApprovalForDestructiveActions = RequireApprovalCheck.IsChecked == true;
        p.AllowedFolders = string.Join(";", AllowedFoldersBox.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var activeName = PermissionProfileStore.GetActiveName(_profiles);
        PermissionProfileStore.Save(_profiles);
        if (string.Equals(activeName, p.Name, StringComparison.OrdinalIgnoreCase) && Owner is MainWindow mainWindow)
            mainWindow.RevokeAiActionsForProfileChange();
        StatusText.Text = $"Saved '{p.Name}' locally.";
    }

    private void OpenActivityHistory_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Au2M8");
            Directory.CreateDirectory(folder);
            var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
            start.ArgumentList.Add(folder);
            Process.Start(start);
            StatusText.Text = "Opened local permission and AI action audit history folder.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not open activity history: " + ex.Message;
        }
    }

    private void ActivateProfile_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null) return;
        PermissionProfileStore.SetActiveName(Selected.Name);
        if (Owner is MainWindow mainWindow) mainWindow.RevokeAiActionsForProfileChange();
        ActiveProfileText.Text = "Active profile: " + Selected.Name;
        StatusText.Text = "Active profile changed. Supported AI actions are checked against this profile and the global AI action gate.";
    }

    private void CreateProfile_Click(object sender, RoutedEventArgs e)
    {
        var name = NewProfileNameBox.Text.Trim();
        if (name.Length == 0) { StatusText.Text = "Enter a name for the custom profile."; return; }
        if (_profiles.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        { StatusText.Text = "A profile with that name already exists."; return; }
        var profile = (Selected ?? _profiles[0]).Copy(name);
        profile.IsBuiltIn = false;
        profile.Description = "Custom profile. Review every permission before saving.";
        _profiles.Add(profile);
        ProfilesList.SelectedItem = profile;
        NewProfileNameBox.Clear();
        PermissionProfileStore.Save(_profiles);
        StatusText.Text = $"Created custom profile '{name}'.";
    }

    private void DuplicateProfile_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null) return;
        var name = NewProfileNameBox.Text.Trim();
        if (name.Length == 0) name = Selected.Name + " Copy";
        if (_profiles.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        { StatusText.Text = "A profile with that name already exists."; return; }
        var copy = Selected.Copy(name);
        copy.IsBuiltIn = false;
        _profiles.Add(copy);
        ProfilesList.SelectedItem = copy;
        NewProfileNameBox.Clear();
        PermissionProfileStore.Save(_profiles);
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is null || Selected.IsBuiltIn)
        { StatusText.Text = "Built-in profiles cannot be deleted."; return; }
        var p = Selected;
        if (MessageBox.Show(this, $"Delete custom profile '{p.Name}'?", "Delete profile",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var wasActive = string.Equals(PermissionProfileStore.GetActiveName(_profiles), p.Name, StringComparison.OrdinalIgnoreCase);
        _profiles.Remove(p);
        PermissionProfileStore.Save(_profiles);
        if (wasActive && _profiles.Count > 0)
        {
            PermissionProfileStore.SetActiveName(_profiles[0].Name);
            if (Owner is MainWindow mainWindow) mainWindow.RevokeAiActionsForProfileChange();
            ActiveProfileText.Text = "Active profile: " + _profiles[0].Name;
        }
        ProfilesList.SelectedIndex = 0;
        StatusText.Text = "Custom profile deleted.";
    }
}