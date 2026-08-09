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
