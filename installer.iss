; Map Collector installer (Inno Setup). Installs for the current user, so no administrator is needed
; and the in-app update can replace the files.
#define Name "Map Collector"

[Setup]
AppId={{7C1E5A52-3B0E-4E4B-9F6A-2D8C4A1B9E37}
AppName={#Name}
AppVersion={#Version}
AppPublisher=fentary
AppPublisherURL=https://github.com/fentary/MapCollector
DefaultDirName={localappdata}\Programs\{#Name}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=assets\icon.ico
UninstallDisplayIcon={app}\MapCollector.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
OutputDir=.
OutputBaseFilename=MapCollectorSetup

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"

[Files]
Source: "out\*"; DestDir: "{app}"; Flags: ignoreversion
Source: "assets\icon.ico"; DestDir: "{app}"; DestName: "MapCollector.ico"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\MapCollector.exe"; IconFilename: "{app}\MapCollector.ico"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\MapCollector.exe"; IconFilename: "{app}\MapCollector.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\MapCollector.exe"; Description: "Open {#Name}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: "{app}\*.old"
