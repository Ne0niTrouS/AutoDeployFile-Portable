# AutoDeployFile Portable

Created by: NeOniTrouS

## Overview

AutoDeployFile Portable is a Windows x64 WPF application for safely deploying files into a target folder. It is designed for patch and application deployments and never changes source files.

## Features

- Two deploy modes. **Folder mode** (the default) takes one source folder and keeps every file's full relative path. **File mode** takes any number of loose files and deploys each one directly into the target root.
- Browse or drag-and-drop the source; folder mode scans recursively with complete relative paths.
- Select individual files in the grid and inspect each exact destination, collision state, and action.
- Deploy new files and, before every overwrite, create a Windows Explorer-compatible ZIP backup in the target file's own folder.
- Backup names use `Original_YYYYMMDDHHMMSS.zip`, with `_01`, `_02`, and so on to prevent collisions. Each ZIP contains the original filename.
- Cancel a running deployment at any time. Cancellation stops on a whole-file boundary, so every file is either fully deployed or entirely untouched.
- Restore any deployment, even after the app was closed or crashed: every deployment saves a restore point, overwritten files come back out of their backup ZIPs, newly added files are removed, and a deployment that hits an error can be undone automatically.
- Dry Run analyzes files, existing targets, and directories that would be created without creating target folders, ZIPs, or copies.
- Responsive asynchronous scanning, archiving, and copying; per-file errors are recorded and do not stop other files.
- A unique detailed log is written for every deployment under `Logs\YYYYMMDD\Deploy_YYYYMMDD_HHmmss.log` alongside the EXE.

## Administrator rights

Deployment targets are normally protected locations such as `C:\Program Files` or an IIS site root, so the application requests administrator rights at startup and Windows shows a UAC prompt every time it is launched. This is what keeps deployment from failing with access-denied errors part way through a patch.

Elevation has one side effect worth knowing about: an elevated process cannot take part in OLE drag-and-drop with Explorer, which runs without elevation, so WPF's own drop event never fires. The main window therefore accepts the older shell drop protocol instead. It allows `WM_DROPFILES`, `WM_COPYDATA`, and `WM_COPYGLOBALDATA` through User Interface Privilege Isolation with `ChangeWindowMessageFilterEx`, registers itself with `DragAcceptFiles`, and reads the dropped paths out of `WM_DROPFILES`. Because this registers the whole window, a drop is accepted **anywhere on the window**, not only inside the blue drop zone. If a machine policy still blocks the drop, the **Browse Folder** and **Browse Files** buttons do exactly the same job.

## Build and run

Open `AutoDeployFilePortable.sln` in Visual Studio 2022 with the .NET 8 SDK, or run:

```powershell
dotnet build AutoDeployFilePortable.sln -c Release
dotnet run --project AutoDeployFilePortable
```

Because the application requires elevation, launching it from a non-elevated shell raises a UAC prompt; `dotnet run` may report that the process exited if the prompt is declined.

The dependency-free verification harness can be run with:

```powershell
dotnet run --project AutoDeployFilePortable.Tests -c Release
```

## Publish the portable EXE

```powershell
dotnet publish AutoDeployFilePortable -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

The portable output is `publish\AutoDeployFilePortable.exe`. It carries the .NET runtime and uses only .NET's built-in ZIP implementation; no installer, .NET installation, or third-party compression utility is required.

## Using the application

1. Choose **Deploy Mode**. Folder is selected by default; switching modes clears the current list because a relative path means something different in each mode.
2. Pick the source. In folder mode, browse for or drop exactly one folder. In file mode, browse for or drop any number of files. Two dropped files with the same name would deploy to the same destination, so only the first of each name is kept and the rest are reported.
3. Choose **Target Folder**. It can be absent; deployment creates needed directories when permitted.
4. Review/select files. In folder mode, file identity is the full relative path, so `bin\App.dll` and `Content\App.dll` stay separate. In file mode, identity is the file name and every file lands in the target root.
5. Optionally select **Dry Run** to inspect the operation safely.
6. Click **Deploy**. The confirmation summary re-checks the target at that moment and names every file that already exists there and will be archived into a ZIP before being replaced. Confirm to proceed.

For existing target files, the application first archives the exact old file. It never overwrites the target if that archive fails. Each file is copied to a staging file beside its destination and moved into place in one step, so a failed or cancelled copy can never leave a half-written file where the target used to be. If copying then fails, the completed backup is intentionally retained. Clear only resets the application screen: it never removes deployed files, backups, or logs.

## Cancelling a deployment

**Cancel** is enabled while a scan or a deployment is running. The deployment finishes or discards the file it is working on and then stops:

- Files already deployed stay deployed, and their backup ZIPs are kept.
- The file in flight is either completed or left exactly as it was, including its backup.
- Remaining files are never touched and are counted as *Not Attempted* in the result window and the log.

## Restoring a deployment

Every deployment that is not a dry run saves a **restore point** before it touches the first file, as `Logs\YYYYMMDD\Deploy_YYYYMMDD_HHmmss.restore.json` next to its log. It is updated after every file, so it survives closing the result window, restarting the application, and even a crash or power loss part way through.

A restore undoes exactly what that deployment wrote, in reverse order:

- A file that already existed is expanded back out of its own backup ZIP, through a staging file, so a failed restore can never leave a half-written file either.
- A file that this deployment added is deleted again.
- A folder that this deployment created (including every new parent folder) is removed only if it is empty afterwards, so a folder that already held other files is left alone.
- Backup ZIP files are kept, and files this deployment never touched are never touched by the restore.
- Each file is first compared with the SHA-256 of the content the deployment wrote. A file that has changed since (edited by hand, or replaced by a later deployment) is skipped and reported instead of being overwritten. To go back several deployments on the same target, restore the newest one first.
- If some files cannot be restored (for example a locked file), the restore point stays open and running the restore again finishes only the remaining files.

There are four ways to restore:

1. **Auto restore if deployment has errors** (main window, off by default so existing behaviour is unchanged): when any file fails, everything the deployment already wrote is undone immediately, so the target is never left half old and half new.
2. **Restore Target...** in the result window after a deployment with errors or a cancelled one. After a clean deployment the same button reads **Undo Deployment...**, for when the right files were not the ones deployed.
3. **Restore History** in the main window lists every restore point, newest first; **Restore Files...** restores any of them at any later time.
4. On start-up, a restore point still marked as running belongs to a deployment that never finished. It is marked **Interrupted** and the application offers to open Restore History.

### Choosing which files to restore

**Restore Target...**, **Undo Deployment...** and **Restore Files...** open the same checklist of every file the deployment wrote, showing what restoring it will do, its backup ZIP, its state and a note. Every file that is not restored yet starts ticked; untick what should keep the deployed version, or filter by path and use **Select All**, **Select None** or **Select Failed / Skipped**. **Restore Selected** undoes only the ticked files, still in reverse deployment order and with all the rules above.

- Each file keeps its state: *Pending*, *Restored* (cannot be ticked again, so nothing is undone twice), *Failed* (with the reason; tick it to retry) or *Skipped* (changed since the deployment).
- A changed file is skipped as usual. To restore it anyway, tick **Also restore files that changed after this deployment**; those changes are lost.
- In Restore History, a file that a later deployment wrote again, and that later deployment has not been restored, is not ticked and its note reads *Deployed again later*. Restoring the newer deployment first clears it.
- What has been restored is saved in the restore point, so the checklist can be reopened from either window to restore more, and the restore point is marked restored once its last file is back.

Restore writes its own log next to the deployment log, as `Logs\YYYYMMDD\Restore_YYYYMMDD_HHmmss.log`, and the restore point records when it was restored.

## Log contents and errors

Logs include application/credit, timing, source, target, dry-run state, file actions, backup locations, errors, cancellation state, summary counts, duration, and final status (`SUCCESS`, `COMPLETED WITH ERRORS`, or `CANCELLED BY USER`). Common filesystem failures (access, locks, paths, disk/IO) are captured per file; other eligible files continue to deploy.
