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

    // Restore points: saved to disk, reloadable after the app restarts, and restorable from there.
    var points = new RestorePointService(Path.Combine(root, "Logs")); var pointRestorer = new RestoreService(new ZipService(), points);
    var pointService = new DeployService(new BackupService(new ZipService()), points, pointRestorer);
    var pointSource = Path.Combine(root, "pointSource"); var pointTarget = Path.Combine(root, "pointTarget");
    Directory.CreateDirectory(Path.Combine(pointSource, "a", "b")); Directory.CreateDirectory(pointTarget);
    await File.WriteAllTextAsync(Path.Combine(pointSource, "keep.txt"), "v2"); await File.WriteAllTextAsync(Path.Combine(pointSource, "a", "b", "deep.txt"), "deep");
    await File.WriteAllTextAsync(Path.Combine(pointTarget, "keep.txt"), "v1");
    var pointDeploy = await pointService.DeployAsync(await scanner.ScanAsync(pointSource), pointTarget, new DeployOptions());
    Assert(pointDeploy.RestorePoint?.ManifestPath is { } mp && File.Exists(mp), "restore point is written beside the log");
    Assert(pointDeploy.Restorable.All(i => i.DeployedHash is not null), "deployed content hash is recorded");
    Assert(pointDeploy.DirectoriesToCreate.Count == 2, "every missing ancestor folder is recorded");
    var reloaded = points.LoadAll().Single(m => m.Target == pointTarget);
    Assert(reloaded.Status == DeployManifestStatus.Completed && reloaded.Items.Count == 2 && reloaded.CanRestore, "restore point reloads from disk");
    var fromDisk = await pointRestorer.RestoreAsync(reloaded);
    Assert(fromDisk.Errors == 0 && await File.ReadAllTextAsync(Path.Combine(pointTarget, "keep.txt")) == "v1", "restore from a reloaded restore point");
    Assert(!Directory.Exists(Path.Combine(pointTarget, "a")), "the whole new folder branch is removed");
    Assert(points.Load(reloaded.ManifestPath!)!.IsRestored, "restore point is marked restored on disk");

    // A file changed after the deployment is skipped, never overwritten, and the point stays usable.
    var changed = await pointService.DeployAsync(await scanner.ScanAsync(pointSource), pointTarget, new DeployOptions());
    await File.WriteAllTextAsync(Path.Combine(pointTarget, "keep.txt"), "edited-later");
    var changedRestore = await pointRestorer.RestoreAsync(points.Load(changed.RestorePoint!.ManifestPath!)!);
    Assert(changedRestore.SkippedChanged.SequenceEqual(["keep.txt"]) && changedRestore.Errors == 1, "changed file is reported");
    Assert(await File.ReadAllTextAsync(Path.Combine(pointTarget, "keep.txt")) == "edited-later", "changed file is left as it is");
    Assert(!File.Exists(Path.Combine(pointTarget, "a", "b", "deep.txt")), "unchanged files are still restored");
    var partial = points.Load(changed.RestorePoint!.ManifestPath!)!;
    Assert(!partial.IsRestored && partial.CanRestore && partial.RestoredItems.Count == 1, "a partial restore keeps the point open");
    await File.WriteAllTextAsync(Path.Combine(pointTarget, "keep.txt"), "v2");
    var retry = await pointRestorer.RestoreAsync(partial);
    Assert(retry.Total == 1 && retry.Errors == 0 && await File.ReadAllTextAsync(Path.Combine(pointTarget, "keep.txt")) == "v1", "retry finishes only the remaining file");
    Assert(points.Load(partial.ManifestPath!)!.IsRestored, "retry closes the restore point");

    // A restore point left Running by a crashed process is reported as interrupted.
    var crashed = new DeployManifest { ManifestPath = Path.Combine(root, "Logs", "x", "Deploy_crash" + RestorePointService.Extension), Target = pointTarget, StartTime = DateTime.Now, Items = [new DeployedItem("z.txt", Path.Combine(pointTarget, "z.txt"), false, null)] };
    points.Save(crashed);
    var interrupted = points.MarkInterrupted();
    Assert(interrupted.Count == 1 && points.Load(crashed.ManifestPath)!.Status == DeployManifestStatus.Interrupted, "crashed deployment is marked interrupted");
    Assert(points.MarkInterrupted().Count == 0, "interrupted deployments are reported once");

    // Auto restore: a deployment that hits an error undoes the files it already wrote.
    var autoSource = Path.Combine(root, "autoSource"); var autoTarget = Path.Combine(root, "autoTarget"); Directory.CreateDirectory(autoSource); Directory.CreateDirectory(autoTarget);
    await File.WriteAllTextAsync(Path.Combine(autoSource, "1.txt"), "new-1"); await File.WriteAllTextAsync(Path.Combine(autoSource, "2.txt"), "new-2"); await File.WriteAllTextAsync(Path.Combine(autoSource, "3.txt"), "new-3");
    await File.WriteAllTextAsync(Path.Combine(autoTarget, "1.txt"), "old-1");
    var autoFiles = await scanner.ScanAsync(autoSource);
    File.Delete(autoFiles.Single(f => f.RelativePath == "3.txt").SourcePath); // makes the last file fail
    var auto = await pointService.DeployAsync(autoFiles, autoTarget, new DeployOptions { AutoRestoreOnError = true });
    Assert(auto.Errors == 1 && auto.Successful == 2, "auto-restore scenario has an error");
    Assert(auto.AutoRestore is { Errors: 0, RestoredFromBackup: 1, RemovedNewFiles: 1 }, "auto restore runs on error");
    Assert(await File.ReadAllTextAsync(Path.Combine(autoTarget, "1.txt")) == "old-1" && !File.Exists(Path.Combine(autoTarget, "2.txt")), "auto restore puts the target back");
    Assert(points.Load(auto.RestorePoint!.ManifestPath!)!.IsRestored, "auto restore marks the point restored");
    await File.WriteAllTextAsync(Path.Combine(autoSource, "3.txt"), "new-3");
    var noAuto = await pointService.DeployAsync(await scanner.ScanAsync(autoSource), autoTarget, new DeployOptions { AutoRestoreOnError = true });
    Assert(noAuto.Errors == 0 && noAuto.AutoRestore is null, "a clean deployment is not auto restored");

    // Selective restore: only the chosen files of a restore point are undone, always in reverse deployment order,
    // and the point stays open until every file is back.
    var pickSource = Path.Combine(root, "pickSource"); var pickTarget = Path.Combine(root, "pickTarget");
    Directory.CreateDirectory(Path.Combine(pickSource, "plugins")); Directory.CreateDirectory(pickTarget);
    await File.WriteAllTextAsync(Path.Combine(pickSource, "app.dll"), "new-app"); await File.WriteAllTextAsync(Path.Combine(pickTarget, "app.dll"), "old-app");
    await File.WriteAllTextAsync(Path.Combine(pickSource, "config.json"), "new-config"); await File.WriteAllTextAsync(Path.Combine(pickTarget, "config.json"), "old-config");
    await File.WriteAllTextAsync(Path.Combine(pickSource, "plugins", "a.dll"), "plugin-a"); await File.WriteAllTextAsync(Path.Combine(pickSource, "plugins", "b.dll"), "plugin-b");
    var pick = (await pointService.DeployAsync(await scanner.ScanAsync(pickSource), pickTarget, new DeployOptions())).RestorePoint!;
    DeployedItem Item(DeployManifest m, string rel) => m.Items.Single(x => x.RelativePath == rel);
    var app = Item(pick, "app.dll"); var config = Item(pick, "config.json"); var pluginA = Item(pick, Path.Combine("plugins", "a.dll")); var pluginB = Item(pick, Path.Combine("plugins", "b.dll"));

    var onlyApp = await pointRestorer.RestoreAsync(pick, [app]);
    Assert(onlyApp.Total == 1 && onlyApp.RestoredFromBackup == 1 && onlyApp.Errors == 0, "only the selected file is restored");
    Assert(await File.ReadAllTextAsync(app.Destination) == "old-app", "the selected file is back to its original content");
    Assert(await File.ReadAllTextAsync(config.Destination) == "new-config", "an unselected overwritten file keeps the deployed content");
    Assert(File.Exists(pluginA.Destination) && File.Exists(pluginB.Destination), "unselected new files are kept");
    var pickOnDisk = points.Load(pick.ManifestPath!)!;
    Assert(pickOnDisk.RestoredItems.SequenceEqual([app.Destination]) && !pickOnDisk.IsRestored && pickOnDisk.CanRestore, "a partial selection keeps the restore point open");

    var again = await pointRestorer.RestoreAsync(pickOnDisk, [Item(pickOnDisk, "app.dll")]);
    Assert(again.Total == 0 && again.Errors == 0, "an already restored file is not restored twice, even from a reloaded point");

    var onePlugin = await pointRestorer.RestoreAsync(pick, [pluginA]);
    Assert(onePlugin.RemovedNewFiles == 1 && !File.Exists(pluginA.Destination), "a selected new file is removed");
    Assert(Directory.Exists(Path.GetDirectoryName(pluginB.Destination)!), "a created folder that still holds a deployed file is kept");

    // A file changed after the deployment is skipped as before, unless the restore is forced.
    await File.WriteAllTextAsync(pluginB.Destination, "edited by hand after deploy");
    var skipped = await pointRestorer.RestoreAsync(pick, [pluginB]);
    Assert(skipped.SkippedChanged.SequenceEqual([pluginB.RelativePath]) && File.Exists(pluginB.Destination), "a changed selected file is skipped");
    var forced = await pointRestorer.RestoreAsync(pick, [pluginB], force: true);
    Assert(forced.Errors == 0 && forced.RemovedNewFiles == 1 && !File.Exists(pluginB.Destination), "a forced restore acts on a changed file");
    Assert(!Directory.Exists(Path.GetDirectoryName(pluginB.Destination)!), "the created folder is removed once it is empty");

    // Selecting the last remaining file closes the restore point, exactly as a full restore would.
    var last = await pointRestorer.RestoreAsync(pick, [config]);
    Assert(last.Errors == 0 && await File.ReadAllTextAsync(config.Destination) == "old-config", "the last selected file is restored");
    Assert(points.Load(pick.ManifestPath!)!.IsRestored, "restoring the last remaining file closes the restore point");
    // pickOnDisk was loaded before most of those restores, as the history window may be while the result window restores.
    var stale = await pointRestorer.RestoreAsync(pickOnDisk, [Item(pickOnDisk, Path.Combine("plugins", "a.dll"))]);
    Assert(stale.Total == 0 && pickOnDisk.IsRestored, "a stale copy first picks up what was restored through another copy");

    // Selection order does not matter, and a file from another deployment is rejected.
    var orderSource = Path.Combine(root, "orderSource"); var orderTarget = Path.Combine(root, "orderTarget"); Directory.CreateDirectory(orderSource); Directory.CreateDirectory(orderTarget);
    foreach (var n in new[] { "x.txt", "y.txt", "z.txt" }) await File.WriteAllTextAsync(Path.Combine(orderSource, n), n);
    var orderPoint = (await pointService.DeployAsync(await scanner.ScanAsync(orderSource), orderTarget, new DeployOptions())).RestorePoint!;
    var order = new List<string>();
    await pointRestorer.RestoreAsync(orderPoint, [orderPoint.Items[0], orderPoint.Items[2]], progress: new ImmediateProgress<(int done, string file)>(x => order.Add(x.file)));
    Assert(order.SequenceEqual([orderPoint.Items[2].RelativePath, orderPoint.Items[0].RelativePath]), "selected files are restored in reverse deployment order");
    var threw = false; try { await pointRestorer.RestoreAsync(orderPoint, [app]); } catch (ArgumentException) { threw = true; }
    Assert(threw, "a file from another deployment is rejected");

    // A later deployment that wrote the same file, and has not been restored, supersedes it.
    var supSource = Path.Combine(root, "supSource"); var supTarget = Path.Combine(root, "supTarget"); Directory.CreateDirectory(supSource); Directory.CreateDirectory(supTarget);
    await File.WriteAllTextAsync(Path.Combine(supSource, "shared.txt"), "v1"); await File.WriteAllTextAsync(Path.Combine(supSource, "only-first.txt"), "first");
    var first = (await pointService.DeployAsync(await scanner.ScanAsync(supSource), supTarget, new DeployOptions())).RestorePoint!;
    File.Delete(Path.Combine(supSource, "only-first.txt")); await File.WriteAllTextAsync(Path.Combine(supSource, "shared.txt"), "v2");
    var second = (await pointService.DeployAsync(await scanner.ScanAsync(supSource), supTarget, new DeployOptions())).RestorePoint!;
    var sup = RestorePointService.SupersededBy(first, [first, second]);
    Assert(sup.Count == 1 && sup[Item(first, "shared.txt").Destination] == second.StartTime, "a file written again by a later deployment is superseded");
    Assert(RestorePointService.SupersededBy(second, [first, second]).Count == 0, "an earlier deployment never supersedes a later one");
    await pointRestorer.RestoreAsync(second);
    Assert(RestorePointService.SupersededBy(first, [first, points.Load(second.ManifestPath!)!]).Count == 0, "a later deployment that was restored no longer supersedes");

    Console.WriteLine("All dependency-free tests passed.");
}
finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
static void Assert(bool value, string label) { if (!value) throw new Exception("Failed: " + label); }

/// <summary>Runs the callback on the reporting thread so a test can react to a file completing without racing a synchronization context.</summary>
sealed class ImmediateProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
