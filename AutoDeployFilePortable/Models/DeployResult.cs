namespace AutoDeployFilePortable.Models;
public sealed class DeployResult
{
    public int Total { get; set; } public int Successful { get; set; } public int NewFiles { get; set; }
    public int ExistingFiles { get; set; } public int Backups { get; set; } public int Errors => ErrorDetails.Count;
    public bool DryRun { get; set; } public List<string> DeployedFiles { get; } = []; public List<string> BackupFiles { get; } = [];
    public List<(string File, string Error)> ErrorDetails { get; } = []; public List<string> DirectoriesToCreate { get; } = [];
    public string? LogPath { get; set; }
}
