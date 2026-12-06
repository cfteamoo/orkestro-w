; Orkestro installer (Inno Setup 6): for the current user, no administrator rights.
; Built by .github/workflows/build.yml: ISCC /DAppVersion=0.1 installer\Orkestro.iss
; The connections file, backups and keys are shared with Orkestro Classic and are never removed.

#ifndef AppVersion
  #define AppVersion "0.0"
#endif

[Setup]
AppId={{6F1C2B7E-3D4A-4E8B-9C21-5A7D0E9F4B63}
AppName=Orkestro
AppVersion={#AppVersion}
AppVerName=Orkestro {#AppVersion}
AppPublisher=cfteamoo
AppPublisherURL=https://github.com/cfteamoo/orkestro-w
AppSupportURL=https://github.com/cfteamoo/orkestro-w/releases
; Not the folder of Orkestro Classic (AppData\Local\Programs\Orkestro): both stay installed side by side.
DefaultDirName={localappdata}\Programs\Orkestro WinUI
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\out
OutputBaseFilename=Orkestro-{#AppVersion}-x64-setup
SetupIconFile=..\src\Orkestro\Assets\Orkestro.ico
UninstallDisplayIcon={app}\Orkestro.exe
UninstallDisplayName=Orkestro
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\out\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Orkestro"; Filename: "{app}\Orkestro.exe"
Name: "{userdesktop}\Orkestro"; Filename: "{app}\Orkestro.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Orkestro.exe"; Description: "{cm:LaunchProgram,Orkestro}"; Flags: nowait postinstall skipifsilent
