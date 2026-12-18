using System.ComponentModel;
using System.Runtime.CompilerServices;
using AutoDeployFilePortable.Models;
namespace AutoDeployFilePortable.Views;

/// <summary>Where one file of a restore point stands, as shown in the restore picker.</summary>
public enum RestoreChoiceState
{
    /// <summary>Still as the deployment left it.</summary>
    Pending,
    /// <summary>Put back; recorded in the restore point, so it can never be undone twice.</summary>
    Restored,
    /// <summary>The last attempt failed; it can be ticked and tried again.</summary>
    Failed,
    /// <summary>Left alone because it changed after the deployment; it can be tried again with force.</summary>
    Skipped
}

/// <summary>One row of the restore picker: a deployed file plus whether it is ticked and how its last restore went.</summary>
public sealed class RestoreChoice(DeployedItem item, bool restored, DateTime? supersededBy) : INotifyPropertyChanged
{
    RestoreChoiceState _state = restored ? RestoreChoiceState.Restored : RestoreChoiceState.Pending;
    bool _isSelected; string? _lastError;
    public DeployedItem Item { get; } = item;
    public DateTime? SupersededBy { get; } = supersededBy;
    public string RelativePath => Item.RelativePath;
    public string ActionText => Item.Existed ? "Restore from backup" : "Remove new file";
    public string BackupName => Item.BackupPath is null ? "—" : Path.GetFileName(Item.BackupPath);

    public RestoreChoiceState State { get => _state; set { _state = value; Changed(); Changed(nameof(CanRestore)); } }
    public bool CanRestore => _state != RestoreChoiceState.Restored;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; Changed(); } }
    public string? LastError { get => _lastError; set { _lastError = value; Changed(); Changed(nameof(Note)); } }
    public string? Note => _lastError ?? (SupersededBy is { } t && CanRestore ? $"Deployed again later ({t:yyyy-MM-dd HH:mm})" : null);

    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
}
