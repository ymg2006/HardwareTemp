# Advanced Installer packaging

Open `HardwareMonitor.aip` in Advanced Installer 24.2.1 or newer to edit the x64 installer. The project uses relative payload paths and contains no private signing certificate.

## Build

```powershell
./build-advanced-installer.ps1
```

The script uses the existing .NET 11 MSIX build with `-SkipInstaller`, so Inno Setup is not required. It verifies the MSIX identity/version/architecture, checks the CMS signature and matching public certificate, stages the payload, updates the MSI version/output name and builds the setup EXE. This signature check does not install certificate trust or replace Windows' full package verification at installation time.

Output: `artifacts/AdvancedInstaller/HardwareMonitorExtension-Setup-0.1.16-x64.exe` for the current version.

Setup bundles the unmodified official [PawnIO 2.2.0 installer](https://github.com/namazso/PawnIO.Setup/releases/tag/2.2.0) as a pre-install prerequisite. A 64-bit HKLM DisplayVersion search preserves existing PawnIO 2.0+ installations. The build downloads only the pinned asset when absent, checks SHA-256 `1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032` and requires its valid official Authenticode signature. Silent setup uses `-install -silent`. A requested driver reboot must be completed before expecting readings. The shared driver is retained on extension uninstall.

The build publishes the self-contained .NET 11 service and synchronizes its payload folder. It installs under the fixed `Program Files\HardwareMonitor\TemperatureService` path independently of the selectable MSIX staging folder. Native MSI ServiceInstall/ServiceControl tables register `HardwareMonitorTemperatures` as automatic LocalSystem, depend on PawnIO, start after installation, stop before file updates, and stop/remove on uninstall. Only the service reads hardware. The extension is an unelevated display client. No scheduled task or interactive elevation control is included in the extension.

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
3. The attached PowerShell MSIX action runs deferred with user impersonation. It calls Windows `Add-AppxPackage -ForceApplicationShutdown -ErrorAction Stop` to register the bundled extension for the initiating user and fails setup if registration fails. The native Advanced Installer MSIX action rolled back during actual installation testing and is replaced by this action.
4. Repair reapplies certificate trust and package registration.
5. Uninstall runs a scoped attached PowerShell action for `HardwareMonitorExtension` with publisher exactly `CN=HardwareMonitor`, in that user's context. It skips MSI major upgrades, so the existing MSIX registration and preferences survive while the new package is updated.

Run the setup normally from the intended user's desktop and allow the Windows Installer elevation prompt. Deployment as SYSTEM or uninstall from a different account is not an all-users deployment solution. After installation, run **Reload Command Palette Extension** in Command Palette.

The installer retains the public trust certificate on uninstall because it may be shared by other installed versions/users. The private PFX is never included. No cleanup targets the separate per-user settings directory. The EXE wrapper is currently unsigned; its embedded MSIX is signed with the project's self-signed certificate. Production distribution can add a trusted signing identity through Advanced Installer's Digital Signature settings.

## Verification

- Signed .NET 11 x64 MSIX built successfully; signature entry, CMS signature, matching CER and package identity checked.
- Advanced Installer setup EXE built successfully and passed Advanced Installer's MSI validation.
- Automated AIP and compiled MSI checks verify x64 architecture, required payloads, absence of PFX, fixed Program Files ancestry for the service executable, automatic LocalSystem account, PawnIO dependency, service lifecycle flags, deferred certificate trust, user impersonation for MSIX registration/removal and upgrade-safe uninstall conditions. AIP checks also verify the pinned PawnIO prerequisite and compatible-version detection.
- The uninstall script passed a mocked deployment check that excludes packages with another publisher.
- The EXE was extracted, and its compiled MSI database passed the elevation, user context, MSIX action, action order and upgrade-condition checks. Repeat with `./installer/Test-AdvancedInstallerProject.ps1 -MsiPath <extracted-msi>`.

Build logs are under `artifacts/temperature-options-*.log`. Complete setup installation and version upgrades were exercised with the existing PawnIO 2.0.1.0 driver. The installed automatic LocalSystem service returned real CPU, GPU and drive readings through the read-only pipe. Repair, uninstall, rollback, account-switch behavior, missing-driver installation and reboot were not exercised. See [the temperature verification report](temperature-verification.md) for separate automated and physical evidence.

The x64 MSIX build completes with zero warnings and zero errors, including symbols generation. The build discovers the installed Visual Studio symbols tool through `vswhere`, excludes interface-only CmdPal metadata from implementation registration harvesting, and uses SDK SignTool to sign the completed package with the password-protected PFX. The package signature matches the supplied CER.

References: [Advanced Installer custom actions](https://docs.advancedinstaller.com/custom-actions-list.html), [custom-action execution context](https://docs.advancedinstaller.com/powershell-automation-icustomaction.html), and [EXE extraction without installation](https://docs.advancedinstaller.com/exe-setup-file.html).
