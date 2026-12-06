; Orkestro installer (Inno Setup 6): for the current user, no administrator rights.
; Built by .github/workflows/build.yml: ISCC /DAppVersion=0.1 installer\Orkestro.iss
; The connections file, backups and keys (Documents\Orkestro, %APPDATA%\Orkestro) are never removed.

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
DefaultDirName={localappdata}\Programs\Orkestro
; 0.1 was installed into Programs\Orkestro WinUI by default; updates go to Programs\Orkestro.
UsePreviousAppDir=no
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

[CustomMessages]
en.OldElectronHere=The old Orkestro (the Electron version) is installed in this folder:%n%n%1%n%nUninstall it first (Settings → Apps → Installed apps → Orkestro), then run this installer again. Your connections are not affected.
ru.OldElectronHere=В этой папке установлен старый Orkestro (Electron-версия):%n%n%1%n%nСначала удалите его («Параметры» → «Приложения» → «Установленные приложения» → Orkestro), затем запустите установщик снова. Подключения при этом не пострадают.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Where 0.1 went by default.
Type: filesandordirs; Name: "{localappdata}\Programs\Orkestro WinUI"

[Files]
Source: "..\out\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Orkestro"; Filename: "{app}\Orkestro.exe"
Name: "{userdesktop}\Orkestro"; Filename: "{app}\Orkestro.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Orkestro.exe"; Description: "{cm:LaunchProgram,Orkestro}"; Flags: nowait postinstall skipifsilent

[Code]
// The old Electron Orkestro lived in the same folder (before it became Orkestro Classic): mixing
// the two would let its uninstaller delete this app. It has resources\app.asar; this app doesn't.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Dir: String;
begin
  Result := '';
  Dir := ExpandConstant('{app}');
  if FileExists(AddBackslash(Dir) + 'resources\app.asar') then
    Result := FmtMessage(CustomMessage('OldElectronHere'), [Dir]);
end;
