; Inno Setup 6.3+ installer for the x64 temperature-focused fork.
; Compile with build-inno-installer.ps1, which stages and verifies the payload.
#ifndef AppVersion
  #error "AppVersion must be supplied by build-inno-installer.ps1"
#endif
#define ExtensionName "HardwareMonitorExtension"
#define DisplayName "Hardware Monitor Temperatures (ymg2006)"

[Setup]
AppId={{F29D43B2-4F87-4B9D-A1F6-AE34B12D6267}
AppName={#DisplayName}
AppVersion={#AppVersion}
AppPublisher=ymg2006
AppPublisherURL=https://github.com/ymg2006/HardwareMonitorCmdPal
AppSupportURL=https://github.com/ymg2006/HardwareMonitorCmdPal
DefaultDirName={autopf}\HardwareMonitorTemperatures
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
OutputDir=artifacts\InnoInstaller
OutputBaseFilename={#ExtensionName}-Setup-{#AppVersion}-x64
Compression=lzma2
SolidCompression=yes
MinVersion=10.0.19041
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
UninstallDisplayName={#DisplayName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "installer\Install-InnoPayload.ps1"; Flags: dontcopy
Source: "artifacts\InnoPayload\PawnIO_setup.exe"; Flags: dontcopy
Source: "installer\Install-InnoPayload.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "artifacts\InnoPayload\HardwareMonitorExtension.msix"; DestDir: "{app}"; Flags: ignoreversion
Source: "artifacts\InnoPayload\HardwareMonitor.cer"; DestDir: "{app}"; Flags: ignoreversion
Source: "artifacts\InnoPayload\TemperatureService\*"; DestDir: "{app}\TemperatureService"; Flags: ignoreversion recursesubdirs createallsubdirs

[Code]
function HelperArgs(const ScriptFile, ActionName: String): String;
begin
  Result := '-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + ScriptFile +
    '" -Action ' + ActionName + ' -InstallRoot "' + ExpandConstant('{app}') + '"';
end;

function RunHelper(const ScriptFile, ActionName, ExtraArgs: String; OriginalUser: Boolean; var ExitCode: Integer): Boolean;
var
  PS: String;
begin
  PS := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
  ExitCode := -1;
  if OriginalUser then
    Result := ExecAsOriginalUser(PS, HelperArgs(ScriptFile, ActionName) + ExtraArgs, '', SW_HIDE, ewWaitUntilTerminated, ExitCode)
  else
    Result := Exec(PS, HelperArgs(ScriptFile, ActionName) + ExtraArgs, '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
  Log('Hardware Monitor helper ' + ActionName + ' exit code: ' + IntToStr(ExitCode));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  if CompareText(ExpandConstant('{app}'), ExpandConstant('{autopf}\HardwareMonitorTemperatures')) <> 0 then
  begin
    Result := 'The installation directory must remain in the protected Program Files location.';
    Exit;
  end;
  ExtractTemporaryFile('Install-InnoPayload.ps1');
  ExtractTemporaryFile('PawnIO_setup.exe');
  if not RunHelper(ExpandConstant('{tmp}\Install-InnoPayload.ps1'), 'Prepare',
      ' -PawnIOInstaller "' + ExpandConstant('{tmp}\PawnIO_setup.exe') + '"', False, Code) then
    Result := 'Could not start the prerequisite and service checks.'
  else if Code = 3010 then
  begin
    NeedsRestart := True;
    Result := 'PawnIO requires a restart. Restart Windows and run Setup again.';
  end
  else if Code <> 0 then
    Result := 'Prerequisite or conflicting installation check failed. See the Setup log and ensure other Hardware Monitor versions are removed.';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
  Helper: String;
begin
  if CurStep = ssPostInstall then
  begin
    Helper := ExpandConstant('{app}\Install-InnoPayload.ps1');
    if (not RunHelper(Helper, 'Install', '', False, Code)) or (Code <> 0) then
      RaiseException('Temperature service installation failed. See the Setup log.');
    if (not RunHelper(Helper, 'Register', '', True, Code)) or (Code <> 0) then
      RaiseException('Command Palette MSIX registration failed. See the Setup log.');
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    if (not RunHelper(ExpandConstant('{app}\Install-InnoPayload.ps1'), 'Remove', '', False, Code)) or (Code <> 0) then
      RaiseException('Could not remove the owned temperature service or MSIX. See the uninstall log.');
  end;
end;
