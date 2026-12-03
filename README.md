# WinRemain

A Windows backup & restore tool built with WinUI 3 (.NET 10).

It packs everything you would want back after a clean reinstall into a single, self-describing backup folder: installed applications, Start menu, user folders, Program Files, ProgramData, fonts, themes, drivers, startup entries, file associations, context-menu entries, environment variables and Wi-Fi profiles.

## Features

- **TrustedInstaller elevation, built in.** No external `NSudo` executable. After starting as administrator, the app launches its own helper through a `winlogon` SYSTEM token; the helper obtains the `TrustedInstaller.exe` service token and runs `robocopy` / `reg` / `pnputil` / `netsh` as TrustedInstaller. Protected locations that even an administrator cannot read (for example `C:\Windows\CSC`) are backed up successfully.
- **Per-item failure prompts.** When a single backup item fails, a dialog appears immediately offering **Retry**, **Skip**, or **Cancel all** — instead of a single "backup failed" message after the whole run.
- **Tri-state checkboxes.** The item tree supports an indeterminate (dash) state for parent nodes, drawn with an overlay so it stays readable in both light and dark themes.
- **Backup detection & restore.** Reads `manifest.json` from a backup folder and restores every item, showing size and status per entry.
- **English and Simplified Chinese UI**, light/dark theme follows the system.

## Repository layout

```
winui/                  WinUI 3 front end and all business logic
  Program.cs            Custom entry point (supports the --ti-helper child-process mode)
  TrustedInstaller.cs   Managed elevation (P/Invoke)
  BackupRunner.cs       Backup engine (robocopy / reg / pnputil / netsh)
  Restore.cs            Restore engine
  MainWindow.xaml(.cs)  Main window
  *Catalog.cs           Per-category item enumerators
src/                    Legacy Win32 C++ implementation (superseded, kept for reference)
tools/make_icon.py      Generates the icon and multi-size .ico with Pillow
assets/                 Icon sources
```

## Build

```bat
build.bat
```

which is equivalent to:

```bat
dotnet publish winui\WinRemain.csproj -c Release -o dist
```

The output is `dist\WinRemain.exe`. The build is framework-dependent for .NET, so the **.NET 10 Desktop Runtime** must be installed on the target machine; the Windows App SDK is bundled.

## Usage

1. The app requests administrator rights (UAC) on startup.
2. On the **Backup** page, tick the items you want and choose a destination folder.
3. Tick **Elevate** to run as TrustedInstaller — this covers more protected paths but is slower.
4. Click **Start backup**. To restore, switch to the **Restore** page and pick a backup folder.

## Notes

The default backup destination is `D:\SystemBackup` and can be changed in the UI; settings are stored in `config.json` next to the executable.

## License

Licensed under the **Apache License, Version 2.0**. See [LICENSE](LICENSE) for the full text.

```
Copyright 2026 Alfgarda

Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

    http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
```
