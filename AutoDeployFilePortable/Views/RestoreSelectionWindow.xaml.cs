using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using AutoDeployFilePortable.Models;
using AutoDeployFilePortable.Services;
namespace AutoDeployFilePortable.Views;

/// <summary>
/// Lets the user tick which files of one restore point to put back. What has been restored is kept in the
/// restore point itself, so the window can be opened again, from the result window or from Restore History,
/// to restore more or to retry what failed or was skipped.
/// </summary>
public partial class RestoreSelectionWindow : Window
{
    readonly DeployManifest _point; readonly RestoreService _restorer; readonly Action<RestoreResult> _restored;
    readonly List<RestoreChoice> _rows; readonly ICollectionView _view; bool _busy;

    public RestoreSelectionWindow(DeployManifest point, RestoreService restorer, Action<RestoreResult> restored, IReadOnlyDictionary<string, DateTime>? supersededBy = null)
    {
        InitializeComponent(); _point = point; _restorer = restorer; _restored = restored;
        var done = new HashSet<string>(point.RestoredItems, StringComparer.OrdinalIgnoreCase);
        _rows = point.Items.Select(i => new RestoreChoice(i, done.Contains(i.Destination), supersededBy is not null && supersededBy.TryGetValue(i.Destination, out var t) ? t : null)).ToList();
        // Everything still restorable starts ticked, since the common case is putting the whole deployment back,
        // except files a later deployment wrote again: restoring those would replace newer work, so they are opt-in.
        foreach (var row in _rows) { row.IsSelected = row.CanRestore && row.SupersededBy is null; row.PropertyChanged += Row_PropertyChanged; }
        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.Filter = o => o is RestoreChoice x && (FilterBox.Text.Length == 0 || x.RelativePath.Contains(FilterBox.Text, StringComparison.OrdinalIgnoreCase));
        ItemsGrid.ItemsSource = _view;
        DeploymentInfo.Text = $"Deployment of {point.StartTime:yyyy-MM-dd HH:mm:ss} to {point.Target}";
        var superseded = _rows.Count(x => x.CanRestore && x.SupersededBy is not null);
        if (superseded > 0) DeploymentInfo.Text += $"   ·   {superseded} file(s) were deployed again later and are not ticked";
        UpdateSummary();
    }

    IEnumerable<RestoreChoice> Visible => _view.Cast<RestoreChoice>();
    List<RestoreChoice> Selected => _rows.Where(x => x.IsSelected && x.CanRestore).ToList();

    void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName is nameof(RestoreChoice.IsSelected) or nameof(RestoreChoice.State)) UpdateSummary(); }
    void FilterBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => _view.Refresh();

    // The selection buttons act on the rows the filter shows, so "filter, then Select All" picks a subset.
    void SelectAll_Click(object sender, RoutedEventArgs e) { foreach (var x in Visible) x.IsSelected = x.CanRestore; }
    void SelectNone_Click(object sender, RoutedEventArgs e) { foreach (var x in Visible) x.IsSelected = false; }
    void SelectProblems_Click(object sender, RoutedEventArgs e) { foreach (var x in Visible) x.IsSelected = x.State is RestoreChoiceState.Failed or RestoreChoiceState.Skipped; }

    void UpdateSummary()
    {
        var selected = Selected; var fromBackup = selected.Count(x => x.Item.Existed && x.Item.BackupPath is not null);
        var restored = _rows.Count(x => x.State == RestoreChoiceState.Restored);
        SelectionSummary.Text = $"Selected {selected.Count} file(s): {fromBackup} restored from backup, {selected.Count - fromBackup} new file(s) removed."
            + $"   Already restored: {restored} of {_rows.Count}.";
        RestoreButton.IsEnabled = !_busy && selected.Count > 0;
    }

    async void Restore_Click(object sender, RoutedEventArgs e)
    {
        var selected = Selected; if (selected.Count == 0) return;
        var fromBackup = selected.Count(x => x.Item.Existed && x.Item.BackupPath is not null);
        var force = ForceBox.IsChecked == true;
        var confirm = $"Put the selected files back the way they were before the deployment of {_point.StartTime:yyyy-MM-dd HH:mm:ss}?\n\n"
            + $"Files restored from their backup ZIP: {fromBackup}\n"
            + $"Files added by that deployment and removed again: {selected.Count - fromBackup}\n\n"
            + (force ? "Files that changed after the deployment WILL be replaced or deleted too; those changes will be lost.\n\n"
                     : "A file that changed after the deployment is skipped and left as it is.\n\n")
            + "Folders the deployment created are removed only if they are empty afterwards. Backup ZIP files are kept. Continue?";
        if (MessageBox.Show(confirm, "Confirm Restore", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        SetBusy(true); ProgressText.Text = "Restoring...";
        try
        {
            var progress = new Progress<(int done, string file)>(x => ProgressText.Text = $"Restoring {x.done} / {selected.Count}: {x.file}");
            var result = await _restorer.RestoreAsync(_point, selected.Select(x => x.Item), force, progress);
            Apply(result);
            ProgressText.Text = $"Done: {result.RestoredFromBackup} restored from backup, {result.RemovedNewFiles} removed, {result.SkippedChanged.Count} skipped as changed, {result.Errors - result.SkippedChanged.Count} other error(s).";
            _restored(result);
        }
        catch (Exception ex)
        {
            ProgressText.Text = "Restore failed.";
            MessageBox.Show(ex.Message, "Restore failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { SetBusy(false); }
    }

    /// <summary>Reads each row's outcome back from the restore point and the result, which the service keeps authoritative.</summary>
    void Apply(RestoreResult result)
    {
        var done = new HashSet<string>(_point.RestoredItems, StringComparer.OrdinalIgnoreCase);
        var skipped = new HashSet<string>(result.SkippedChanged, StringComparer.OrdinalIgnoreCase);
        var errors = result.ErrorDetails.GroupBy(x => x.File, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last().Error, StringComparer.OrdinalIgnoreCase);
        foreach (var row in _rows)
        {
            // Restored, also when it was put back through another window meanwhile; never ticked again.
            if (done.Contains(row.Item.Destination)) { row.State = RestoreChoiceState.Restored; row.LastError = null; row.IsSelected = false; }
            else if (skipped.Contains(row.RelativePath)) { row.State = RestoreChoiceState.Skipped; row.LastError = "Changed since the deployment; tick the option below to restore it anyway"; }
            else if (errors.TryGetValue(row.RelativePath, out var error)) { row.State = RestoreChoiceState.Failed; row.LastError = error; }
        }
    }

    void SetBusy(bool busy)
    {
        _busy = busy; ItemsGrid.IsEnabled = Toolbar.IsEnabled = ForceBox.IsEnabled = CloseButton.IsEnabled = !busy;
        UpdateSummary();
    }

    // Closing mid-restore would hide which files were already put back, so it waits for the run to finish.
    void Window_Closing(object? sender, CancelEventArgs e) => e.Cancel = _busy;
    void Close_Click(object sender, RoutedEventArgs e) => Close();
}
