# AutoDeployFile Portable

Created by: NeOniTrouS

## Overview

AutoDeployFile Portable is a Windows x64 WPF application for safely deploying a source folder into a target folder. It is designed for patch and application deployments and never changes source files.

## Features

- Browse or drag-and-drop a source folder; files are scanned recursively with complete relative paths.
- Select individual files in the grid and inspect each exact destination, collision state, and action.
- Deploy new files and, before every overwrite, create a Windows Explorer-compatible ZIP backup in the target file's own folder.
- Backup names use `Original_YYYYMMDDHHMMSS.zip`, with `_01`, `_02`, and so on to prevent collisions. Each ZIP contains the original filename.
- Dry Run analyzes files, existing targets, and directories that would be created without creating target folders, ZIPs, or copies.
- Responsive asynchronous scanning, archiving, and copying; per-file errors are recorded and do not stop other files.
- A unique detailed log is written for every deployment under `Logs\\YYYYMMDD\\Deploy_YYYYMMDD_HHmmss.log` alongside the EXE.

## Build and run

Open `AutoDeployFilePortable.sln` in Visual Studio 2022 with the .NET 8 SDK, or run:

```powershell
dotnet build AutoDeployFilePortable.sln -c Release
dotnet run --project AutoDeployFilePortable
```

The dependency-free verification harness can be run with:

```powershell
dotnet run --project AutoDeployFilePortable.Tests -c Release
```

## Publish the portable EXE

```powershell
dotnet publish AutoDeployFilePortable -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

The portable output is `publish\\AutoDeployFilePortable.exe`. It carries the .NET runtime and uses only .NET's built-in ZIP implementation; no installer, .NET installation, or third-party compression utility is required.

## Using the application

1. Browse for, or drag one folder into, **Source Folder**.
2. Choose **Target Folder**. It can be absent; deployment creates needed directories when permitted.
3. Review/select files. File identity is always the full relative path, so `bin\\App.dll` and `Content\\App.dll` stay separate.
4. Optionally select **Dry Run** to inspect the operation safely.
5. Click **Deploy**, verify the confirmation summary, and confirm.

For existing target files, the application first archives the exact old file. It never overwrites the target if that archive fails. If copying then fails, the completed backup is intentionally retained. Clear only resets the application screen: it never removes deployed files, backups, or logs.

## Log contents and errors

Logs include application/credit, timing, target, dry-run state, file actions, backup locations, errors, summary counts, duration, and final status. Common filesystem failures (access, locks, paths, disk/IO) are captured per file; other eligible files continue to deploy.
