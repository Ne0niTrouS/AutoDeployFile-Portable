using System.Diagnostics;
using System.Text;
using System.Windows;
using AutoDeployFilePortable.Models;
using AutoDeployFilePortable.Services;
namespace AutoDeployFilePortable.Views;
public partial class DeployResultWindow : Window
{
    readonly string _target; readonly Action _clear; readonly DeployResult _result;
    readonly RestoreService _restorer = new(new ZipService());
    public DeployResultWindow(DeployResult result, string target, Action clear)
    {
        InitializeComponent(); _target = target; _clear = clear; _result = result; DataContext = new ResultDisplay(result);
        // A deployment that finished cleanly needs no undo, and a dry run wrote nothing to undo.
        if (!result.DryRun && result.Restorable.Count > 0 && (result.Errors > 0 || result.Cancelled)) RestoreButton.Visibility = Visibility.Visible;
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
            DetailsBox.Text = Describe(restore) + Environment.NewLine + Environment.NewLine + DetailsBox.Text;
            // Restoring twice from the same archives is harmless but pointless, and the second pass would
            // report every already-removed file as missing, so the button is spent once it has run.
            RestoreButton.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            RestoreStatus.Text = "Restore failed.";
            RestoreButton.IsEnabled = true;
            MessageBox.Show(ex.Message, "Restore failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    static string Describe(RestoreResult r)
    {
        var b = new StringBuilder();
        b.AppendLine(r.Errors == 0 ? "RESTORE COMPLETED" : "RESTORE COMPLETED WITH ERRORS");
        b.AppendLine($"Restored from backup: {r.RestoredFromBackup}").AppendLine($"New files removed: {r.RemovedNewFiles}").AppendLine($"Empty directories removed: {r.RemovedDirectories.Count}").AppendLine($"Errors: {r.Errors}");
        if (r.RestoredFiles.Count > 0) b.AppendLine().AppendLine("Restored:").AppendLine(string.Join(Environment.NewLine, r.RestoredFiles));
        if (r.RemovedFiles.Count > 0) b.AppendLine().AppendLine("Removed:").AppendLine(string.Join(Environment.NewLine, r.RemovedFiles));
        if (r.ErrorDetails.Count > 0) b.AppendLine().AppendLine("Restore errors:").AppendLine(string.Join(Environment.NewLine, r.ErrorDetails.Select(x => $"{x.File}: {x.Error}")));
        if (r.LogPath is not null) b.AppendLine().AppendLine($"Restore log: {r.LogPath}");
        return b.ToString().TrimEnd();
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
            if (!r.DryRun && r.Restorable.Count > 0 && (r.Errors > 0 || r.Cancelled)) Status += " Use Restore Target to put the target back the way it was before this deployment.";
            Summary = $"Total Files: {r.Total}\nSuccessful: {r.Successful}\nNew Files: {r.NewFiles}\nExisting Files: {r.ExistingFiles}\nCompressed Backups: {r.Backups}\nErrors: {r.Errors}"
                + (r.Cancelled ? $"\nNot Attempted: {r.NotAttempted}" : "");
            var b = new StringBuilder(); if (r.DryRun && r.DirectoriesToCreate.Count > 0) b.AppendLine("Directories that would be created:").AppendLine(string.Join(Environment.NewLine, r.DirectoriesToCreate)).AppendLine();
            b.AppendLine(r.DryRun ? "Files analyzed:" : "Files deployed:").AppendLine(string.Join(Environment.NewLine, r.DeployedFiles));
            if (r.BackupFiles.Count > 0) b.AppendLine().AppendLine("Compressed backups:").AppendLine(string.Join(Environment.NewLine, r.BackupFiles));
            if (r.ErrorDetails.Count > 0) b.AppendLine().AppendLine("Errors:").AppendLine(string.Join(Environment.NewLine, r.ErrorDetails.Select(x => $"{x.File}: {x.Error}")));
            Details = b.Length == 0 ? "No files selected." : b.ToString();
        }
    }
}
