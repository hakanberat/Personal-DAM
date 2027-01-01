#define AppName "Arşivim"
#define AppPublisher "Hakan Berat Demircan"
#define AppExeName "PersonalDAM.Desktop.exe"
#define AppVersion "1.0.1"
#define PublishDir "..\publish\" + AppVersion + "\win-x64"
#define PublishPath AddBackslash(SourcePath) + PublishDir + "\"

#if GetVersionNumbersString(PublishPath + AppExeName) != AppVersion + ".0"
  #error Publish the matching Release application before compiling the installer.
#endif
#if !FileExists(PublishPath + "coreclr.dll") || !FileExists(PublishPath + "Microsoft.UI.Xaml.dll") || !FileExists(PublishPath + "e_sqlite3.dll")
  #error The publish directory is missing self-contained runtime files.
#endif

[Setup]
; Keep this ID stable so future versions update the same installation.
AppId={{09B179A7-2EE2-4D36-A83F-30138FC190AD}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
VersionInfoVersion={#AppVersion}
VersionInfoProductVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoProductName={#AppName}
SetupArchitecture=x64
MinVersion=10.0.17763
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Arsivim
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
RestartApplications=no
SetupIconFile={#PublishDir}\appicon.ico
UninstallDisplayIcon={app}\{#AppExeName}
OutputDir=..\artifacts\installer
OutputBaseFilename=Arsivim-Setup-{#AppVersion}-x64
WizardStyle=modern
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; SQLite and settings live outside {app}. Only ship application payloads.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb,*.db,*.db-*,*.sqlite,*.sqlite-*,*.sqlite3,*.sqlite3-*,*.log"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
