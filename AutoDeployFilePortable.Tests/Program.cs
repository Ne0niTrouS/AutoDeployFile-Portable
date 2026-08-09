using System.IO.Compression;
using System.IO;
using System.Linq;
using AutoDeployFilePortable.Helpers;
using AutoDeployFilePortable.Models;
using AutoDeployFilePortable.Services;
var root = Path.Combine(Path.GetTempPath(), "AutoDeployFilePortableTests_" + Guid.NewGuid()); Directory.CreateDirectory(root);
try
{
    var source = Path.Combine(root, "source"); var target = Path.Combine(root, "target"); Directory.CreateDirectory(Path.Combine(source, "bin")); Directory.CreateDirectory(Path.Combine(source, "Content")); Directory.CreateDirectory(Path.Combine(target, "bin")); Directory.CreateDirectory(Path.Combine(target, "Content"));
    await File.WriteAllTextAsync(Path.Combine(source, "bin", "App.dll"), "new-bin"); await File.WriteAllTextAsync(Path.Combine(source, "Content", "App.dll"), "new-content"); await File.WriteAllTextAsync(Path.Combine(target, "bin", "App.dll"), "old-bin"); await File.WriteAllTextAsync(Path.Combine(target, "Content", "App.dll"), "old-content");
    var scanner = new FileScanner(); var files = await scanner.ScanAsync(source); Assert(files.Count == 2, "recursive scan"); Assert(files.Select(f => f.RelativePath).Distinct().Count() == 2, "relative path identity");
    var service = new DeployService(new BackupService(new ZipService())); var dry = await service.DeployAsync(files, target, new DeployOptions { DryRun = true }); Assert(dry.ExistingFiles == 2 && dry.Backups == 0, "dry run"); Assert(await File.ReadAllTextAsync(Path.Combine(target, "bin", "App.dll")) == "old-bin", "dry run untouched");
    var result = await service.DeployAsync(files, target, new DeployOptions()); Assert(result.Successful == 2 && result.Backups == 2, "existing deployment"); Assert(await File.ReadAllTextAsync(Path.Combine(target, "Content", "App.dll")) == "new-content", "deployed content");
    var zips = Directory.GetFiles(target, "*.zip", SearchOption.AllDirectories); Assert(zips.Length == 2, "separate backups"); using var zip = ZipFile.OpenRead(zips[0]); Assert(zip.Entries.Single().Name == "App.dll", "zip content name");
    var unique = FileHelper.UniqueBackupPath(Path.Combine(target, "bin", "App.dll"), DateTime.Now); Assert(unique.EndsWith(".zip"), "backup name"); Console.WriteLine("All dependency-free tests passed.");
}
finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
static void Assert(bool value, string label) { if (!value) throw new Exception("Failed: " + label); }
