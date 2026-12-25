; Inno Setup script for URL Monitor.
; Build with build-installer.ps1, which passes /DMyAppVersion=<version>.
; The result is dist\URLMonitor-Setup-<version>.exe.

#ifndef MyAppVersion
  #define MyAppVersion "1.0.2"
#endif

#define MyAppName "URL Monitor"
#define MyAppPublisher "Kevwag"
#define MyAppURL "https://kevwag.github.io"
#define MyAppExeName "UrlMonitor.exe"

[Setup]
; A stable AppId lets future installers upgrade the same installation.
AppId={{B6E9D4B0-6C2F-4C55-9A6F-4F0E2C7A1D31}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup
VersionInfoCompany={#MyAppPublisher}
VersionInfoCopyright=Copyright (C) {#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.10240
OutputDir=..\dist
OutputBaseFilename=URLMonitor-Setup-{#MyAppVersion}
SetupIconFile=..\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; A running instance is closed by [Code] instead of AppMutex/Restart Manager, so
; silent updates (winget, UniGetUI, etc.) never stop to ask the user to close it.
CloseApplications=no
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\dist\UrlMonitor.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Run URL Monitor when the user signs in. HKA maps to HKLM for the standard
; all-users install and to HKCU for a per-user install. Removed by the uninstaller.
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue

[Run]
; If URL Monitor was running before setup, always start the new copy again after
; installing (including silent/unattended updates) so monitoring and logging resume.
Filename: "{app}\{#MyAppExeName}"; Flags: nowait; Check: ShouldRestartApp
; On a fresh interactive install, offer to launch the app on the Finish page.
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent; Check: ShouldOfferLaunch

[Code]
var
  WasRunningBeforeInstall: Boolean;

{ Stops every UrlMonitor.exe process with taskkill. Returns True if at least one
  instance was found and terminated. taskkill exits with 0 when it terminated a
  process and 128 when no matching process exists. }
function StopRunningApp(): Boolean;
var
  ResultCode: Integer;
  Attempt: Integer;
  KilledAny: Boolean;
begin
  KilledAny := False;
  for Attempt := 1 to 10 do
  begin
    if not Exec(
      ExpandConstant('{sys}\taskkill.exe'),
      '/IM UrlMonitor.exe /F',
      '',
      SW_HIDE,
      ewWaitUntilTerminated,
      ResultCode) then
      Break;

    if ResultCode = 0 then
    begin
      KilledAny := True;
      Sleep(300);
    end
    else if ResultCode = 128 then
      Break
    else
      Sleep(300);
  end;

  Result := KilledAny;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
  begin
    { Close a running copy right before the new files are written. This lets upgrades
      run unattended; the [Run] section restarts the app afterwards if it was running. }
    WasRunningBeforeInstall := StopRunningApp();
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    { Do not let a running tray app block uninstallation; never restart it here. }
    StopRunningApp();
  end;
end;

function ShouldRestartApp(): Boolean;
begin
  Result := WasRunningBeforeInstall;
end;

function ShouldOfferLaunch(): Boolean;
begin
  Result := not WasRunningBeforeInstall;
end;
