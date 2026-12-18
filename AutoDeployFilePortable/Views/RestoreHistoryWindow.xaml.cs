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
    readonly RestorePointService _points; readonly RestoreService _restorer;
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
        RestoreButton.IsEnabled = m is { CanRestore: true };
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

    void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { CanRestore: true } m) return;
        var all = HistoryGrid.ItemsSource as List<DeployManifest> ?? [];
        // Files a later, unrestored deployment wrote again are marked and left unticked, so going back
        // further never silently replaces newer work. Restoring the newest deployment first clears them.
        var superseded = RestorePointService.SupersededBy(m, all);
        var results = new List<RestoreResult>();
        new RestoreSelectionWindow(m, _restorer, results.Add, superseded) { Owner = this }.ShowDialog();
        if (results.Count == 0) return;
        Load(m.ManifestPath);
        RestoreStatus.Text = Selected is { IsRestored: true } ? "Every file of this deployment has been restored."
            : $"{results.Sum(r => r.RestoredFromBackup + r.RemovedNewFiles)} file(s) restored. The rest stay as deployed and can be restored later.";
        DetailsBox.Text = string.Join(Environment.NewLine + Environment.NewLine, Enumerable.Reverse(results).Select(RestoreText.Describe)) + Environment.NewLine + Environment.NewLine + DetailsBox.Text;
    }

    void OpenLog_Click(object sender, RoutedEventArgs e) { if (Selected?.LogPath is { } log && File.Exists(log)) Process.Start(new ProcessStartInfo(log) { UseShellExecute = true }); }
    void OpenTarget_Click(object sender, RoutedEventArgs e) { if (Selected is { } m && Directory.Exists(m.Target)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{m.Target}\"") { UseShellExecute = true }); }
    void Refresh_Click(object sender, RoutedEventArgs e) => Load(Selected?.ManifestPath);
    void Close_Click(object sender, RoutedEventArgs e) => Close();
}
