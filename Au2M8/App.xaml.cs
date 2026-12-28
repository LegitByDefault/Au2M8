using System.Windows;

namespace Au2M8;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
            DeveloperDiagnostics.WriteException("DispatcherUnhandledException", args.Exception);

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
                DeveloperDiagnostics.WriteException("AppDomainUnhandledException", exception);
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
            DeveloperDiagnostics.WriteException("UnobservedTaskException", args.Exception);

        base.OnStartup(e);
    }
}
