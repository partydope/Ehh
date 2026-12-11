[Setup]
AppName=Ehh
AppVersion=1.0.0
DefaultDirName={autopf}\Ehh
DefaultGroupName=Ehh
UninstallDisplayIcon={app}\Ehh.exe
SetupIconFile=icon.ico
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=dist
OutputBaseFilename=Ehh-Setup

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"; Flags: unchecked
Name: "startup"; Description: "Start Ehh when Windows starts"; GroupDescription: "Startup:"; Flags: unchecked

[Files]
Source: "publish\Ehh.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Ehh"; Filename: "{app}\Ehh.exe"
Name: "{autodesktop}\Ehh"; Filename: "{app}\Ehh.exe"; Tasks: desktopicon
Name: "{userstartup}\Ehh"; Filename: "{app}\Ehh.exe"; Tasks: startup

[Run]
Filename: "{app}\Ehh.exe"; Description: "Launch Ehh"; Flags: nowait postinstall skipifsilent
