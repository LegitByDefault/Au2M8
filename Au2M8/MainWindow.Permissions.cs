using System.Windows;

namespace Au2M8;

public partial class MainWindow
{
    private void PermissionProfiles_Click(object sender, RoutedEventArgs e)
    {
        var window = new PermissionProfilesWindow { Owner = this };
        window.ShowDialog();
    }

    private void RevokeAiActions_Click(object sender, RoutedEventArgs e)
    {
        AiActionExecutor.RevokeAll();
        _chatCts?.Cancel(); // Stop any in-flight action/script as well as blocking new actions.
        StatusText.Text = "AI action access revoked. AI-originated screen, mouse, keyboard, file, app, script, and system-theme actions are blocked.";
        MessageBox.Show(this,
            "AI action access is now globally revoked. Re-enabling the gate does not grant profile permissions; the active profile is still checked for every action.",
            "Au2M8 emergency revoke", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    internal void RevokeAiActionsForProfileChange()
    {
        AiActionExecutor.RevokeAll();
        _chatCts?.Cancel();
        StatusText.Text = "Permission profile changed. Active AI work was cancelled and the global action gate is locked; re-enable it deliberately if needed.";
        ChatMemoryStatusText.Text = "Permission profile changed. AI action access is locked; ordinary local chat can continue after the current response stops.";
    }

    private void EnableAiActions_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this,
            "Enable the AI action execution gate? This does not grant any capabilities by itself. The active Permission Profile must still allow each action, and required approvals remain in force.",
            "Enable AI action gate", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        AiActionExecutor.EnableGateAfterUserAction();
        StatusText.Text = "AI action gate enabled. Active profile permissions and approval checks remain enforced.";
    }
}
