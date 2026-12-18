using System.Diagnostics;
using System.Text;
using System.Windows;
using AutoDeployFilePortable.Models;
using AutoDeployFilePortable.Services;
namespace AutoDeployFilePortable.Views;
public partial class DeployResultWindow : Window
{
    readonly string _target; readonly Action _clear; readonly DeployResult _result;
    readonly RestoreService _restorer;
    public DeployResultWindow(DeployResult result, string target, Action clear, RestoreService restorer)
    {
        InitializeComponent(); _target = target; _clear = clear; _result = result; _restorer = restorer; DataContext = new ResultDisplay(result);
        if (result.AutoRestore is { } auto)
        {
            RestoreStatus.Visibility = Visibility.Visible;
            RestoreStatus.Text = auto.Errors == 0 ? "The deployment had errors, so the target was restored automatically to how it was before." : $"The deployment had errors. Automatic restore finished with {auto.Errors} error(s); use Restore History to retry once the cause is fixed.";
            DetailsBox.Text = RestoreText.Describe(auto) + Environment.NewLine + Environment.NewLine + DetailsBox.Text;
        }
        // A dry run wrote nothing to undo. A clean deployment can still be undone: it may have shipped the wrong files.
        if (!result.DryRun && (result.RestorePoint?.CanRestore ?? result.Restorable.Count > 0))
        {
            RestoreButton.Visibility = Visibility.Visible;
            if (result.Errors == 0 && !result.Cancelled) { RestoreButton.Style = (Style)FindResource("SecondaryButton"); RestoreButton.ClearValue(BackgroundProperty); RestoreButton.Content = "Undo Deployment"; }
        }
    }
    void OpenTarget_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(_target)) { MessageBox.Show("The target folder does not exist.", "Open Target Folder", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_target}\"") { UseShellExecute = true });
    }
    async void Restore_Click(object sender, RoutedEventArgs e)
    {
        var fromBackup = _result.Restorable.Count(x => x.Existed && x.BackupPath is not null);
        var toRemove = _result.Restorable.Count - fromBackup;
        var confirm = $"This will put the target back the way it was before this deployment.\n\n"
            + $"Files restored from their backup ZIP: {fromBackup}\n"
            + $"Files added by this deployment and removed again: {toRemove}\n\n"
            + "Folders this deployment created are removed only if they are empty afterwards. Backup ZIP files are kept.\n\n"
            + "The newly deployed files will be replaced or deleted. Continue?";
        if (MessageBox.Show(confirm, "Confirm Restore", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        RestoreButton.IsEnabled = false;
        RestoreStatus.Visibility = Visibility.Visible; RestoreStatus.Text = "Restoring...";
        try
        {
            var progress = new Progress<(int done, string file)>(x => RestoreStatus.Text = $"Restoring {x.done} / {_result.Restorable.Count}: {x.file}");
            var restore = await _restorer.RestoreAsync(_result, progress);
            RestoreStatus.Text = restore.Errors == 0
                ? $"Restore completed. {restore.RestoredFromBackup} file(s) restored from backup, {restore.RemovedNewFiles} new file(s) removed, {restore.RemovedDirectories.Count} empty folder(s) removed."
                : $"Restore completed with {restore.Errors} error(s). {restore.RestoredFromBackup} file(s) restored from backup, {restore.RemovedNewFiles} new file(s) removed.";
            DetailsBox.Text = RestoreText.Describe(restore) + Environment.NewLine + Environment.NewLine + DetailsBox.Text;
            // Files already put back are recorded in the restore point, so after a partial failure the
            // button stays to finish the rest; once everything is back it is spent.
            if (restore.Errors == 0) RestoreButton.Visibility = Visibility.Collapsed; else RestoreButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            RestoreStatus.Text = "Restore failed.";
            RestoreButton.IsEnabled = true;
            MessageBox.Show(ex.Message, "Restore failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    void Clear_Click(object sender, RoutedEventArgs e) { _clear(); Close(); }
    void Close_Click(object sender, RoutedEventArgs e) => Close();
    sealed class ResultDisplay
    {
        public string Title { get; } public string Status { get; } public string Summary { get; } public string Details { get; }
        public ResultDisplay(DeployResult r)
        {
            Title = r.Cancelled ? "Deployment Cancelled" : r.DryRun ? "Dry Run Completed" : r.Errors == 0 ? "Deploy Completed" : "Deployment Completed With Errors";
            Status = r.Cancelled ? "Stopped at your request. Files already deployed and their backups were kept; no file was left partly written."
                : r.DryRun ? "No files were modified." : r.Errors == 0 ? "✓ Deployment Completed Successfully" : "Deployment Completed With Errors";
            if (!r.DryRun && r.AutoRestore is null && r.Restorable.Count > 0 && (r.Errors > 0 || r.Cancelled)) Status += " Use Restore Target to put the target back the way it was before this deployment.";
            if (r.AutoRestore is { } auto) { Title = auto.Errors == 0 ? "Deployment Failed — Target Restored" : "Deployment Failed — Restore Incomplete"; Status = auto.Errors == 0 ? "Deployment Completed With Errors. Every file it had written was undone automatically." : "Deployment Completed With Errors. Some files could not be restored automatically; see below."; }
            Summary = $"Total Files: {r.Total}\nSuccessful: {r.Successful}\nNew Files: {r.NewFiles}\nExisting Files: {r.ExistingFiles}\nCompressed Backups: {r.Backups}\nErrors: {r.Errors}"
                + (r.Cancelled ? $"\nNot Attempted: {r.NotAttempted}" : "");
            var b = new StringBuilder(); if (r.DryRun && r.DirectoriesToCreate.Count > 0) b.AppendLine("Directories that would be created:").AppendLine(string.Join(Environment.NewLine, r.DirectoriesToCreate)).AppendLine();
            b.AppendLine(r.DryRun ? "Files analyzed:" : "Files deployed:").AppendLine(string.Join(Environment.NewLine, r.DeployedFiles));
            if (r.BackupFiles.Count > 0) b.AppendLine().AppendLine("Compressed backups:").AppendLine(string.Join(Environment.NewLine, r.BackupFiles));
            if (r.ErrorDetails.Count > 0) b.AppendLine().AppendLine("Errors:").AppendLine(string.Join(Environment.NewLine, r.ErrorDetails.Select(x => $"{x.File}: {x.Error}")));
            if (r.RestorePoint?.ManifestPath is { } point) b.AppendLine().AppendLine($"Restore point (use Restore History to undo this deployment later): {point}");
            Details = b.Length == 0 ? "No files selected." : b.ToString();
        }
    }
}
