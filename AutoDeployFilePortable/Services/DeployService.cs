using System.Security.Cryptography;
using AutoDeployFilePortable.Helpers;
using AutoDeployFilePortable.Models;
namespace AutoDeployFilePortable.Services;
public sealed class DeployService(BackupService backup, RestorePointService? restorePoints = null, RestoreService? restorer = null)
{
    public async Task<DeployResult> DeployAsync(IEnumerable<DeployFile> files, string targetRoot, DeployOptions options, IProgress<(int done, DeployFile file, int backups, int errors)>? progress = null, CancellationToken ct = default, string? sourceRoot = null)
    {
        var selected = files.Where(f => f.IsSelected).ToList(); var result = new DeployResult { Total = selected.Count, DryRun = options.DryRun };
        var start = DateTime.Now; using var log = new LoggingService(start); result.LogPath = log.Path;
        log.Write($"AutoDeployFile Portable{Environment.NewLine}Created by NeOniTrouS{Environment.NewLine}Start Time: {start:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}Source: {sourceRoot ?? "(not supplied)"}{Environment.NewLine}Target: {targetRoot}{Environment.NewLine}Dry Run: {options.DryRun}{Environment.NewLine}Auto Restore On Error: {options.AutoRestoreOnError}");
        var targetFull = Path.GetFullPath(targetRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var file in selected)
        {
            ct.ThrowIfCancellationRequested(); var dest = Path.Combine(targetRoot, file.RelativePath); FolderHelper.EnsureInside(targetRoot, dest); file.Destination = dest; file.Exists = File.Exists(dest);
            if (file.Exists) result.ExistingFiles++; else result.NewFiles++;
            // Every missing folder between the file and the target root is recorded, not only the
            // innermost one, so a restore can remove the whole new branch once it is empty again.
            for (var dir = Path.GetDirectoryName(dest); dir is not null && Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar).Length >= targetFull.Length && !Directory.Exists(dir); dir = Path.GetDirectoryName(dir))
                if (!result.DirectoriesToCreate.Contains(dir, StringComparer.OrdinalIgnoreCase)) result.DirectoriesToCreate.Add(dir);
        }
        if (options.DryRun) { foreach (var f in selected) { f.Status = "Skipped"; f.Action = f.Exists ? "Would Backup + Deploy" : "Would Deploy"; result.DeployedFiles.Add(f.RelativePath); } WriteSummary(log, result, start); return result; }

        // The restore point is on disk before the first file is touched. If it cannot be written the
        // deployment does not start, because a deployment that could not be undone is not a safe one.
        var point = new DeployManifest { ManifestPath = restorePoints?.PathFor(log.Path), LogPath = log.Path, Source = sourceRoot ?? "", Target = targetRoot, StartTime = start, Total = selected.Count, DirectoriesCreated = [.. result.DirectoriesToCreate] };
        restorePoints?.Save(point); result.RestorePoint = point;
        if (restorePoints is not null) log.Write($"RESTORE POINT: {point.ManifestPath}");

        var completed = 0;
        foreach (var file in selected)
        {
            // Cancellation is checked between files so the deployment always stops on a whole-file
            // boundary: every file is either fully deployed, fully backed up and deployed, or untouched.
            if (ct.IsCancellationRequested) { result.Cancelled = true; file.Status = "Cancelled"; log.Write($"CANCELLED before {file.RelativePath}"); break; }
            try
            {
                file.Status = file.Exists ? "Compressing" : "Deploying"; log.Write($"[{DateTime.Now:HH:mm:ss}] START {file.RelativePath} -> {file.Destination}");
                string? backupPath = null;
                if (file.Exists)
                {
                    backupPath = await backup.BackupAsync(file.Destination, DateTime.Now, ct); result.Backups++; result.BackupFiles.Add(Path.GetRelativePath(targetRoot, backupPath)); log.Write($"BACKUP SUCCESS: {backupPath}");
                }
                Directory.CreateDirectory(Path.GetDirectoryName(file.Destination)!);
                file.Status = "Deploying"; var hash = await CopyAsync(file.SourcePath, file.Destination, ct); file.Status = "Success"; file.Action = file.Exists ? "Backup + Deploy" : "Deploy"; result.Successful++; result.DeployedFiles.Add(file.RelativePath); log.Write("DEPLOY SUCCESS");
                // Recorded only once the file is actually in place, so a restore never acts on a file this run did not write.
                var item = new DeployedItem(file.RelativePath, file.Destination, file.Exists, backupPath, hash);
                result.Restorable.Add(item); point.Items.Add(item); SavePoint(point, log);
            }
            catch (OperationCanceledException)
            {
                // The partially written file was staged beside the target and has already been removed,
                // so the existing target file is still exactly what its backup ZIP contains.
                result.Cancelled = true; file.Status = "Cancelled"; log.Write($"CANCELLED during {file.RelativePath}; target left unchanged"); completed++; progress?.Report((completed, file, result.Backups, result.Errors)); break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
            { file.Status = "Error"; result.ErrorDetails.Add((file.RelativePath, ex.Message)); log.Write($"ERROR {file.RelativePath}: {ex.Message}"); point.Errors = result.Errors; SavePoint(point, log); completed++; progress?.Report((completed, file, result.Backups, result.Errors)); continue; }
            completed++; progress?.Report((completed, file, result.Backups, result.Errors));
        }
        point.Errors = result.Errors; point.EndTime = DateTime.Now;
        point.Status = result.Cancelled ? DeployManifestStatus.Cancelled : result.Errors == 0 ? DeployManifestStatus.Completed : DeployManifestStatus.CompletedWithErrors;
        SavePoint(point, log);
        WriteSummary(log, result, start);

        // A deployment that ended with errors leaves the target half old and half new. When asked to,
        // the files it did write are undone straight away so the target is back to a known state.
        if (options.AutoRestoreOnError && result.Errors > 0 && point.Items.Count > 0 && restorer is not null)
        {
            log.Write("AUTO RESTORE: the deployment ended with errors; undoing the files it wrote.");
            result.AutoRestore = await restorer.RestoreAsync(point, null, CancellationToken.None);
            log.Write($"AUTO RESTORE {(result.AutoRestore.Errors == 0 ? "SUCCESS" : $"COMPLETED WITH {result.AutoRestore.Errors} ERROR(S)")}: {result.AutoRestore.LogPath}");
        }
        return result;
    }

    void SavePoint(DeployManifest point, LoggingService log)
    {
        if (restorePoints is null) return;
        // The file that was just deployed is already recorded in memory and in the log; a failure to
        // update the restore point on disk is reported but does not abandon the deployment half way.
        try { restorePoints.Save(point); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.Write($"WARNING could not update restore point: {ex.Message}"); }
    }

    /// <summary>
    /// Copies through a staging file next to the destination and then replaces the destination in one
    /// move, so a cancelled or failed copy can never leave a truncated file where the target used to be.
    /// Returns the SHA-256 of the content written, taken while copying so the file is read only once.
    /// </summary>
    static async Task<string> CopyAsync(string source, string destination, CancellationToken ct)
    {
        var staging = destination + ".deploytmp";
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true))
            await using (var output = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920]; int read;
                while ((read = await input.ReadAsync(buffer, ct)) > 0) { hash.AppendData(buffer, 0, read); await output.WriteAsync(buffer.AsMemory(0, read), ct); }
            }
            File.Move(staging, destination, true);
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        catch { if (File.Exists(staging)) { try { File.Delete(staging); } catch { /* The staging file is inert; the target is what must stay correct. */ } } throw; }
    }

    static void WriteSummary(LoggingService log, DeployResult r, DateTime start) => log.Write($"SUMMARY{Environment.NewLine}Total Files: {r.Total}{Environment.NewLine}Successful: {r.Successful}{Environment.NewLine}New Files: {r.NewFiles}{Environment.NewLine}Existing Files: {r.ExistingFiles}{Environment.NewLine}Compressed Backups: {r.Backups}{Environment.NewLine}Errors: {r.Errors}{Environment.NewLine}Cancelled: {r.Cancelled}{Environment.NewLine}Not Attempted: {r.NotAttempted}{Environment.NewLine}End Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}Duration: {DateTime.Now - start}{Environment.NewLine}Final Status: {(r.Cancelled ? "CANCELLED BY USER" : r.Errors == 0 ? "SUCCESS" : "COMPLETED WITH ERRORS")}");
}
