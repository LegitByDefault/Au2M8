using System.Windows;

namespace Au2M8;

public partial class MainWindow
{
    private void PermissionProfiles_Click(object sender, RoutedEventArgs e)
    {
        var window = new PermissionProfilesWindow { Owner = this };
        window.ShowDialog();
    }
}