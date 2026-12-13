; Inno Setup — Command Palette extension (WinGet EXE)
; Register the MSIX after installation so Command Palette can discover the extension.
; build-exe.ps1 passes the architecture through /DPlatform=x64|arm64.
#ifndef Platform
  #define Platform "x64"
#endif
#define AppVersion "0.1.11.0"
#define ExtensionName "HardwareMonitorExtension"
#define DisplayName "Hardware Monitor (PawnIO)"
#define DeveloperName "zhang-astronaut"
#define MsixBase "HardwareMonitorExtension_" + AppVersion + "_" + Platform

[Setup]
AppId={{3F8A2C91-6B4E-4D2A-9C17-8E5F0A7B4D63}}
AppName={#DisplayName}
AppVersion={#AppVersion}
AppPublisher={#DeveloperName}
DefaultDirName={autopf}\{#ExtensionName}
OutputDir=bin\Release\installer
OutputBaseFilename={#ExtensionName}-Setup-{#AppVersion}-{#Platform}
Compression=lzma
SolidCompression=yes
MinVersion=10.0.19041
PrivilegesRequired=admin
#if Platform == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
; Signed MSIX produced by build-exe.ps1 using the self-signed certificate.
Source: "artifacts\AppPackages\{#MsixBase}_Test\{#MsixBase}.msix"; DestDir: "{app}"; DestName: "HardwareMonitorExtension.msix"; Flags: ignoreversion
; Public signing certificate, imported into TrustedPeople during installation.
Source: "cert\HardwareMonitor.cer"; DestDir: "{app}"; Flags: ignoreversion

; Remove loose deployment files left by version 0.1.4.0 and earlier.
[InstallDelete]
Type: filesandordirs; Name: "{app}\AppPackages"
Type: files; Name: "{app}\*.dll"
Type: files; Name: "{app}\*.exe"
Type: files; Name: "{app}\*.pdb"
Type: files; Name: "{app}\*.json"
Type: files; Name: "{app}\*.pri"
Type: files; Name: "{app}\*.winmd"
Type: files; Name: "{app}\app.manifest"

[Run]
; 1) Import the certificate into machine TrustedPeople; Inno Setup already runs elevated.
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""Import-Certificate -FilePath '{app}\HardwareMonitor.cer' -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null"""; \
  Flags: runhidden

; 2) Register the MSIX as the original user; Add-AppxPackage registers for the current user.
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""Add-AppxPackage -Path '{app}\HardwareMonitorExtension.msix' -ForceApplicationShutdown"""; \
  Flags: runhidden runasoriginaluser

[UninstallRun]
; Remove the package for all users from the elevated uninstaller, then remove its TrustedPeople certificate.
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""Get-AppxPackage -AllUsers HardwareMonitorExtension | Remove-AppxPackage -AllUsers"""; \
  RunOnceId: "RemoveAppxPackage"; Flags: runhidden
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Subject -eq 'CN=HardwareMonitor' | Remove-Item"""; \
  RunOnceId: "RemoveSigningCert"; Flags: runhidden
