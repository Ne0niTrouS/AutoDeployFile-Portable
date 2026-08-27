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
- Restore the target after a deployment that failed or was cancelled: overwritten files come back out of their backup ZIPs and newly added files are removed again.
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

## Restoring after a failed or cancelled deployment

When a deployment ends with errors or is cancelled part way through, the result window shows a **Restore Target** button. It undoes exactly what that deployment wrote, in reverse order:

- A file that already existed is expanded back out of its own backup ZIP, through a staging file, so a failed restore can never leave a half-written file either.
- A file that this deployment added is deleted again.
- A folder that this deployment created is removed only if it is empty afterwards, so a folder that already held other files is left alone.
- Backup ZIP files are kept, and files this deployment never touched are never touched by the restore.

Restore writes its own log next to the deployment log, as `Logs\YYYYMMDD\Restore_YYYYMMDD_HHmmss.log`. The button disappears once it has run, because the archives have already been put back and a second pass would only report files it has already removed as missing.

The button does not appear for a dry run, which wrote nothing, or for a deployment that finished without errors.

## Log contents and errors

Logs include application/credit, timing, source, target, dry-run state, file actions, backup locations, errors, cancellation state, summary counts, duration, and final status (`SUCCESS`, `COMPLETED WITH ERRORS`, or `CANCELLED BY USER`). Common filesystem failures (access, locks, paths, disk/IO) are captured per file; other eligible files continue to deploy.
