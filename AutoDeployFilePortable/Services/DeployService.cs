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
            ct.ThrowIfCancellationRequested(); try
            {
                file.Status = file.Exists ? "Compressing" : "Deploying"; log.Write($"[{DateTime.Now:HH:mm:ss}] START {file.RelativePath} -> {file.Destination}");
                if (file.Exists)
                {
                    var zip = await backup.BackupAsync(file.Destination, DateTime.Now, ct); result.Backups++; result.BackupFiles.Add(Path.GetRelativePath(targetRoot, zip)); log.Write($"BACKUP SUCCESS: {zip}");
                }
                Directory.CreateDirectory(Path.GetDirectoryName(file.Destination)!);
                file.Status = "Deploying"; await CopyAsync(file.SourcePath, file.Destination, ct); file.Status = "Success"; file.Action = file.Exists ? "Backup + Deploy" : "Deploy"; result.Successful++; result.DeployedFiles.Add(file.RelativePath); log.Write("DEPLOY SUCCESS");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
            { file.Status = "Error"; result.ErrorDetails.Add((file.RelativePath, ex.Message)); log.Write($"ERROR {file.RelativePath}: {ex.Message}"); }
            finally { completed++; progress?.Report((completed, file, result.Backups, result.Errors)); }
        }
        WriteSummary(log, result, start); return result;
    }
    static async Task CopyAsync(string source, string destination, CancellationToken ct) { await using var input = File.OpenRead(source); await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true); await input.CopyToAsync(output, ct); }
    static void WriteSummary(LoggingService log, DeployResult r, DateTime start) => log.Write($"SUMMARY{Environment.NewLine}Total Files: {r.Total}{Environment.NewLine}Successful: {r.Successful}{Environment.NewLine}New Files: {r.NewFiles}{Environment.NewLine}Existing Files: {r.ExistingFiles}{Environment.NewLine}Compressed Backups: {r.Backups}{Environment.NewLine}Errors: {r.Errors}{Environment.NewLine}End Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}Duration: {DateTime.Now - start}{Environment.NewLine}Final Status: {(r.Errors == 0 ? "SUCCESS" : "COMPLETED WITH ERRORS")}");
}
