namespace AutoDeployFilePortable.Models;

/// <summary>Where a deployment's restore point stands. Running means the process never wrote a final status.</summary>
public enum DeployManifestStatus { Running, Completed, CompletedWithErrors, Cancelled, Interrupted }

/// <summary>
/// A restore point saved to disk beside the deployment log. It is written before the first file is
/// touched and rewritten after every file, so a deployment can still be undone after the result window
/// is closed, after the application is restarted, or after a crash or power loss part way through.
/// </summary>
public sealed class DeployManifest
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? ManifestPath { get; set; }
    public string? LogPath { get; set; }
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public DateTime StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    public DeployManifestStatus Status { get; set; } = DeployManifestStatus.Running;
    public int Total { get; set; }
    public int Errors { get; set; }
    /// <summary>Every file this deployment actually wrote, in the order it was written.</summary>
    public List<DeployedItem> Items { get; set; } = [];
    /// <summary>Folders that did not exist before this deployment.</summary>
    public List<string> DirectoriesCreated { get; set; } = [];
    /// <summary>Destinations already put back, so a restore that stopped part way can be run again safely.</summary>
    public List<string> RestoredItems { get; set; } = [];
    public DateTime? RestoredAt { get; set; }
    public string? RestoreLogPath { get; set; }

    public bool IsRestored => RestoredAt is not null;
    public bool CanRestore => !IsRestored && Items.Count > 0;
    public string StatusText => IsRestored ? $"Restored {RestoredAt:yyyy-MM-dd HH:mm}" : Status switch
    {
        DeployManifestStatus.Completed => "Success",
        DeployManifestStatus.CompletedWithErrors => "Completed with errors",
        DeployManifestStatus.Cancelled => "Cancelled",
        DeployManifestStatus.Interrupted => "Interrupted",
        _ => "Running"
    };
}
