using AutoDeployFilePortable.Helpers;
using AutoDeployFilePortable.Models;
namespace AutoDeployFilePortable.Services;
public sealed class DeployService(BackupService backup)
{
    public async Task<DeployResult> DeployAsync(IEnumerable<DeployFile> files, string targetRoot, DeployOptions options, IProgress<(int done, DeployFile file, int backups, int errors)>? progress = null, CancellationToken ct = default, string? sourceRoot = null)
    {
        var selected = files.Where(f => f.IsSelected).ToList(); var result = new DeployResult { Total = selected.Count, DryRun = options.DryRun };
        var start = DateTime.Now; using var log = new LoggingService(start); result.LogPath = log.Path;
        log.Write($"AutoDeployFile Portable{Environment.NewLine}Created by NeOniTrouS{Environment.NewLine}Start Time: {start:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}Source: {sourceRoot ?? "(not supplied)"}{Environment.NewLine}Target: {targetRoot}{Environment.NewLine}Dry Run: {options.DryRun}");
        foreach (var file in selected)
        {
            ct.ThrowIfCancellationRequested(); var dest = Path.Combine(targetRoot, file.RelativePath); FolderHelper.EnsureInside(targetRoot, dest); file.Destination = dest; file.Exists = File.Exists(dest);
            if (file.Exists) result.ExistingFiles++; else result.NewFiles++;
            var dir = Path.GetDirectoryName(dest)!; if (!Directory.Exists(dir) && !result.DirectoriesToCreate.Contains(dir, StringComparer.OrdinalIgnoreCase)) result.DirectoriesToCreate.Add(dir);
        }
        if (options.DryRun) { foreach (var f in selected) { f.Status = "Skipped"; f.Action = f.Exists ? "Would Backup + Deploy" : "Would Deploy"; result.DeployedFiles.Add(f.RelativePath); } WriteSummary(log, result, start); return result; }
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
                file.Status = "Deploying"; await CopyAsync(file.SourcePath, file.Destination, ct); file.Status = "Success"; file.Action = file.Exists ? "Backup + Deploy" : "Deploy"; result.Successful++; result.DeployedFiles.Add(file.RelativePath); log.Write("DEPLOY SUCCESS");
                // Recorded only once the file is actually in place, so a restore never acts on a file this run did not write.
                result.Restorable.Add(new DeployedItem(file.RelativePath, file.Destination, file.Exists, backupPath));
            }
            catch (OperationCanceledException)
            {
                // The partially written file was staged beside the target and has already been removed,
                // so the existing target file is still exactly what its backup ZIP contains.
                result.Cancelled = true; file.Status = "Cancelled"; log.Write($"CANCELLED during {file.RelativePath}; target left unchanged"); completed++; progress?.Report((completed, file, result.Backups, result.Errors)); break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
            { file.Status = "Error"; result.ErrorDetails.Add((file.RelativePath, ex.Message)); log.Write($"ERROR {file.RelativePath}: {ex.Message}"); completed++; progress?.Report((completed, file, result.Backups, result.Errors)); continue; }
            completed++; progress?.Report((completed, file, result.Backups, result.Errors));
        }
        WriteSummary(log, result, start); return result;
    }

    /// <summary>
    /// Copies through a staging file next to the destination and then replaces the destination in one
    /// move, so a cancelled or failed copy can never leave a truncated file where the target used to be.
    /// </summary>
    static async Task CopyAsync(string source, string destination, CancellationToken ct)
    {
        var staging = destination + ".deploytmp";
        try
        {
            await using (var input = File.OpenRead(source))
            await using (var output = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                await input.CopyToAsync(output, ct);
            File.Move(staging, destination, true);
        }
        catch { if (File.Exists(staging)) { try { File.Delete(staging); } catch { /* The staging file is inert; the target is what must stay correct. */ } } throw; }
    }

    static void WriteSummary(LoggingService log, DeployResult r, DateTime start) => log.Write($"SUMMARY{Environment.NewLine}Total Files: {r.Total}{Environment.NewLine}Successful: {r.Successful}{Environment.NewLine}New Files: {r.NewFiles}{Environment.NewLine}Existing Files: {r.ExistingFiles}{Environment.NewLine}Compressed Backups: {r.Backups}{Environment.NewLine}Errors: {r.Errors}{Environment.NewLine}Cancelled: {r.Cancelled}{Environment.NewLine}Not Attempted: {r.NotAttempted}{Environment.NewLine}End Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}Duration: {DateTime.Now - start}{Environment.NewLine}Final Status: {(r.Cancelled ? "CANCELLED BY USER" : r.Errors == 0 ? "SUCCESS" : "COMPLETED WITH ERRORS")}");
}
