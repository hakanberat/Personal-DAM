# Arşivim

An offline Windows digital asset manager for photos, videos and music. It indexes selected folders in a local SQLite catalog without moving or modifying the original files.

- Browse the original folder hierarchy, search and filter media.
- View photos and videos, play music and manage playlists.
- Find duplicates, explore geotagged media on an offline map, and back up or restore the catalog.
- English and Turkish; light and dark themes.

**Stack:** C#, .NET 10, .NET MAUI, Windows App SDK, EF Core and SQLite.

## Download

[Download the Windows x64 installer](https://github.com/hakanberat/Personal-DAM/releases/latest)

Windows 10 version 1809 or later, or Windows 11. The installer includes the runtimes, installs offline for the current user, and is unsigned. Catalog data in `%LOCALAPPDATA%\PersonalDAM` is retained during upgrade and uninstall.

Each installer corresponds to its tagged release. `main` may contain unreleased source changes.

## Build from source

Use the .NET SDK in `global.json` on Windows with the MAUI workload. From the project root:

```powershell
dotnet workload restore PersonalDAM.slnx
dotnet restore PersonalDAM.slnx --configfile NuGet.Config -p:Configuration=Release
dotnet build PersonalDAM.slnx -c Release --no-restore
dotnet test tests/PersonalDAM.Tests -c Release --no-build
dotnet publish src/PersonalDAM.Desktop/PersonalDAM.Desktop.csproj -c Release -r win-x64 --self-contained -o publish/1.0.1/win-x64
```

Open `PersonalDAM.Desktop.exe` from the full publish folder. To package the installer, use Inno Setup 7.1.1 or later with its Turkish translation and run:

```powershell
powershell.exe -NoProfile -File .\installer\Build-Installer.ps1
```

The Windows CI build verifies the installer and runs the tests. The native audio playback test is excluded only on hosted runners with no default audio render endpoint; it remains enabled on Windows PCs with audio hardware.
