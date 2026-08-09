using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using AutoDeployFilePortable.Models;
using AutoDeployFilePortable.Services;
namespace AutoDeployFilePortable.ViewModels;
public sealed class MainViewModel : INotifyPropertyChanged
{
    readonly FileScanner _scanner = new(); readonly DeployService _deployer = new(new BackupService(new ZipService()));
    readonly TargetProfileService _targetProfiles = new();
    string _sourceFolder = "", _targetFolder = "", _targetName = "", _targetSearchText = "", _status = "Choose a source and target folder.", _currentFile = "", _progressText = "0 / 0 files", _backupText = "Backups: 0", _errorText = "Errors: 0"; TargetProfile? _selectedTarget; double _progress; bool _dryRun, _isBusy;
    public ObservableCollection<DeployFile> Files { get; } = [];
    public ObservableCollection<TargetProfile> SavedTargets { get; } = [];
    public ICollectionView SavedTargetsView { get; }
    public string SourceFolder { get => _sourceFolder; set { _sourceFolder = value; Changed(); } }
    public string TargetFolder { get => _targetFolder; set { _targetFolder = value; Changed(); UpdateAnalysis(); } }
    public string TargetName { get => _targetName; set { _targetName = value; Changed(); } }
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
    public bool IsBusy { get => _isBusy; set { _isBusy = value; Changed(); CommandManager.InvalidateRequerySuggested(); } }
    public ICommand BrowseSourceCommand { get; } public ICommand BrowseTargetCommand { get; } public ICommand SaveTargetCommand { get; } public ICommand DeleteTargetCommand { get; } public ICommand DeployCommand { get; } public ICommand ClearCommand { get; } public ICommand ExitCommand { get; }
    public MainViewModel()
    {
        BrowseSourceCommand = new RelayCommand(async _ => await BrowseAsync(true), _ => !IsBusy); BrowseTargetCommand = new RelayCommand(async _ => await BrowseAsync(false), _ => !IsBusy);
        SaveTargetCommand = new RelayCommand(_ => SaveTarget(), _ => !IsBusy); DeleteTargetCommand = new RelayCommand(_ => DeleteTarget(), _ => !IsBusy && SelectedTarget is not null);
        DeployCommand = new RelayCommand(async _ => await DeployAsync(), _ => !IsBusy); ClearCommand = new RelayCommand(_ => Clear(), _ => !IsBusy); ExitCommand = new RelayCommand(_ => Exit());
        foreach (var profile in _targetProfiles.Load().OrderBy(x => x.Name)) SavedTargets.Add(profile);
        SavedTargetsView = CollectionViewSource.GetDefaultView(SavedTargets);
        SavedTargetsView.Filter = item => item is TargetProfile profile && (string.IsNullOrWhiteSpace(TargetSearchText) || profile.Name.Contains(TargetSearchText, StringComparison.OrdinalIgnoreCase) || profile.Path.Contains(TargetSearchText, StringComparison.OrdinalIgnoreCase));
    }
    async Task BrowseAsync(bool source)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = source ? "Choose source folder" : "Choose target folder", UseDescriptionForTitle = true };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return; if (source) await LoadSourceAsync(dialog.SelectedPath); else TargetFolder = dialog.SelectedPath;
    }
    public async Task HandleDropAsync(System.Windows.IDataObject data)
    {
        if (!data.GetDataPresent(System.Windows.DataFormats.FileDrop)) return; var paths = (string[])data.GetData(System.Windows.DataFormats.FileDrop)!;
        if (paths.Length != 1 || !Directory.Exists(paths[0])) { MessageBox.Show("Please drop a folder instead of a file.", "AutoDeployFile Portable", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        await LoadSourceAsync(paths[0]);
    }
    public async Task LoadSourceAsync(string folder)
    {
        try { IsBusy = true; Status = "Scanning source folder…"; var entries = await _scanner.ScanAsync(folder); SourceFolder = folder; Files.Clear(); foreach (var entry in entries) Files.Add(entry); Status = $"Ready: {Files.Count:N0} file(s) found."; UpdateAnalysis(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Unable to scan source", MessageBoxButton.OK, MessageBoxImage.Error); Status = "Scan failed."; }
        finally { IsBusy = false; }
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
        if (MessageBox.Show($"Delete saved target '{SelectedTarget.Name}'?", "Saved Targets", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        SavedTargets.Remove(SelectedTarget); _targetProfiles.Save(SavedTargets); SavedTargetsView.Refresh(); SelectedTarget = null; TargetName = ""; Status = "Saved target deleted.";
    }
    public void ResetTargetSearch() => TargetSearchText = "";
    async Task DeployAsync()
    {
        if (!Directory.Exists(SourceFolder)) { MessageBox.Show("Select a valid source folder.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (string.IsNullOrWhiteSpace(TargetFolder)) { MessageBox.Show("Select a target folder.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var selected = Files.Where(f => f.IsSelected).ToList(); if (selected.Count == 0) { MessageBox.Show("Select at least one file.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        UpdateAnalysis(); var existing = selected.Count(f => f.Exists); var newFiles = selected.Count - existing;
        var confirm = $"Source:\n{SourceFolder}\n\nTarget:\n{TargetFolder}\n\nTotal Files: {selected.Count}\nNew Files: {newFiles}\nExisting Files: {existing}\nFiles Requiring Backup: {existing}\n\nAre you sure you want to deploy?";
        if (MessageBox.Show(confirm, "Confirm Deployment", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            IsBusy = true; Progress = 0; Status = DryRun ? "Analyzing dry run…" : "Deploying…";
            var p = new Progress<(int done, DeployFile file, int backups, int errors)>(x => { Progress = selected.Count == 0 ? 0 : x.done * 100d / selected.Count; ProgressText = $"{x.done} / {selected.Count} files"; CurrentFile = x.file.RelativePath; BackupText = $"Backups: {x.backups}"; ErrorText = $"Errors: {x.errors}"; });
            var result = await _deployer.DeployAsync(Files, TargetFolder, new DeployOptions { DryRun = DryRun }, p, sourceRoot: SourceFolder); if (DryRun) { Progress = 100; ProgressText = $"{result.Total} / {result.Total} files"; BackupText = $"Would backup: {result.ExistingFiles}"; Status = "Dry run completed; no files were modified."; }
            else { Progress = 100; Status = result.Errors == 0 ? "Deployment completed successfully." : "Deployment completed with errors."; }
            // Do not use a nested modal dispatcher here. A normal owned window keeps the
            // main UI responsive and always lets Windows paint the final result first.
            IsBusy = false;
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var resultWindow = new Views.DeployResultWindow(result, TargetFolder, Clear)
                {
                    Owner = Application.Current.MainWindow
                };
                resultWindow.Show();
                resultWindow.Activate();
            });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Deployment failed", MessageBoxButton.OK, MessageBoxImage.Error); Status = "Deployment failed."; }
        finally { IsBusy = false; }
    }
    void Clear() { SourceFolder = ""; TargetFolder = ""; TargetName = ""; SelectedTarget = null; Files.Clear(); Progress = 0; ProgressText = "0 / 0 files"; CurrentFile = ""; BackupText = "Backups: 0"; ErrorText = "Errors: 0"; Status = "Choose a source and target folder."; DryRun = false; }
    void Exit() { if (IsBusy && MessageBox.Show("Deployment is currently running.\nAre you sure you want to exit?", "Confirm exit", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return; Application.Current.Shutdown(); }
    public event PropertyChangedEventHandler? PropertyChanged; void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
    sealed class RelayCommand(Action<object?> execute, Predicate<object?>? can = null) : ICommand { public bool CanExecute(object? p) => can?.Invoke(p) ?? true; public void Execute(object? p) => execute(p); public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; } }
}
