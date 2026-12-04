#ifndef MyAppVersion
  #define MyAppVersion "0.1.2"
#endif

#ifndef SourceDir
  #define SourceDir "..\release-stage"
#endif

#ifndef OutputDir
  #define OutputDir "..\release-out"
#endif

[Setup]
AppId={{8F4C2E1B-3A7D-4C9E-B2A1-34EE8457F010}
AppName=Flowmodoro
AppVersion={#MyAppVersion}
AppPublisher=Vihaan
AppPublisherURL=https://github.com/vihaan404/flowmodoro
AppSupportURL=https://github.com/vihaan404/flowmodoro/issues
DefaultDirName={autopf}\Flowmodoro
UsePreviousAppDir=yes
PrivilegesRequired=lowest
DisableWelcomePage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\Flowmodoro\app.ico
UninstallDisplayIcon={app}\Flowmodoro.exe
UninstallDisplayName=Flowmodoro
OutputDir={#OutputDir}
OutputBaseFilename=Flowmodoro-Setup
CloseApplications=force
CloseApplicationsFilter=Flowmodoro.exe

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Flowmodoro"; Filename: "{app}\Flowmodoro.exe"
Name: "{autodesktop}\Flowmodoro"; Filename: "{app}\Flowmodoro.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Flowmodoro.exe"; Description: "Launch Flowmodoro"; Flags: nowait postinstall skipifsilent

[Code]
const
  EVENT_MODIFY_STATE = $0002;

function OpenEvent(dwDesiredAccess: DWORD; bInheritHandle: BOOL; lpName: string): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(hEvent: THandle): BOOL;
  external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(hObject: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';

procedure SignalGracefulClose();
var
  hEvent: THandle;
begin
  hEvent := OpenEvent(EVENT_MODIFY_STATE, False, 'Flowmodoro-Close-Event-34ee8457');
  if hEvent <> 0 then
  begin
    SetEvent(hEvent);
    CloseHandle(hEvent);
    Sleep(1200);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  SignalGracefulClose();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  SignalGracefulClose();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  RunVal: string;
  InstalledExe: string;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    if RegQueryStringValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Flowmodoro', RunVal) then
    begin
      InstalledExe := ExpandConstant('{app}\Flowmodoro.exe');
      if CompareText(RemoveQuotes(Trim(RunVal)), InstalledExe) = 0 then
      begin
        RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Flowmodoro');
      end;
    end;
  end;
end;
