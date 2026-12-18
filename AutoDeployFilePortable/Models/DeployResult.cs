namespace AutoDeployFilePortable.Models;
public sealed class DeployResult
{
    public int Total { get; set; } public int Successful { get; set; } public int NewFiles { get; set; }
    public int ExistingFiles { get; set; } public int Backups { get; set; } public int Errors => ErrorDetails.Count;
    public bool DryRun { get; set; } public bool Cancelled { get; set; } public List<string> DeployedFiles { get; } = []; public List<string> BackupFiles { get; } = [];
    public List<(string File, string Error)> ErrorDetails { get; } = []; public List<string> DirectoriesToCreate { get; } = [];
    public int NotAttempted => Cancelled ? Total - Successful - Errors : 0;
    /// <summary>Everything this deployment actually wrote, in the order it was written, so it can be undone in reverse.</summary>
    public List<DeployedItem> Restorable { get; } = [];
    public string? LogPath { get; set; }
    /// <summary>The restore point saved to disk for this deployment; null for a dry run.</summary>
    public DeployManifest? RestorePoint { get; set; }
    /// <summary>Set when the deployment was undone automatically because it ended with errors.</summary>
    public RestoreResult? AutoRestore { get; set; }
}
