# Advanced Installer packaging

Open `HardwareMonitor.aip` in Advanced Installer 24.2.1 or newer to edit the x64 installer. The project uses relative payload paths and contains no private signing certificate.

## Build

```powershell
./build-advanced-installer.ps1
```

The script uses the existing .NET 11 MSIX build with `-SkipInstaller`, so Inno Setup is not required. It verifies the MSIX identity/version/architecture, checks the CMS signature and matching public certificate, stages the payload, updates the MSI version/output name and builds the setup EXE. This signature check does not install certificate trust or replace Windows' full package verification at installation time.

Output: `artifacts/AdvancedInstaller/HardwareMonitorExtension-Setup-0.1.7-x64.exe` for the current version.

Options:

- `-SkipMsixBuild`: reuse the exact versioned MSIX already under `artifacts/AppPackages`.
- `-PrepareOnly`: stage and verify inputs, then open the AIP manually and click Build.
- `-AdvancedInstallerPath`: specify `AdvancedInstaller.com` explicitly; otherwise `ADVINST_COM` and installed Caphyon directories are checked.
- `-Configuration`: choose the .NET build configuration; Release is the default.

Requirements: PowerShell 7.4+, .NET 11 SDK, Windows packaging/signing SDK tools and an Advanced Installer edition licensed for the project's custom actions. The project was created and built with Advanced Installer 24.2.1. This wrapper currently targets x64; it is not an ARM64 installer.

MSI compares three version fields. Use an MSIX version ending in `.0`, and increment the build field for updates. The script rejects a nonzero fourth field rather than creating an update that MSI cannot distinguish. Keep the existing AIP upgrade code stable and reuse the signing certificate for subsequent releases.

## Install and removal behavior

1. The setup installs its MSIX and public CER into the installation directory.
2. The native certificate action runs deferred with LocalSystem privileges and imports the public certificate into Local Machine TrustedPeople.
3. The native MSIX action runs deferred with user impersonation and registers the extension for the user initiating the MSI transaction.
4. Repair reapplies certificate trust and package registration.
5. Uninstall runs a scoped attached PowerShell action for `HardwareMonitorExtension` with publisher exactly `CN=HardwareMonitor`, in that user's context. It skips MSI major upgrades, so the existing MSIX registration and preferences survive while the new package is updated.

Run the setup normally from the intended user's desktop and allow the Windows Installer elevation prompt. Deployment as SYSTEM or uninstall from a different account is not an all-users deployment solution. After installation, run **Reload Command Palette Extension** in Command Palette.

The installer retains the public trust certificate on uninstall because it may be shared by other installed versions/users. The private PFX is never included. No cleanup targets the separate per-user settings directory. The EXE wrapper is currently unsigned; its embedded MSIX is signed with the project's self-signed certificate. Production distribution can add a trusted signing identity through Advanced Installer's Digital Signature settings.

## Verification

- Signed .NET 11 x64 MSIX built successfully; signature entry, CMS signature, matching CER and package identity checked.
- Advanced Installer setup EXE built successfully and passed Advanced Installer's MSI validation.
- Automated AIP checks verified x64 architecture, required payloads, absence of PFX, deferred elevation for certificate trust, user impersonation for MSIX registration/removal, trust-before-registration ordering and upgrade-safe uninstall conditions.
- The uninstall script passed a mocked deployment check that excludes packages with another publisher.
- The EXE was extracted without installation, and its compiled MSI database passed the elevation, user context, native MSIX action, action order and upgrade-condition checks. Repeat with `./installer/Test-AdvancedInstallerProject.ps1 -MsiPath <extracted-msi>`.

Build logs are under `artifacts/advanced-installer-*.log`. Actual interactive install, repair, uninstall, rollback, account-switch behavior and version-to-version upgrades have not been run on this workstation. After warning cleanup, the x64 MSIX build completes with zero warnings and zero errors, including symbols generation. The build discovers the installed Visual Studio symbols tool through `vswhere`, excludes interface-only CmdPal metadata from implementation registration harvesting, and uses SDK SignTool to sign the completed package with the password-protected PFX. The package signature matches the supplied CER. The wrapper was rebuilt and the extracted MSI checks passed again.

References: [Advanced Installer custom actions](https://docs.advancedinstaller.com/custom-actions-list.html), [custom-action execution context](https://docs.advancedinstaller.com/powershell-automation-icustomaction.html), and [EXE extraction without installation](https://docs.advancedinstaller.com/exe-setup-file.html).
