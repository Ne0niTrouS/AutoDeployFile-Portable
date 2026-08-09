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
}
