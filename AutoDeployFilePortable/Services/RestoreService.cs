using AutoDeployFilePortable.Models;
namespace AutoDeployFilePortable.Services;

/// <summary>
/// Undoes a deployment that did not finish cleanly. Only files this deployment actually wrote are
/// touched: a file that already existed is expanded back out of its backup archive, and a file that
/// was new is removed. Backup archives are never deleted, so a restore can be repeated if needed.
/// </summary>
public sealed class RestoreService(ZipService zip)
{
    public async Task<RestoreResult> RestoreAsync(DeployResult deployment, IProgress<(int done, string file)>? progress = null, CancellationToken ct = default)
    {
        // Reverse order unwinds the target the way it was built.
        var items = Enumerable.Reverse(deployment.Restorable).ToList();
        var result = new RestoreResult { Total = items.Count };
        var start = DateTime.Now; using var log = new LoggingService(start, "Restore"); result.LogPath = log.Path;
        log.Write($"AutoDeployFile Portable — Restore{Environment.NewLine}Created by NeOniTrouS{Environment.NewLine}Start Time: {start:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}Deployment Log: {deployment.LogPath ?? "(not supplied)"}{Environment.NewLine}Files To Restore: {items.Count}");
        var done = 0;
        foreach (var item in items)
        {
            if (ct.IsCancellationRequested) { log.Write("CANCELLED"); break; }
            try
            {
                if (item.Existed && item.BackupPath is not null)
                {
                    if (!File.Exists(item.BackupPath)) throw new FileNotFoundException($"The backup archive is missing: {item.BackupPath}", item.BackupPath);
                    await zip.RestoreAsync(item.BackupPath, item.Destination, ct);
                    result.RestoredFromBackup++; result.RestoredFiles.Add(item.RelativePath); log.Write($"RESTORED {item.RelativePath} from {item.BackupPath}");
                }
                else
                {
                    if (File.Exists(item.Destination)) File.Delete(item.Destination);
                    result.RemovedNewFiles++; result.RemovedFiles.Add(item.RelativePath); log.Write($"REMOVED new file {item.Destination}");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
            { result.ErrorDetails.Add((item.RelativePath, ex.Message)); log.Write($"ERROR {item.RelativePath}: {ex.Message}"); }
            finally { done++; progress?.Report((done, item.RelativePath)); }
        }
        // Deepest first, and only when empty, so a folder that already held other files is never removed.
        foreach (var folder in deployment.DirectoriesToCreate.OrderByDescending(d => d.Length))
        {
            try
            {
                if (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).Any()) continue;
                Directory.Delete(folder); result.RemovedDirectories.Add(folder); log.Write($"REMOVED empty directory {folder}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.Write($"KEPT directory {folder}: {ex.Message}"); }
        }
        log.Write($"SUMMARY{Environment.NewLine}Files To Restore: {result.Total}{Environment.NewLine}Restored From Backup: {result.RestoredFromBackup}{Environment.NewLine}New Files Removed: {result.RemovedNewFiles}{Environment.NewLine}Empty Directories Removed: {result.RemovedDirectories.Count}{Environment.NewLine}Errors: {result.Errors}{Environment.NewLine}End Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}Duration: {DateTime.Now - start}{Environment.NewLine}Final Status: {(result.Errors == 0 ? "RESTORED" : "RESTORED WITH ERRORS")}");
        return result;
    }
}
