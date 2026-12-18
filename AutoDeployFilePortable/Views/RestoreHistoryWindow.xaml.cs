using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using AutoDeployFilePortable.Models;
using AutoDeployFilePortable.Services;
namespace AutoDeployFilePortable.Views;

/// <summary>Lists every saved restore point and puts a target back from any of them, even long after the deployment.</summary>
public partial class RestoreHistoryWindow : Window
{
    readonly RestorePointService _points; readonly RestoreService _restorer; bool _busy;
    public RestoreHistoryWindow(RestorePointService points, RestoreService restorer)
    {
        InitializeComponent(); _points = points; _restorer = restorer; Load();
    }

    DeployManifest? Selected => HistoryGrid.SelectedItem as DeployManifest;

    void Load(string? keepPath = null)
    {
        var all = _points.LoadAll(); HistoryGrid.ItemsSource = all;
        HistoryGrid.SelectedItem = all.FirstOrDefault(m => m.ManifestPath == keepPath) ?? all.FirstOrDefault();
        if (all.Count == 0) { RestoreStatus.Text = "No restore points yet. One is saved for every deployment that is not a dry run."; DetailsBox.Text = ""; }
        Update();
    }

    void Update()
    {
        var m = Selected;
        RestoreButton.IsEnabled = !_busy && m is { CanRestore: true };
        LogButton.IsEnabled = m?.LogPath is { } log && File.Exists(log);
        TargetButton.IsEnabled = m is not null && Directory.Exists(m.Target);
        if (m is null) return;
        var b = new StringBuilder();
        b.AppendLine($"Target: {m.Target}").AppendLine($"Source: {m.Source}").AppendLine($"Deployed: {m.StartTime:yyyy-MM-dd HH:mm:ss}   Status: {m.StatusText}   Files written: {m.Items.Count}   Errors: {m.Errors}");
        if (m.RestoreLogPath is not null) b.AppendLine($"Restore log: {m.RestoreLogPath}");
        if (m.RestoredItems.Count > 0 && !m.IsRestored) b.AppendLine($"Already restored: {m.RestoredItems.Count} of {m.Items.Count}; restoring again finishes the rest.");
        b.AppendLine();
        foreach (var i in m.Items) b.AppendLine($"{(i.Existed ? "Overwrote" : "Added    ")}  {i.RelativePath}");
        DetailsBox.Text = b.ToString();
    }

    void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e) => Update();
    void Grid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) { if (RestoreButton.IsEnabled) Restore_Click(sender, e); }

    async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { CanRestore: true } m) return;
        var remaining = m.Items.Where(i => !m.RestoredItems.Contains(i.Destination, StringComparer.OrdinalIgnoreCase)).ToList();
        var newer = (HistoryGrid.ItemsSource as List<DeployManifest> ?? new List<DeployManifest>()).Where(x => x != m && x.StartTime > m.StartTime && !x.IsRestored && string.Equals(x.Target.TrimEnd('\\', '/'), m.Target.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)).ToList();
        var confirm = $"Put this target back the way it was before the deployment of {m.StartTime:yyyy-MM-dd HH:mm:ss}?\n\nTarget:\n{m.Target}\n\n"
            + $"Files restored from their backup ZIP: {remaining.Count(i => i.Existed && i.BackupPath is not null)}\n"
            + $"Files added by that deployment and removed again: {remaining.Count(i => !i.Existed)}\n\n"
            + (newer.Count > 0 ? $"Note: {newer.Count} later deployment(s) to the same target have not been restored. Files they changed will be left as they are; restore the newest first to go back further.\n\n" : "")
            + "A file that has changed since that deployment is skipped, not overwritten. Backup ZIP files are kept. Continue?";
        if (MessageBox.Show(confirm, "Confirm Restore", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _busy = true; Update(); RestoreStatus.Text = "Restoring...";
        try
        {
            var progress = new Progress<(int done, string file)>(x => RestoreStatus.Text = $"Restoring {x.done} / {remaining.Count}: {x.file}");
            var result = await _restorer.RestoreAsync(m, progress);
            RestoreStatus.Text = result.Errors == 0
                ? $"Restore completed. {result.RestoredFromBackup} file(s) restored from backup, {result.RemovedNewFiles} new file(s) removed, {result.RemovedDirectories.Count} empty folder(s) removed."
                : $"Restore completed with {result.Errors} error(s). The rest can be restored again once the cause is fixed.";
            _busy = false; Load(m.ManifestPath);
            DetailsBox.Text = RestoreText.Describe(result) + Environment.NewLine + Environment.NewLine + DetailsBox.Text;
        }
        catch (Exception ex) { RestoreStatus.Text = "Restore failed."; MessageBox.Show(ex.Message, "Restore failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { _busy = false; Update(); }
    }

    void OpenLog_Click(object sender, RoutedEventArgs e) { if (Selected?.LogPath is { } log && File.Exists(log)) Process.Start(new ProcessStartInfo(log) { UseShellExecute = true }); }
    void OpenTarget_Click(object sender, RoutedEventArgs e) { if (Selected is { } m && Directory.Exists(m.Target)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{m.Target}\"") { UseShellExecute = true }); }
    void Refresh_Click(object sender, RoutedEventArgs e) { if (!_busy) Load(Selected?.ManifestPath); }
    void Close_Click(object sender, RoutedEventArgs e) { if (!_busy) Close(); }
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { if (_busy) { e.Cancel = true; return; } base.OnClosing(e); }
}
