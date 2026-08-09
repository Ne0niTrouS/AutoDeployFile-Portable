namespace AutoDeployFilePortable.Services;
public sealed class BackupService(ZipService zip) { public Task<string> BackupAsync(string target, DateTime time, CancellationToken ct = default) => zip.CreateBackupAsync(target, time, ct); }
