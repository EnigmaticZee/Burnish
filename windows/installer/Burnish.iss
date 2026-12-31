; Makes Burnish-Setup.exe, with Inno Setup 6:
;   ISCC /DVersion=1.0.0 /DApp=<folder with Burnish.exe> /DCli=<folder with burnish.exe, the command> /DOut=<folder for the installer> windows\installer\Burnish.iss
; It installs for this person only, so it needs no admin rights.

[Setup]
AppId={{5F0C6C1B-7C0E-4B0A-9A53-3B8C5C1E7D42}
AppName=Burnish
AppVersion={#Version}
AppVerName=Burnish {#Version}
AppPublisher=Polite Owl
AppPublisherURL=https://getburnish.app/
AppSupportURL=https://getburnish.app/
AppCopyright=Copyright (C) 2026 Zee, trading as Polite Owl
VersionInfoVersion={#Version}
VersionInfoDescription=Burnish Setup
PrivilegesRequired=lowest
; Version 1903, the first with .NET Framework 4.8 built in.
MinVersion=10.0.18362
DefaultDirName={localappdata}\Programs\Burnish
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableWelcomePage=no
; Burnish closes itself when asked, below. Setup must never close other programs.
CloseApplications=no
; The command's folder goes on this person's Path, below. This tells Windows, so new terminals see it.
ChangesEnvironment=yes
RestartApplications=no
OutputDir={#Out}
OutputBaseFilename=Burnish-Setup
SetupIconFile=..\src\Burnish.App\Assets\Burnish.ico
UninstallDisplayIcon={app}\Burnish.exe
UninstallDisplayName=Burnish
Compression=lzma2/ultra
SolidCompression=yes
WizardStyle=modern
WizardImageFile=Side.bmp
WizardSmallImageFile=Corner.bmp

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
WelcomeLabel1=Welcome to Burnish
WelcomeLabel2=Burnish finds updates for the apps already on this PC, and installs them once every check passes.%n%nThis puts Burnish {#Version} on this PC, for you only. It takes a few seconds and needs no admin rights.
FinishedHeadingLabel=Burnish is ready
FinishedLabel=Look for the bell by the clock. Click it to see what's new.
ClickFinish=Click Finish to close Setup.

[Tasks]
Name: "startup"; Description: "&Start Burnish with Windows, so it can tell you about updates"; Check: IsNew

[Files]
Source: "{#App}\*"; DestDir: "{app}"; Excludes: "*.pdb,*.xml"; Flags: ignoreversion recursesubdirs
; In a folder of its own: "burnish.exe" and "Burnish.exe" are one name to Windows.
Source: "{#Cli}\*"; DestDir: "{app}\bin"; Excludes: "*.pdb,*.xml"; Flags: ignoreversion recursesubdirs
Source: "..\..\LICENSE"; DestDir: "{app}"; DestName: "Licence.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Burnish"; Filename: "{app}\Burnish.exe"; Comment: "Updates for the apps on this PC"

[Registry]
; The same entry as the app's own "Start with Windows" switch. Only a first install sets it: an update leaves the person's choice alone.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Burnish"; ValueData: """{app}\Burnish.exe"" --minimized"; Tasks: startup; Check: IsNew
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Burnish"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\Burnish.exe"; Description: "Open Burnish now"; Flags: nowait postinstall skipifsilent
; After Burnish has updated itself, start it again, by the clock.
Filename: "{app}\Burnish.exe"; Parameters: "--minimized"; Flags: nowait skipifnotsilent

[UninstallDelete]
; Its settings, the saved catalogue and the kept installers.
Type: filesandordirs; Name: "{localappdata}\Burnish"

[Code]
var
  WasHere, HadCommand, IsQuiet, IsIn: Boolean;

const
  { The app, and the command while it runs. }
  Running = 'Burnish.SingleInstance,Burnish.Command';

function InitializeSetup: Boolean;
begin
  WasHere := FileExists(ExpandConstant('{localappdata}\Programs\Burnish\Burnish.exe'));
  HadCommand := FileExists(ExpandConstant('{localappdata}\Programs\Burnish\bin\burnish.exe'));
  Result := True;
end;

{ This person's Path without the command's folder, and without changing anything else in it. }
function PathWithout(Path, Folder: String): String;
var
  At: Integer;
begin
  Result := ';' + Path + ';';
  At := Pos(';' + Lowercase(Folder) + ';', Lowercase(Result));
  while At > 0 do
  begin
    Delete(Result, At, Length(Folder) + 1);
    At := Pos(';' + Lowercase(Folder) + ';', Lowercase(Result));
  end;
  Result := Copy(Result, 2, Length(Result) - 2);
end;

procedure SetPath(Add: Boolean);
var
  Path, Before, Folder: String;
begin
  Folder := ExpandConstant('{app}\bin');
  if not RegQueryStringValue(HKCU, 'Environment', 'Path', Before) then
  begin
    { A Path that is there but can't be read must not be replaced. }
    if RegValueExists(HKCU, 'Environment', 'Path') then exit;
    Before := '';
  end;
  Path := PathWithout(Before, Folder);
  if Add then
  begin
    if (Path <> '') and (Path[Length(Path)] <> ';') then Path := Path + ';';
    Path := Path + Folder;
  end;
  if Path = Before then exit;
  if Path = '' then
    RegDeleteValue(HKCU, 'Environment', 'Path')
  else
    RegWriteExpandStringValue(HKCU, 'Environment', 'Path', Path);
end;

function IsNew: Boolean;
begin
  Result := not WasHere;
end;

{ Asks a running Burnish to quit and waits for it. It stays when it is in the middle of an update. }
function IsClosed: Boolean;
var
  Code, I: Integer;
begin
  if CheckForMutexes('Burnish.SingleInstance') and FileExists(ExpandConstant('{app}\Burnish.exe')) then
    Exec(ExpandConstant('{app}\Burnish.exe'), '--quit', '', SW_HIDE, ewNoWait, Code);
  for I := 1 to 60 do
  begin
    if not CheckForMutexes(Running) then break;
    Sleep(250);
  end;
  Result := not CheckForMutexes(Running);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  IsQuiet := WizardSilent;
  if IsClosed then
    Result := ''
  else
    Result := 'Burnish is still open, perhaps in the middle of an update. Quit it from the bell by the clock, or let the burnish command finish, then try again.';
end;

procedure CurStepChanged(Step: TSetupStep);
begin
  if Step <> ssPostInstall then exit;
  IsIn := True;
  { Only when the command is new here: whoever took it off their Path doesn't get it back with an update. }
  if not HadCommand then SetPath(True);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then SetPath(False);
end;

{ Burnish quit for its own update. If that didn't work out, the old one goes on by the clock. }
procedure DeinitializeSetup;
var
  Code: Integer;
  Burnish: String;
begin
  Burnish := ExpandConstant('{localappdata}\Programs\Burnish\Burnish.exe');
  if IsQuiet and WasHere and not IsIn and FileExists(Burnish) then
    Exec(Burnish, '--minimized', '', SW_SHOW, ewNoWait, Code);
end;

function InitializeUninstall: Boolean;
begin
  Result := IsClosed;
  if not Result then
    SuppressibleMsgBox('Burnish is still open, perhaps in the middle of an update. Quit it from the bell by the clock, or let the burnish command finish, then try again.', mbError, MB_OK, IDOK);
end;
