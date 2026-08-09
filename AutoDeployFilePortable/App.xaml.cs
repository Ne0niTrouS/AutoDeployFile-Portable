using System.Windows;
using System.Windows.Threading;

namespace AutoDeployFilePortable;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        base.OnStartup(e);
    }

    // A UI exception must never silently terminate an in-progress deployment.
    void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "Logs", DateTime.Now.ToString("yyyyMMdd"));
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "ApplicationErrors.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e.Exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { /* Showing the error is still preferable to closing the application. */ }

        MessageBox.Show($"An unexpected error occurred, but AutoDeployFile Portable will remain open.\n\n{e.Exception.Message}", "AutoDeployFile Portable", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
