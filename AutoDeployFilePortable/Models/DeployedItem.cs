namespace AutoDeployFilePortable.Models;

/// <summary>
/// One file that was actually written to the target, together with what it takes to put the target
/// back the way it was: the backup archive for a file that already existed, or nothing for a file
/// that is new and therefore has to be removed instead. <see cref="DeployedHash"/> is the SHA-256 of
/// the content this deployment wrote, so a restore can tell whether the file has changed since.
/// </summary>
public sealed record DeployedItem(string RelativePath, string Destination, bool Existed, string? BackupPath, string? DeployedHash = null);
