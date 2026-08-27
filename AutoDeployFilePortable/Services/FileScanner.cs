using AutoDeployFilePortable.Models;
namespace AutoDeployFilePortable.Services;
public sealed class FileScanner
{
    public Task<List<DeployFile>> ScanAsync(string source, CancellationToken ct = default) => Task.Run(() =>
    {
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException("Source folder does not exist.");
        return Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).Select(p => { ct.ThrowIfCancellationRequested(); var i = new FileInfo(p); return new DeployFile { SourcePath = p, RelativePath = Path.GetRelativePath(source, p), Size = i.Length }; }).ToList();
    }, ct);

    /// <summary>
    /// File mode: loose files land flat in the target root, so identity is the file name alone.
    /// Two dropped files with the same name would deploy to the same destination, which would make
    /// the second silently replace the first, so duplicates are reported instead of deployed.
    /// </summary>
    public Task<(List<DeployFile> Files, List<string> Duplicates)> ScanFilesAsync(IEnumerable<string> paths, CancellationToken ct = default) => Task.Run(() =>
    {
        var files = new List<DeployFile>(); var duplicates = new List<string>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            ct.ThrowIfCancellationRequested();
            if (!File.Exists(path)) throw new FileNotFoundException($"File does not exist: {path}", path);
            var name = Path.GetFileName(path);
            if (!seen.Add(name)) { duplicates.Add(name); continue; }
            files.Add(new DeployFile { SourcePath = path, RelativePath = name, Size = new FileInfo(path).Length });
        }
        return (files, duplicates);
    }, ct);
}
