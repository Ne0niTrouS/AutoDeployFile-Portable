using System.IO.Compression;
using AutoDeployFilePortable.Helpers;
namespace AutoDeployFilePortable.Services;
public sealed class ZipService
{
    public async Task<string> CreateBackupAsync(string targetFile, DateTime timestamp, CancellationToken ct = default)
    {
        var backup = FileHelper.UniqueBackupPath(targetFile, timestamp);
        // Create into a unique temporary file, then atomically place it so a failed archive never appears valid.
        var temporary = backup + ".tmp";
        try
        {
            await Task.Run(() => { using var archive = ZipFile.Open(temporary, ZipArchiveMode.Create); archive.CreateEntryFromFile(targetFile, Path.GetFileName(targetFile), CompressionLevel.Optimal); }, ct);
            File.Move(temporary, backup); return backup;
        }
        catch { if (File.Exists(temporary)) File.Delete(temporary); throw; }
    }

    /// <summary>
    /// Puts the archived file back at its original path. The archive is expanded into a staging file
    /// first and moved into place in one step, so a failed restore never replaces the file with a
    /// partial one, and the backup archive itself is left untouched either way.
    /// </summary>
    public async Task RestoreAsync(string backupArchive, string destination, CancellationToken ct = default)
    {
        var folder = Path.GetDirectoryName(destination)!; Directory.CreateDirectory(folder);
        var staging = destination + ".restoretmp";
        try
        {
            await Task.Run(() =>
            {
                using var archive = ZipFile.OpenRead(backupArchive);
                var entry = archive.Entries.FirstOrDefault(e => string.Equals(e.Name, Path.GetFileName(destination), StringComparison.OrdinalIgnoreCase))
                            ?? archive.Entries.FirstOrDefault()
                            ?? throw new InvalidOperationException($"The backup archive contains no file: {backupArchive}");
                entry.ExtractToFile(staging, true);
            }, ct);
            File.Move(staging, destination, true);
        }
        catch { if (File.Exists(staging)) { try { File.Delete(staging); } catch { /* The staging file is inert; the destination is what must stay correct. */ } } throw; }
    }
}
