# Arşivim

Arşivim is an offline-first digital asset manager for Windows. It indexes photos, videos, and music in folders you choose and keeps the catalog on your computer. The original files stay in place.

## Features

- Browse your archive by timeline or folder, including nested folders. Search, sort, and filter by media type.
- View photos and videos, and play indexed music with artwork, metadata, and playlists.
- Find duplicates, browse geotagged media, and back up or restore the local catalog.
- Use the interface in English or Turkish.

Arşivim uses C#, .NET 10, .NET MAUI, the Windows App SDK, and SQLite with Entity Framework Core.

## Install on Windows

Run `Arsivim-Setup-1.0.0-x64.exe` on Windows 10 version 1809 or later, or Windows 11, on an x64 system. Choose English or Turkish and follow the setup wizard. The installer includes .NET and the Windows App SDK and installs offline for the current user. Open **Arşivim** from the Start menu. Setup also offers an optional desktop shortcut.

Run a newer installer over the existing installation to upgrade. Use Windows **Settings → Apps** to uninstall. Your catalog, settings, and playlists are retained under `%LOCALAPPDATA%\PersonalDAM`. Original media remains in the folders you selected.

## Build from source

Use the .NET 10 SDK specified in `global.json` on Windows. The installer requires Inno Setup 7.1.1 or later with the Turkish translation installed. Run the following in PowerShell from the project root.

```powershell
dotnet workload restore PersonalDAM.slnx
dotnet restore PersonalDAM.slnx -p:Configuration=Release
dotnet build PersonalDAM.slnx -c Debug --no-restore
dotnet build PersonalDAM.slnx -c Release --no-restore
dotnet test tests/PersonalDAM.Tests -c Release --no-build
dotnet publish src/PersonalDAM.Desktop/PersonalDAM.Desktop.csproj -c Release -r win-x64 --self-contained -o publish/1.0.0/win-x64
```

Use a fresh `publish/1.0.0/win-x64` directory when packaging a release. The build script copies dependency notices from the restored packages and invokes Inno Setup. Run it with `ISCC.exe` on your `PATH`, or pass the compiler path with `-Compiler`.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\installer\Build-Installer.ps1
```

The installer is written to `artifacts/installer/`. To run the unpackaged build, keep the full `publish/1.0.0/win-x64` folder together and launch `PersonalDAM.Desktop.exe` from it.
