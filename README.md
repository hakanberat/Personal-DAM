# Arşivim

Arşivim is an offline-first digital asset manager for Windows. It indexes photos, videos, and music in folders you choose and keeps the catalog on your computer. The original files stay in place.

## Features

- Index multiple folders and browse their original hierarchy, including nested folders. Search, sort, and filter by media type and date.
- View photos and videos and play music with artwork, metadata, and playlists. Music playback continues across gallery pages.
- Find duplicates, browse geotagged media on an offline map, and back up or restore the catalog.
- Use the interface in English or Turkish with light and dark themes.

## Architecture

The Windows app uses C#, .NET 10, .NET MAUI, and the Windows App SDK. `PersonalDAM.Desktop` contains the UI and view models. `PersonalDAM.Core` defines catalog and playback rules. `PersonalDAM.Infrastructure` handles SQLite through Entity Framework Core, scanning, thumbnails, and native media access.

## Install on Windows

Use Windows 10 version 1809 or later, or Windows 11, on an x64 system. Download and run the [Arşivim 1.0.0 installer](https://github.com/hakanberat/Personal-DAM/releases/download/v1.0.0/Arsivim-Setup-1.0.0-x64.exe). Choose English or Turkish and follow the setup wizard. The installer includes .NET and the Windows App SDK and installs offline for the current user. Open **Arşivim** from the Start menu. Setup also offers an optional desktop shortcut.

Run a newer installer over the existing installation to upgrade. Use Windows **Settings → Apps** to uninstall. The SQLite catalog, settings, and playlists are stored in `%LOCALAPPDATA%\PersonalDAM\Database\PersonalDAM.db` and are retained during upgrades and uninstallation. Thumbnails are cached under `%LOCALAPPDATA%\PersonalDAM\Cache`. Original media remains in the folders you selected.

## Build from source

Use the .NET 10 SDK specified in `global.json` on Windows. The installer requires Inno Setup 7.1.1 or later with the Turkish translation installed. Run the following in PowerShell from the project root.

```powershell
dotnet workload restore PersonalDAM.slnx
dotnet restore PersonalDAM.slnx --configfile NuGet.Config -p:Configuration=Debug
dotnet build PersonalDAM.slnx -c Debug --no-restore
dotnet restore PersonalDAM.slnx --configfile NuGet.Config -p:Configuration=Release
dotnet build PersonalDAM.slnx -c Release --no-restore
dotnet test tests/PersonalDAM.Tests -c Release --no-build
dotnet publish src/PersonalDAM.Desktop/PersonalDAM.Desktop.csproj -c Release -r win-x64 --self-contained -o publish/1.0.0/win-x64
```

Use a fresh `publish/1.0.0/win-x64` directory when packaging a release. The build script copies dependency notices from the restored packages and invokes Inno Setup. Run it with `ISCC.exe` on your `PATH`, or pass the compiler path with `-Compiler`.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\installer\Build-Installer.ps1
```

The installer is written to `artifacts/installer/`. To run the unpackaged build, keep the full `publish/1.0.0/win-x64` folder together and launch `PersonalDAM.Desktop.exe` from it.
