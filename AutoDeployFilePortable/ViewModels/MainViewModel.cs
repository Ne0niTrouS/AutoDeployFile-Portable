using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using AutoDeployFilePortable.Models;
using AutoDeployFilePortable.Services;
namespace AutoDeployFilePortable.ViewModels;
public sealed class MainViewModel : INotifyPropertyChanged
{
    readonly FileScanner _scanner = new();
    // One restore point store shared by deploy, automatic restore and the history window, so all three see the same files.
    readonly RestorePointService _restorePoints = new(); readonly RestoreService _restorer; readonly DeployService _deployer;
    readonly TargetProfileService _targetProfiles = new();
    CancellationTokenSource? _cancellation;
    string _sourceFolder = "", _targetFolder = "", _targetName = "", _targetSearchText = "", _status = "Choose a source and target folder.", _currentFile = "", _progressText = "0 / 0 files", _backupText = "Backups: 0", _errorText = "Errors: 0"; TargetProfile? _selectedTarget; double _progress; bool _dryRun, _autoRestore, _isBusy, _checkedInterrupted; SourceMode _mode = SourceMode.Folder;
    public ObservableCollection<DeployFile> Files { get; } = [];
    public ObservableCollection<TargetProfile> SavedTargets { get; } = [];
    public ICollectionView SavedTargetsView { get; }
    public string SourceFolder { get => _sourceFolder; set { _sourceFolder = value; Changed(); } }
    public string TargetFolder { get => _targetFolder; set { _targetFolder = value; Changed(); UpdateAnalysis(); } }
    public string TargetName { get => _targetName; set { _targetName = value; Changed(); } }

    /// <summary>Folder mode is the default. Switching modes clears the list because a relative path means something different in each mode.</summary>
    public SourceMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            // Changing modes while work is running would swap the file list out from under it.
            if (_isBusy) { Changed(nameof(IsFolderMode)); Changed(nameof(IsFileMode)); return; }
            _mode = value; SourceFolder = ""; Files.Clear();
            Changed(); Changed(nameof(IsFolderMode)); Changed(nameof(IsFileMode)); Changed(nameof(SourceLabel)); Changed(nameof(DropHint)); Changed(nameof(DropSubHint)); Changed(nameof(BrowseSourceText));
            Status = value == SourceMode.Folder ? "Folder mode: drop one folder to deploy its full tree." : "File mode: drop one or more files to deploy them into the target root.";
        }
    }
    public bool IsFolderMode { get => Mode == SourceMode.Folder; set { if (value) Mode = SourceMode.Folder; } }
    public bool IsFileMode { get => Mode == SourceMode.File; set { if (value) Mode = SourceMode.File; } }
    public string SourceLabel => Mode == SourceMode.Folder ? "Source Folder" : "Source Files";
    public string BrowseSourceText => Mode == SourceMode.Folder ? "Browse Folder" : "Browse Files";
    public string DropHint => Mode == SourceMode.Folder ? "Drag & Drop Folder Here" : "Drag & Drop Files Here";
    public string DropSubHint => Mode == SourceMode.Folder ? "Drop one folder anywhere on this window; every file keeps its relative path" : "Drop any number of files anywhere on this window; each one deploys into the target root";

    public string TargetSearchText
    {
        get => _targetSearchText;
        set { _targetSearchText = value; Changed(); SavedTargetsView.Refresh(); }
    }
    public TargetProfile? SelectedTarget
    {
        get => _selectedTarget;
        set { _selectedTarget = value; Changed(); if (value is not null) { TargetName = value.Name; TargetFolder = value.Path; Status = $"Selected saved target: {value.Name}"; } }
    }
    public string Status { get => _status; set { _status = value; Changed(); } }
    public string CurrentFile { get => _currentFile; set { _currentFile = value; Changed(); } }
    public string ProgressText { get => _progressText; set { _progressText = value; Changed(); } }
    public string BackupText { get => _backupText; set { _backupText = value; Changed(); } }
    public string ErrorText { get => _errorText; set { _errorText = value; Changed(); } }
    public double Progress { get => _progress; set { _progress = value; Changed(); } }
    public bool DryRun { get => _dryRun; set { _dryRun = value; Changed(); } }
    /// <summary>Undo the files a deployment wrote as soon as it ends with an error. Off by default, so a deployment behaves exactly as before unless this is ticked.</summary>
    public bool AutoRestoreOnError { get => _autoRestore; set { _autoRestore = value; Changed(); } }
    public bool IsBusy { get => _isBusy; set { _isBusy = value; Changed(); CommandManager.InvalidateRequerySuggested(); } }
    public ICommand BrowseSourceCommand { get; } public ICommand BrowseTargetCommand { get; } public ICommand SaveTargetCommand { get; } public ICommand DeleteTargetCommand { get; } public ICommand DeployCommand { get; } public ICommand CancelCommand { get; } public ICommand ClearCommand { get; } public ICommand ExitCommand { get; } public ICommand RestoreHistoryCommand { get; }
    public MainViewModel()
    {
        _restorer = new RestoreService(new ZipService(), _restorePoints); _deployer = new DeployService(new BackupService(new ZipService()), _restorePoints, _restorer);
        RestoreHistoryCommand = new RelayCommand(_ => ShowRestoreHistory(), _ => !IsBusy);
        BrowseSourceCommand = new RelayCommand(async _ => await BrowseAsync(true), _ => !IsBusy); BrowseTargetCommand = new RelayCommand(async _ => await BrowseAsync(false), _ => !IsBusy);
        SaveTargetCommand = new RelayCommand(_ => SaveTarget(), _ => !IsBusy); DeleteTargetCommand = new RelayCommand(_ => DeleteTarget(), _ => !IsBusy && SelectedTarget is not null);
        DeployCommand = new RelayCommand(async _ => await DeployAsync(), _ => !IsBusy); CancelCommand = new RelayCommand(_ => Cancel(), _ => IsBusy && _cancellation is { IsCancellationRequested: false });
        ClearCommand = new RelayCommand(_ => Clear(), _ => !IsBusy); ExitCommand = new RelayCommand(_ => Exit());
        foreach (var profile in _targetProfiles.Load().OrderBy(x => x.Name)) SavedTargets.Add(profile);
        SavedTargetsView = CollectionViewSource.GetDefaultView(SavedTargets);
        SavedTargetsView.Filter = item => item is TargetProfile profile && (string.IsNullOrWhiteSpace(TargetSearchText) || profile.Name.Contains(TargetSearchText, StringComparison.OrdinalIgnoreCase) || profile.Path.Contains(TargetSearchText, StringComparison.OrdinalIgnoreCase));
    }
    async Task BrowseAsync(bool source)
    {
        if (!source)
        {
            using var targetDialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose target folder", UseDescriptionForTitle = true };
            if (targetDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) TargetFolder = targetDialog.SelectedPath;
            return;
        }
        if (Mode == SourceMode.File)
        {
            var fileDialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose source files", Multiselect = true, CheckFileExists = true };
            if (fileDialog.ShowDialog() == true) await LoadFilesAsync(fileDialog.FileNames);
            return;
        }
        using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose source folder", UseDescriptionForTitle = true };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) await LoadSourceAsync(dialog.SelectedPath);
    }
    /// <summary>
    /// Accepts the paths the window pulled out of the shell WM_DROPFILES message. The application runs
    /// elevated and so cannot take part in OLE drag-and-drop, which is why no element accepts drops itself.
    /// </summary>
    public async Task HandlePathsAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        if (Mode == SourceMode.File)
        {
            if (paths.Any(Directory.Exists)) { MessageBox.Show("File mode accepts files only.\nSwitch to Folder mode to deploy a whole folder.", "AutoDeployFile Portable", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var dropped = paths.Where(File.Exists).ToArray();
            if (dropped.Length == 0) { MessageBox.Show("No readable files were dropped.", "AutoDeployFile Portable", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            await LoadFilesAsync(dropped); return;
        }
        if (paths.Count != 1 || !Directory.Exists(paths[0])) { MessageBox.Show("Folder mode accepts exactly one folder.\nSwitch to File mode to deploy loose files.", "AutoDeployFile Portable", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        await LoadSourceAsync(paths[0]);
    }
    public async Task LoadSourceAsync(string folder)
    {
        Mode = SourceMode.Folder;
        using var scan = new CancellationTokenSource();
        try
        {
            IsBusy = true; _cancellation = scan; CommandManager.InvalidateRequerySuggested();
            Status = "Scanning source folder...";
            var entries = await _scanner.ScanAsync(folder, scan.Token);
            SourceFolder = folder; Files.Clear(); foreach (var entry in entries) Files.Add(entry);
            Status = $"Ready: {Files.Count:N0} file(s) found."; UpdateAnalysis();
        }
        catch (OperationCanceledException) { Status = "Scan cancelled."; }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Unable to scan source", MessageBoxButton.OK, MessageBoxImage.Error); Status = "Scan failed."; }
        finally { _cancellation = null; IsBusy = false; }
    }

    /// <summary>File mode: every dropped or browsed file deploys straight into the target root, so no source tree is involved.</summary>
    public async Task LoadFilesAsync(IReadOnlyCollection<string> paths)
    {
        Mode = SourceMode.File;
        using var scan = new CancellationTokenSource();
        try
        {
            IsBusy = true; _cancellation = scan; CommandManager.InvalidateRequerySuggested();
            Status = "Reading selected files...";
            var scanned = await _scanner.ScanFilesAsync(paths, scan.Token);
            Files.Clear(); foreach (var entry in scanned.Files) Files.Add(entry);
            var roots = scanned.Files.Select(f => Path.GetDirectoryName(f.SourcePath)!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            SourceFolder = roots.Count == 1 ? roots[0] : $"{scanned.Files.Count} file(s) from {roots.Count} folder(s)";
            var duplicates = scanned.Duplicates.Distinct().ToList();
            Status = duplicates.Count == 0 ? $"Ready: {Files.Count:N0} file(s) selected." : $"Ready: {Files.Count:N0} file(s) selected. Skipped duplicate name(s): {string.Join(", ", duplicates)}.";
            if (duplicates.Count > 0) MessageBox.Show($"These file names appeared more than once and would deploy to the same destination, so only the first of each was kept:\n\n{string.Join(Environment.NewLine, duplicates)}", "Duplicate file names", MessageBoxButton.OK, MessageBoxImage.Warning);
            UpdateAnalysis();
        }
        catch (OperationCanceledException) { Status = "Selection cancelled."; }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Unable to read selected files", MessageBoxButton.OK, MessageBoxImage.Error); Status = "Selection failed."; }
        finally { _cancellation = null; IsBusy = false; }
    }
    void UpdateAnalysis()
    {
        if (string.IsNullOrWhiteSpace(TargetFolder)) return;
        foreach (var f in Files) { f.Destination = Path.Combine(TargetFolder, f.RelativePath); f.Exists = File.Exists(f.Destination); f.Action = f.Exists ? "Backup + Deploy" : "Deploy"; f.Status = f.Exists ? "Backup Required" : "New"; }
    }
    void SaveTarget()
    {
        var name = TargetName.Trim(); var path = TargetFolder.Trim();
        if (string.IsNullOrWhiteSpace(name)) { MessageBox.Show("Enter a name for this target.", "Saved Targets", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (string.IsNullOrWhiteSpace(path)) { MessageBox.Show("Enter or browse to a target folder path first.", "Saved Targets", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        try
        {
            var existing = SavedTargets.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing is null) { existing = new TargetProfile { Name = name, Path = path }; SavedTargets.Add(existing); }
            else existing.Path = path;
            _targetProfiles.Save(SavedTargets); SavedTargetsView.Refresh(); SelectedTarget = existing; Status = $"Saved target: {name}";
        }
        catch (Exception ex) { MessageBox.Show($"Could not save target.\n\n{ex.Message}", "Saved Targets", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    void DeleteTarget()
    {
        if (SelectedTarget is null) return;
        if (MessageBox.Show($"Delete saved target: {SelectedTarget.Name}?", "Saved Targets", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        SavedTargets.Remove(SelectedTarget); _targetProfiles.Save(SavedTargets); SavedTargetsView.Refresh(); SelectedTarget = null; TargetName = ""; Status = "Saved target deleted.";
    }
    public void ResetTargetSearch() => TargetSearchText = "";

    /// <summary>
    /// Requests a stop. The running deployment stops on a whole-file boundary: the file in flight is
    /// either finished or its staged copy is discarded, so no target file is ever left half written.
    /// </summary>
    void Cancel()
    {
        if (_cancellation is not { IsCancellationRequested: false }) return;
        Status = "Cancelling..."; _cancellation.Cancel(); CommandManager.InvalidateRequerySuggested();
    }
    async Task DeployAsync()
    {
        if (Mode == SourceMode.Folder && !Directory.Exists(SourceFolder)) { MessageBox.Show("Select a valid source folder.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (Files.Count == 0) { MessageBox.Show(Mode == SourceMode.Folder ? "Select a valid source folder." : "Select at least one source file.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (string.IsNullOrWhiteSpace(TargetFolder)) { MessageBox.Show("Select a target folder.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var selected = Files.Where(f => f.IsSelected).ToList(); if (selected.Count == 0) { MessageBox.Show("Select at least one file.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var missing = selected.FirstOrDefault(f => !File.Exists(f.SourcePath)); if (missing is not null) { MessageBox.Show($"A source file no longer exists:\n\n{missing.SourcePath}", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        // Re-check collisions against the target immediately before asking, so the confirmation always
        // reflects the target as it is right now and names every file that will be archived first.
        UpdateAnalysis(); var collisions = selected.Where(f => f.Exists).ToList(); var existing = collisions.Count; var newFiles = selected.Count - existing;
        var modeText = Mode == SourceMode.Folder ? "Folder (full relative tree)" : "File (flat into the target root)";
        const int listLimit = 15;
        var collisionText = existing == 0
            ? "\n\nNo file of the same name exists in the target; nothing will be overwritten."
            : $"\n\nThese {existing} file(s) already exist in the target and will be compressed into a ZIP backup before they are replaced:\n"
              + string.Join(Environment.NewLine, collisions.Take(listLimit).Select(f => "  " + f.RelativePath))
              + (existing > listLimit ? $"{Environment.NewLine}  ...and {existing - listLimit} more" : "");
        var confirm = $"Mode:\n{modeText}\n\nSource:\n{SourceFolder}\n\nTarget:\n{TargetFolder}\n\nTotal Files: {selected.Count}\nNew Files: {newFiles}\nExisting Files: {existing}\nFiles Requiring Backup: {existing}{collisionText}\n\nAre you sure you want to deploy?";
        if (MessageBox.Show(confirm, "Confirm Deployment", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        using var deployment = new CancellationTokenSource();
        try
        {
            _cancellation = deployment; IsBusy = true; Progress = 0; Status = DryRun ? "Analyzing dry run..." : "Deploying...";
            var p = new Progress<(int done, DeployFile file, int backups, int errors)>(x => { Progress = selected.Count == 0 ? 0 : x.done * 100d / selected.Count; ProgressText = $"{x.done} / {selected.Count} files"; CurrentFile = x.file.RelativePath; BackupText = $"Backups: {x.backups}"; ErrorText = $"Errors: {x.errors}"; });
            var sourceDescription = Mode == SourceMode.Folder ? SourceFolder : $"File mode: {selected.Count} file(s) from {SourceFolder}";
            var result = await _deployer.DeployAsync(Files, TargetFolder, new DeployOptions { DryRun = DryRun, AutoRestoreOnError = AutoRestoreOnError }, p, deployment.Token, sourceDescription);
            if (result.Cancelled) Status = $"Deployment cancelled. {result.Successful} of {result.Total} file(s) were deployed.";
            else if (DryRun) { Progress = 100; ProgressText = $"{result.Total} / {result.Total} files"; BackupText = $"Would backup: {result.ExistingFiles}"; Status = "Dry run completed; no files were modified."; }
            else if (result.AutoRestore is { } auto) { Progress = 100; Status = auto.Errors == 0 ? "Deployment failed; the target was restored automatically." : $"Deployment failed; automatic restore finished with {auto.Errors} error(s)."; }
            else { Progress = 100; Status = result.Errors == 0 ? "Deployment completed successfully." : "Deployment completed with errors."; }
            // Do not use a nested modal dispatcher here. A normal owned window keeps the
            // main UI responsive and always lets Windows paint the final result first.
            IsBusy = false;
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var resultWindow = new Views.DeployResultWindow(result, TargetFolder, Clear, _restorer)
                {
                    Owner = Application.Current.MainWindow
                };
                resultWindow.Show();
                resultWindow.Activate();
            });
        }
        catch (OperationCanceledException) { Status = "Deployment cancelled before any file was processed."; }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Deployment failed", MessageBoxButton.OK, MessageBoxImage.Error); Status = "Deployment failed."; }
        finally { _cancellation = null; IsBusy = false; }
    }
    void ShowRestoreHistory()
    {
        var window = new Views.RestoreHistoryWindow(_restorePoints, _restorer) { Owner = Application.Current.MainWindow };
        window.ShowDialog();
        UpdateAnalysis();
    }

    /// <summary>
    /// Called once the main window is shown. A restore point still marked Running belongs to a deployment
    /// whose process stopped without finishing (crash, forced close, power loss), so the target may be
    /// half deployed. The user is told and offered the restore history straight away.
    /// </summary>
    public void CheckInterruptedDeployments()
    {
        if (_checkedInterrupted) return; _checkedInterrupted = true;
        List<DeployManifest> interrupted;
        try { interrupted = _restorePoints.MarkInterrupted(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        if (interrupted.Count == 0) return;
        var list = string.Join(Environment.NewLine, interrupted.Take(5).Select(m => $"  {m.StartTime:yyyy-MM-dd HH:mm:ss}  {m.Target}  ({m.Items.Count} file(s) written)"));
        var text = $"{interrupted.Count} deployment(s) stopped before finishing, so the target may be partly deployed:\n\n{list}\n\nOpen Restore History to put the target back?";
        if (MessageBox.Show(text, "Interrupted deployment", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes) ShowRestoreHistory();
    }
    void Clear() { Mode = SourceMode.Folder; SourceFolder = ""; TargetFolder = ""; TargetName = ""; SelectedTarget = null; Files.Clear(); Progress = 0; ProgressText = "0 / 0 files"; CurrentFile = ""; BackupText = "Backups: 0"; ErrorText = "Errors: 0"; Status = "Choose a source and target folder."; DryRun = false; }
    void Exit() { if (IsBusy && MessageBox.Show("Deployment is currently running.\nAre you sure you want to exit?", "Confirm exit", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return; Application.Current.Shutdown(); }
    public event PropertyChangedEventHandler? PropertyChanged; void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
    sealed class RelayCommand(Action<object?> execute, Predicate<object?>? can = null) : ICommand { public bool CanExecute(object? p) => can?.Invoke(p) ?? true; public void Execute(object? p) => execute(p); public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; } }
}
