namespace AutoDeployFilePortable.Helpers;
public static class FileHelper
{
    public static string RelativePath(string root, string path) => Path.GetRelativePath(root, path);
    public static string UniqueBackupPath(string targetFile, DateTime timestamp)
    {
        var dir = Path.GetDirectoryName(targetFile)!; var name = Path.GetFileNameWithoutExtension(targetFile);
        var stem = $"{name}_{timestamp:yyyyMMddHHmmss}"; var result = Path.Combine(dir, stem + ".zip"); var n = 1;
        while (File.Exists(result)) result = Path.Combine(dir, $"{stem}_{n++:D2}.zip");
        return result;
    }
}
public static class HashHelper
{
    public static async Task<string> Sha256Async(string path, CancellationToken ct = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        return Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream, ct));
    }
}
