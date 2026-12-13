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
; No folder page: "Ready to install" shows the folder with a "Change…" button (owner, 0.32), at the
; first installation and at every update; by default an update goes where Orkestro is installed
; (no "the folder already exists" question). 0.1's folder (Programs\Orkestro WinUI) is replaced by
; the default one in InitializeWizard below.
UsePreviousAppDir=yes
DirExistsWarning=no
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
en.InstallInto=Install into:
ru.InstallInto=Папка установки:
en.ChangeFolder=Change…
ru.ChangeFolder=Изменить…
en.ChooseFolder=Choose the folder for Orkestro (a folder "Orkestro" is made inside it unless it is one):
ru.ChooseFolder=Выберите папку для Orkestro (внутри будет папка «Orkestro», если выбранная называется иначе):
en.DataKept=Connections, settings and backups are kept apart (Documents\Orkestro, %APPDATA%\Orkestro) and stay as they are.
ru.DataKept=Подключения, настройки и резервные копии хранятся отдельно (Документы\Orkestro, %APPDATA%\Orkestro) и не меняются.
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
; "Update" in the app runs this installer without its pages (/SILENT ... /restart=1): Orkestro starts again.
Filename: "{app}\Orkestro.exe"; Flags: nowait; Check: RestartAfterUpdate

[Code]
var
  DirShown: TNewEdit;
  OldDir: String;

// Started by "Update" in the app (0.63): quietly, and Orkestro is started again at the end.
function RestartAfterUpdate: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:restart|0}') = '1');
end;

// An update: Orkestro is installed already (its folder is known from the previous installation).
function IsUpdate: Boolean;
begin
  Result := WizardForm.PrevAppDir <> '';
end;

// A folder of Orkestro's own: one not called Orkestro gets an "Orkestro" folder inside it (as the
// folder page would add), so that the program never lands straight in a drive or a folder of others.
function OwnFolder(Dir: String): String;
begin
  Dir := RemoveBackslashUnlessRoot(Dir);
  if CompareText(ExtractFileName(Dir), 'Orkestro') <> 0 then
    Dir := AddBackslash(Dir) + 'Orkestro';
  Result := Dir;
end;

procedure ChangeClick(Sender: TObject);
var
  Dir: String;
begin
  Dir := WizardForm.DirEdit.Text;
  if BrowseForFolder(CustomMessage('ChooseFolder'), Dir, True) then
  begin
    WizardForm.DirEdit.Text := OwnFolder(Dir);
    DirShown.Text := WizardForm.DirEdit.Text;
  end;
end;

procedure InitializeWizard;
var
  DirLabel, DataNote: TNewStaticText;
  ChangeButton: TNewButton;
begin
  OldDir := WizardForm.PrevAppDir;
  // 0.1 went into Programs\Orkestro WinUI by default: an update from it goes to Programs\Orkestro.
  if SameText(RemoveBackslashUnlessRoot(WizardForm.DirEdit.Text), ExpandConstant('{localappdata}\Programs\Orkestro WinUI')) then
    WizardForm.DirEdit.Text := ExpandConstant('{localappdata}\Programs\Orkestro');

  // "Ready to install": the folder and "Change…" in place of the summary.
  DirLabel := TNewStaticText.Create(WizardForm);
  DirLabel.Parent := WizardForm.ReadyPage;
  DirLabel.Caption := CustomMessage('InstallInto');
  DirLabel.Left := WizardForm.ReadyMemo.Left;
  DirLabel.Top := WizardForm.ReadyMemo.Top;

  ChangeButton := TNewButton.Create(WizardForm);
  ChangeButton.Parent := WizardForm.ReadyPage;
  ChangeButton.Caption := CustomMessage('ChangeFolder');
  ChangeButton.Width := WizardForm.NextButton.Width + ScaleX(12);
  ChangeButton.Height := WizardForm.NextButton.Height;
  ChangeButton.Left := WizardForm.ReadyMemo.Left + WizardForm.ReadyMemo.Width - ChangeButton.Width;
  ChangeButton.Top := DirLabel.Top + DirLabel.Height + ScaleY(6);
  ChangeButton.OnClick := @ChangeClick;

  DirShown := TNewEdit.Create(WizardForm);
  DirShown.Parent := WizardForm.ReadyPage;
  DirShown.ReadOnly := True;
  DirShown.Left := WizardForm.ReadyMemo.Left;
  DirShown.Width := ChangeButton.Left - DirShown.Left - ScaleX(8);
  DirShown.Top := ChangeButton.Top + (ChangeButton.Height - DirShown.Height) div 2;

  DataNote := TNewStaticText.Create(WizardForm);
  DataNote.Parent := WizardForm.ReadyPage;
  DataNote.AutoSize := False;
  DataNote.WordWrap := True;
  DataNote.Left := WizardForm.ReadyMemo.Left;
  DataNote.Top := ChangeButton.Top + ChangeButton.Height + ScaleY(14);
  DataNote.Width := WizardForm.ReadyMemo.Width;
  DataNote.Height := ScaleY(44);
  DataNote.Caption := CustomMessage('DataKept');
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpReady then
  begin
    WizardForm.ReadyMemo.Visible := False;
    DirShown.Text := WizardForm.DirEdit.Text;
  end;
end;

// The folder is on "Ready to install" (with "Change…"): no folder page. An update keeps the
// desktop icon of the first installation: no tasks page either.
function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = wpSelectDir) or (IsUpdate and (PageID = wpSelectTasks));
end;

// Moved at an update: the old program folder goes (only Orkestro's own one, with Orkestro.exe and
// without the old Electron app; never one inside the new folder or holding it). The connections,
// settings and backups are elsewhere.
procedure CurStepChanged(CurStep: TSetupStep);
var
  Old, NewDir: String;
begin
  if (CurStep <> ssPostInstall) or (OldDir = '') then Exit;
  Old := RemoveBackslashUnlessRoot(OldDir);
  NewDir := RemoveBackslashUnlessRoot(ExpandConstant('{app}'));
  if SameText(Old, NewDir) then Exit;
  if (Pos(Lowercase(AddBackslash(Old)), Lowercase(AddBackslash(NewDir))) = 1) or
     (Pos(Lowercase(AddBackslash(NewDir)), Lowercase(AddBackslash(Old))) = 1) then Exit;
  if (not FileExists(AddBackslash(Old) + 'Orkestro.exe')) or FileExists(AddBackslash(Old) + 'resources\app.asar') then Exit;
  Log('Orkestro moved: removing the old program folder ' + Old);
  if not DelTree(Old, True, True, True) then Log('The old program folder was not removed completely');
end;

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
