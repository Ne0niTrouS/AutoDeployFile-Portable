using AutoDeployFilePortable.Models;
namespace AutoDeployFilePortable.Services;
public sealed class FileScanner
{
    public Task<List<DeployFile>> ScanAsync(string source, CancellationToken ct = default) => Task.Run(() =>
    {
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException("Source folder does not exist.");
        return Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).Select(p => { ct.ThrowIfCancellationRequested(); var i = new FileInfo(p); return new DeployFile { SourcePath = p, RelativePath = Path.GetRelativePath(source, p), Size = i.Length }; }).ToList();
    }, ct);
}
