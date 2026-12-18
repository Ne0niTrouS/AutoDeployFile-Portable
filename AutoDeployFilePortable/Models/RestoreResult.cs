namespace AutoDeployFilePortable.Models;
public sealed class RestoreResult
{
    public int Total { get; set; } public int RestoredFromBackup { get; set; } public int RemovedNewFiles { get; set; }
    public List<(string File, string Error)> ErrorDetails { get; } = []; public int Errors => ErrorDetails.Count;
    public List<string> RestoredFiles { get; } = []; public List<string> RemovedFiles { get; } = []; public List<string> RemovedDirectories { get; } = [];
    public List<string> SkippedChanged { get; } = [];
    public string? LogPath { get; set; }
}
