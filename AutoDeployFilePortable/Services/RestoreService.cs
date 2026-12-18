using AutoDeployFilePortable.Helpers;
using AutoDeployFilePortable.Models;
namespace AutoDeployFilePortable.Services;

/// <summary>
/// Undoes a deployment. Only files that deployment actually wrote are touched: a file that already
/// existed is expanded back out of its backup archive, and a file that was new is removed. Backup
/// archives are never deleted.
///
/// A restore can be run long after the deployment, from its restore point on disk, so each file is
/// first compared with the content the deployment wrote. A file that has changed since (edited by hand
/// or replaced by a later deployment) is skipped and reported rather than overwritten, so a restore
/// never destroys newer work. Restore newer deployments first to walk the target further back.
/// </summary>
public sealed class RestoreService(ZipService zip, RestorePointService? restorePoints = null)
{
    public Task<RestoreResult> RestoreAsync(DeployResult deployment, IProgress<(int done, string file)>? progress = null, CancellationToken ct = default)
        => RestoreAsync(deployment.RestorePoint ?? new DeployManifest { LogPath = deployment.LogPath, Items = [.. deployment.Restorable], DirectoriesCreated = [.. deployment.DirectoriesToCreate] }, progress, ct);

    public Task<RestoreResult> RestoreAsync(DeployManifest deployment, IProgress<(int done, string file)>? progress = null, CancellationToken ct = default)
        => RestoreAsync(deployment, deployment.Items, false, progress, ct);

    /// <summary>
    /// Restores only the chosen files of a deployment, always in reverse deployment order whatever order they
    /// were chosen in. With <paramref name="force"/>, a file that changed since the deployment is restored too
    /// instead of being skipped. The restore point stays open until every one of its files is back.
    /// </summary>
    public async Task<RestoreResult> RestoreAsync(DeployManifest deployment, IEnumerable<DeployedItem> selected, bool force = false, IProgress<(int done, string file)>? progress = null, CancellationToken ct = default)
    {
        var chosen = selected.ToHashSet();
        if (chosen.Any(x => !deployment.Items.Contains(x))) throw new ArgumentException("Every file to restore must belong to the deployment being restored.", nameof(selected));
        // Another copy of this restore point (the result window or the history window) may have put files back already.
        AdoptRestoredFromDisk(deployment);
        // Reverse order unwinds the target the way it was built. Files already put back by an earlier,
        // interrupted restore are left out, so running the restore again simply finishes the job.
        var done = new HashSet<string>(deployment.RestoredItems, StringComparer.OrdinalIgnoreCase);
        var items = Enumerable.Reverse(deployment.Items).Where(i => chosen.Contains(i) && !done.Contains(i.Destination)).ToList();
        var result = new RestoreResult { Total = items.Count };
        var start = DateTime.Now; using var log = new LoggingService(start, "Restore"); result.LogPath = log.Path;
        log.Write($"AutoDeployFile Portable — Restore{Environment.NewLine}Created by NeOniTrouS{Environment.NewLine}Start Time: {start:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}Target: {deployment.Target}{Environment.NewLine}Deployment Log: {deployment.LogPath ?? "(not supplied)"}{Environment.NewLine}Restore Point: {deployment.ManifestPath ?? "(in memory)"}{Environment.NewLine}Files To Restore: {items.Count} (selected {chosen.Count} of {deployment.Items.Count}){Environment.NewLine}Restore Changed Files: {force}");
        var count = 0;
        foreach (var item in items)
        {
            if (ct.IsCancellationRequested) { log.Write("CANCELLED"); break; }
            try
            {
                if (!force && item.DeployedHash is not null && File.Exists(item.Destination) && !string.Equals(await HashHelper.Sha256Async(item.Destination, ct), item.DeployedHash, StringComparison.OrdinalIgnoreCase))
                {
                    result.SkippedChanged.Add(item.RelativePath);
                    throw new InvalidOperationException("The file has changed since this deployment (edited, or replaced by a later deployment), so it was left as it is. Restore the later deployment first.");
                }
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
                deployment.RestoredItems.Add(item.Destination); SavePoint(deployment, log);
            }
            catch (OperationCanceledException) { log.Write("CANCELLED"); break; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or System.IO.InvalidDataException)
            { result.ErrorDetails.Add((item.RelativePath, ex.Message)); log.Write($"ERROR {item.RelativePath}: {ex.Message}"); }
            finally { count++; progress?.Report((count, item.RelativePath)); }
        }
        // Deepest first, and only when empty, so a folder that already held other files is never removed.
        foreach (var folder in deployment.DirectoriesCreated.OrderByDescending(d => d.Length))
        {
            try
            {
                if (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).Any()) continue;
                Directory.Delete(folder); result.RemovedDirectories.Add(folder); log.Write($"REMOVED empty directory {folder}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.Write($"KEPT directory {folder}: {ex.Message}"); }
        }
        // The restore point is spent only once every file is back; otherwise it stays available so the
        // remaining files can be restored after the cause (a locked file, a missing archive) is fixed.
        if (deployment.Items.All(i => deployment.RestoredItems.Contains(i.Destination, StringComparer.OrdinalIgnoreCase)))
        {
            deployment.RestoredAt = DateTime.Now; deployment.RestoreLogPath = log.Path; SavePoint(deployment, log);
        }
        log.Write($"SUMMARY{Environment.NewLine}Files To Restore: {result.Total}{Environment.NewLine}Restored From Backup: {result.RestoredFromBackup}{Environment.NewLine}New Files Removed: {result.RemovedNewFiles}{Environment.NewLine}Changed Since Deployment (skipped): {result.SkippedChanged.Count}{Environment.NewLine}Empty Directories Removed: {result.RemovedDirectories.Count}{Environment.NewLine}Errors: {result.Errors}{Environment.NewLine}End Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}Duration: {DateTime.Now - start}{Environment.NewLine}Final Status: {(result.Errors == 0 ? "RESTORED" : "RESTORED WITH ERRORS")}");
        return result;
    }

    void AdoptRestoredFromDisk(DeployManifest deployment)
    {
        if (restorePoints is null || deployment.ManifestPath is null || !File.Exists(deployment.ManifestPath)) return;
        if (restorePoints.Load(deployment.ManifestPath) is not { } onDisk) return;
        foreach (var d in onDisk.RestoredItems.Where(d => !deployment.RestoredItems.Contains(d, StringComparer.OrdinalIgnoreCase))) deployment.RestoredItems.Add(d);
        if (onDisk.RestoredAt is not null && deployment.RestoredAt is null) { deployment.RestoredAt = onDisk.RestoredAt; deployment.RestoreLogPath = onDisk.RestoreLogPath; }
    }

    void SavePoint(DeployManifest point, LoggingService log)
    {
        if (restorePoints is null || point.ManifestPath is null) return;
        try { restorePoints.Save(point); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.Write($"WARNING could not update restore point: {ex.Message}"); }
    }
}
