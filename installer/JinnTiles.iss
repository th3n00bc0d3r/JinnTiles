; Builds publish\JinnTiles-Setup.exe from the folder build in publish\app. See the README.
#define Exe "JinnTiles.exe"
#define Id "{7C1B0D0E-5B0B-4C53-9B0D-2B6E6C6A41F7}"
#define Source "..\publish\app"
#define FullVersion GetVersionNumbersString(Source + "\" + Exe)
#define Version Copy(FullVersion, 1, RPos(".", FullVersion) - 1)

[Setup]
AppId={{#Id}
AppName=Jinn Tiles
AppVersion={#Version}
AppPublisher=Jinn Tiles
AppPublisherURL=https://github.com/th3n00bc0d3r/JinnTiles
VersionInfoVersion={#FullVersion}
DefaultDirName={autopf}\JinnTiles
; The app may start as administrator, so it must stay in a folder only administrators can change.
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\publish
OutputBaseFilename=JinnTiles-Setup
SetupIconFile=..\src\JinnTiles\Assets\jinn-tiles.ico
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName=Jinn Tiles
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
; The app is closed in PrepareToInstall: it has no ordinary window to close politely.
CloseApplications=no

[Tasks]
Name: startup; Description: "Start Jinn Tiles when I sign in"
Name: admin; Description: "Run as administrator, so it can also tile administrator windows"; Flags: unchecked

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Jinn Tiles"; Filename: "{app}\{#Exe}"

[Run]
Filename: "{app}\{#Exe}"; Description: "Start Jinn Tiles"; Flags: postinstall nowait skipifsilent runasoriginaluser
Filename: "{app}\{#Exe}"; Flags: nowait runasoriginaluser; Check: RestartAfterSilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#Exe}"; Flags: runhidden; RunOnceId: "Close"
Filename: "{app}\{#Exe}"; Parameters: "--task remove"; Flags: runhidden; RunOnceId: "Task"
Filename: "{app}\{#Exe}"; Parameters: "--run-key off"; Flags: runhidden; RunOnceId: "RunKey"

[Code]
var
  WasRunning, TasksPreset, KeepRunKey, StartupBefore: Boolean;

function RestartAfterSilent: Boolean;
begin
  Result := WizardSilent and WasRunning;
end;

{ Whether the administrator task exists, and whether it starts the app at sign-in. }
function ReadTask(var AtSignIn: Boolean): Boolean;
var
  Service: Variant;
begin
  Result := False;
  try
    Service := CreateOleObject('Schedule.Service');
    Service.Connect;
    AtSignIn := Service.GetFolder('\').GetTask('JinnTiles').Definition.Triggers.Item(1).Enabled;
    Result := True;
  except
    { No such task. }
  end;
end;

{ Updating keeps what the user has now, which they may have changed from the app's menu since the
  last setup. Tasks named on the command line win. Also called in silent installs. }
procedure CurPageChanged(CurPageID: Integer);
var
  AtSignIn: Boolean;
begin
  if (CurPageID <> wpSelectTasks) or TasksPreset then Exit;
  TasksPreset := True;
  if ExpandConstant('{param:TASKS|*}') <> '*' then Exit;
  if ReadTask(AtSignIn) then
  begin
    if AtSignIn then WizardSelectTasks('admin,startup') else WizardSelectTasks('admin,!startup');
  end
  else if RegKeyExists(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#Id}_is1') then
  begin
    { Setup may run as another user, whose Run key says nothing, so leave the key alone if nothing changes. }
    KeepRunKey := True;
    StartupBefore := WizardIsTaskSelected('startup');
  end;
end;

{ Settings are saved as they change, so closing the app this way loses nothing. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  WasRunning := Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#Exe}', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
  if WasRunning then Sleep(1000); { Let Windows release the files. }
  Result := '';
end;

procedure Configure(Params: String; AsUser: Boolean);
var
  Code: Integer;
  Ok: Boolean;
begin
  if AsUser then
    Ok := ExecAsOriginalUser(ExpandConstant('{app}\{#Exe}'), Params, '', SW_HIDE, ewWaitUntilTerminated, Code)
  else
    Ok := Exec(ExpandConstant('{app}\{#Exe}'), Params, '', SW_HIDE, ewWaitUntilTerminated, Code);
  Log(Format('Configure %s: started=%d code=%d', [Params, Ord(Ok), Code]));
  if not Ok or (Code <> 0) then
    SuppressibleMsgBox('Jinn Tiles is installed, but its startup option could not be set. You can change it from the Jinn Tiles menu.', mbError, MB_OK, IDOK);
end;

function OnOff(On: Boolean): String;
begin
  if On then Result := 'on' else Result := 'off';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Admin, Startup: Boolean;
begin
  if CurStep <> ssPostInstall then Exit;
  Admin := WizardIsTaskSelected('admin');
  Startup := WizardIsTaskSelected('startup');
  if Admin then Configure('--task ' + OnOff(Startup), False) else Configure('--task remove', False);
  if KeepRunKey and not Admin and (Startup = StartupBefore) then Exit;
  Configure('--run-key ' + OnOff(Startup and not Admin), True);
end;
