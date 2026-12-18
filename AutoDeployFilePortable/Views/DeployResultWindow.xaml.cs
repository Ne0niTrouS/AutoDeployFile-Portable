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
    /// <summary>The deployment's restore point; an in-memory one only when no restore point store was supplied.</summary>
    readonly DeployManifest _point;
    public DeployResultWindow(DeployResult result, string target, Action clear, RestoreService restorer)
    {
        InitializeComponent(); _target = target; _clear = clear; _result = result; _restorer = restorer; DataContext = new ResultDisplay(result);
        _point = result.RestorePoint ?? new DeployManifest { LogPath = result.LogPath, Target = target, StartTime = DateTime.Now, Items = [.. result.Restorable], DirectoriesCreated = [.. result.DirectoriesToCreate] };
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
            if (result.Errors == 0 && !result.Cancelled) { RestoreButton.Style = (Style)FindResource("SecondaryButton"); RestoreButton.ClearValue(BackgroundProperty); RestoreButton.Content = "Undo Deployment..."; }
        }
    }
    void OpenTarget_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(_target)) { MessageBox.Show("The target folder does not exist.", "Open Target Folder", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_target}\"") { UseShellExecute = true });
    }
    void Restore_Click(object sender, RoutedEventArgs e)
    {
        // This is the newest deployment, so no later one can have written its files again.
        new RestoreSelectionWindow(_point, _restorer, OnRestored) { Owner = this }.ShowDialog();
        // What is restored lives in the restore point, so after a partial restore the button stays to pick
        // more; once every file is back it is spent.
        if (_point.Items.All(i => _point.RestoredItems.Contains(i.Destination, StringComparer.OrdinalIgnoreCase))) { RestoreButton.IsEnabled = false; RestoreButton.Content = "All Files Restored"; }
    }
    void OnRestored(RestoreResult restore)
    {
        var left = _point.Items.Count(i => !_point.RestoredItems.Contains(i.Destination, StringComparer.OrdinalIgnoreCase));
        RestoreStatus.Visibility = Visibility.Visible;
        RestoreStatus.Text = (restore.Errors == 0 ? "Restore completed. " : $"Restore completed with {restore.Errors} error(s). ")
            + $"{restore.RestoredFromBackup} file(s) restored from backup, {restore.RemovedNewFiles} new file(s) removed, {restore.RemovedDirectories.Count} empty folder(s) removed."
            + (left > 0 ? $" {left} file(s) still as deployed." : " Every deployed file has been restored.");
        DetailsBox.Text = RestoreText.Describe(restore) + Environment.NewLine + Environment.NewLine + DetailsBox.Text;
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
            if (!r.DryRun && r.AutoRestore is null && r.Restorable.Count > 0 && (r.Errors > 0 || r.Cancelled)) Status += " Use Restore Target to choose which files to put back the way they were before this deployment.";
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
