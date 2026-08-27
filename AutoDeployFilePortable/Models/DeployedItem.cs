namespace AutoDeployFilePortable.Models;

/// <summary>
/// One file that was actually written to the target, together with what it takes to put the target
/// back the way it was: the backup archive for a file that already existed, or nothing for a file
/// that is new and therefore has to be removed instead.
/// </summary>
public sealed record DeployedItem(string RelativePath, string Destination, bool Existed, string? BackupPath);
