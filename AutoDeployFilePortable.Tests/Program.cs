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
    Assert(!result.Cancelled, "completed run is not cancelled"); Assert(Directory.GetFiles(target, "*.deploytmp", SearchOption.AllDirectories).Length == 0, "no staging files left behind");
    var zips = Directory.GetFiles(target, "*.zip", SearchOption.AllDirectories); Assert(zips.Length == 2, "separate backups"); using (var zip = ZipFile.OpenRead(zips[0])) Assert(zip.Entries.Single().Name == "App.dll", "zip content name");
    var unique = FileHelper.UniqueBackupPath(Path.Combine(target, "bin", "App.dll"), DateTime.Now); Assert(unique.EndsWith(".zip"), "backup name");

    // File mode: loose files deploy flat into the target root, and a repeated file name is reported rather than deployed twice.
    var flatTarget = Path.Combine(root, "flat"); Directory.CreateDirectory(flatTarget);
    var flatScan = await scanner.ScanFilesAsync([Path.Combine(source, "bin", "App.dll"), Path.Combine(source, "Content", "App.dll")]);
    Assert(flatScan.Files.Count == 1 && flatScan.Duplicates.Count == 1, "file mode rejects duplicate names");
    Assert(flatScan.Files[0].RelativePath == "App.dll", "file mode relative path is the file name");
    var loose = Path.Combine(source, "readme.txt"); await File.WriteAllTextAsync(loose, "loose");
    var flatFiles = (await scanner.ScanFilesAsync([Path.Combine(source, "bin", "App.dll"), loose])).Files;
    var flat = await service.DeployAsync(flatFiles, flatTarget, new DeployOptions());
    Assert(flat.Successful == 2 && flat.NewFiles == 2 && flat.Backups == 0, "file mode deployment");
    Assert(File.Exists(Path.Combine(flatTarget, "App.dll")) && File.Exists(Path.Combine(flatTarget, "readme.txt")), "file mode lands in target root");
    Assert(Directory.GetDirectories(flatTarget).Length == 0, "file mode creates no subfolders");
    Assert(Directory.GetFiles(flatTarget, "*.zip").Length == 0, "file mode makes no backup when no name collides");

    // File mode must archive an existing target file of the same name before replacing it, exactly as folder mode does.
    var replacement = Path.Combine(source, "bin", "App.dll");
    var collide = (await scanner.ScanFilesAsync([replacement])).Files;
    var beforeOverwrite = await File.ReadAllTextAsync(Path.Combine(flatTarget, "App.dll"));
    var overwrite = await service.DeployAsync(collide, flatTarget, new DeployOptions());
    Assert(overwrite.ExistingFiles == 1 && overwrite.NewFiles == 0, "file mode detects the name collision");
    Assert(overwrite.Backups == 1 && overwrite.Successful == 1, "file mode backs up before overwriting");
    var flatZips = Directory.GetFiles(flatTarget, "App_*.zip");
    Assert(flatZips.Length == 1, "file mode backup sits beside the target file");
    using (var flatZip = ZipFile.OpenRead(flatZips[0]))
    {
        var entry = flatZip.Entries.Single();
        Assert(entry.Name == "App.dll", "file mode backup keeps the original name");
        using var reader = new StreamReader(entry.Open());
        Assert(await reader.ReadToEndAsync() == beforeOverwrite, "file mode backup holds the original content");
    }

    // A dry run must report the same collision without creating a backup or touching the target.
    var dryCollision = await service.DeployAsync(collide, flatTarget, new DeployOptions { DryRun = true });
    Assert(dryCollision.ExistingFiles == 1 && dryCollision.Backups == 0, "dry run reports the collision without archiving");
    Assert(Directory.GetFiles(flatTarget, "App_*.zip").Length == 1, "dry run adds no backup");

    // Cancellation stops on a whole-file boundary: earlier files stay deployed, later files stay untouched.
    var cancelSource = Path.Combine(root, "cancelSource"); var cancelTarget = Path.Combine(root, "cancelTarget"); Directory.CreateDirectory(cancelSource); Directory.CreateDirectory(cancelTarget);
    await File.WriteAllTextAsync(Path.Combine(cancelSource, "a.txt"), "new-a"); await File.WriteAllTextAsync(Path.Combine(cancelSource, "b.txt"), "new-b");
    await File.WriteAllTextAsync(Path.Combine(cancelTarget, "a.txt"), "old-a"); await File.WriteAllTextAsync(Path.Combine(cancelTarget, "b.txt"), "old-b");
    var cancelFiles = await scanner.ScanAsync(cancelSource);
    using var cancellation = new CancellationTokenSource();
    var afterFirstFile = new ImmediateProgress<(int done, DeployFile file, int backups, int errors)>(_ => cancellation.Cancel());
    var cancelled = await service.DeployAsync(cancelFiles, cancelTarget, new DeployOptions(), afterFirstFile, cancellation.Token);
    Assert(cancelled.Cancelled, "cancellation is reported");
    Assert(cancelled.Successful == 1 && cancelled.Total == 2 && cancelled.NotAttempted == 1, "cancellation stops after the first file");
    Assert(cancelled.Errors == 0, "cancellation is not reported as an error");
    var untouched = new[] { "a.txt", "b.txt" }.Count(n => File.ReadAllText(Path.Combine(cancelTarget, n)).StartsWith("old-"));
    Assert(untouched == 1, "the file that was not attempted is unchanged");
    Assert(Directory.GetFiles(cancelTarget, "*.deploytmp", SearchOption.AllDirectories).Length == 0, "cancellation leaves no staging files");
    Assert(Directory.GetFiles(cancelTarget, "*.zip", SearchOption.AllDirectories).Length == 1, "only the deployed file was backed up");

    // Restore puts the target back: an overwritten file comes out of its backup, a new file is removed
    // again, and a folder this deployment created is removed once it is empty.
    var restoreSource = Path.Combine(root, "restoreSource"); var restoreTarget = Path.Combine(root, "restoreTarget");
    Directory.CreateDirectory(Path.Combine(restoreSource, "sub")); Directory.CreateDirectory(restoreTarget);
    await File.WriteAllTextAsync(Path.Combine(restoreSource, "existing.txt"), "new-existing");
    await File.WriteAllTextAsync(Path.Combine(restoreSource, "sub", "brand-new.txt"), "brand-new");
    await File.WriteAllTextAsync(Path.Combine(restoreTarget, "existing.txt"), "original-existing");
    var restoreFiles = await scanner.ScanAsync(restoreSource);
    var deployed = await service.DeployAsync(restoreFiles, restoreTarget, new DeployOptions());
    Assert(deployed.Successful == 2 && deployed.Restorable.Count == 2, "restorable items are recorded");
    Assert(deployed.Restorable.Count(x => x.Existed && x.BackupPath is not null) == 1, "an overwritten file records its backup");
    Assert(deployed.Restorable.Count(x => !x.Existed && x.BackupPath is null) == 1, "a new file records no backup");
    Assert(await File.ReadAllTextAsync(Path.Combine(restoreTarget, "existing.txt")) == "new-existing", "overwrite happened before restore");
    Assert(File.Exists(Path.Combine(restoreTarget, "sub", "brand-new.txt")), "new file was deployed before restore");

    var restored = await new RestoreService(new ZipService()).RestoreAsync(deployed);
    Assert(restored.Errors == 0, "restore reports no errors");
    Assert(restored.RestoredFromBackup == 1 && restored.RemovedNewFiles == 1, "restore counts both kinds of undo");
    Assert(await File.ReadAllTextAsync(Path.Combine(restoreTarget, "existing.txt")) == "original-existing", "overwritten file is back to its original content");
    Assert(!File.Exists(Path.Combine(restoreTarget, "sub", "brand-new.txt")), "new file was removed");
    Assert(!Directory.Exists(Path.Combine(restoreTarget, "sub")), "the empty directory this deployment created was removed");
    Assert(Directory.GetFiles(restoreTarget, "existing_*.zip").Length == 1, "restore keeps the backup archive");
    Assert(Directory.GetFiles(restoreTarget, "*.restoretmp", SearchOption.AllDirectories).Length == 0, "restore leaves no staging files");
    Assert(restored.LogPath is not null && File.Exists(restored.LogPath), "restore writes its own log");

    // A folder that already held other files must survive the restore.
    var keepTarget = Path.Combine(root, "keepTarget"); Directory.CreateDirectory(Path.Combine(keepTarget, "sub"));
    await File.WriteAllTextAsync(Path.Combine(keepTarget, "sub", "unrelated.txt"), "unrelated");
    Directory.Delete(Path.Combine(keepTarget, "sub"), true); Directory.CreateDirectory(keepTarget);
    var keepFiles = await scanner.ScanAsync(restoreSource);
    var keepDeploy = await service.DeployAsync(keepFiles, keepTarget, new DeployOptions());
    Assert(keepDeploy.Successful == 2, "second deployment for the folder-retention check");
    await File.WriteAllTextAsync(Path.Combine(keepTarget, "sub", "unrelated.txt"), "unrelated");
    var keepRestore = await new RestoreService(new ZipService()).RestoreAsync(keepDeploy);
    Assert(keepRestore.Errors == 0, "folder-retention restore reports no errors");
    Assert(Directory.Exists(Path.Combine(keepTarget, "sub")), "a directory that still holds files is kept");
    Assert(File.Exists(Path.Combine(keepTarget, "sub", "unrelated.txt")), "unrelated files are never touched");

    Console.WriteLine("All dependency-free tests passed.");
}
finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
static void Assert(bool value, string label) { if (!value) throw new Exception("Failed: " + label); }

/// <summary>Runs the callback on the reporting thread so a test can react to a file completing without racing a synchronization context.</summary>
sealed class ImmediateProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
