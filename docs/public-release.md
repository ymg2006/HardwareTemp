# Public release using Inno Setup

This fork uses **setup.iss** for the x64 installer, not the Advanced Installer project. The upstream project is credited for attribution. HardwareTemp uses its own MSIX identity `HardwareTemp` and publisher `CN=HardwareTemp`. The development signing files are `cert/HardwareTemp.pfx` and `cert/HardwareTemp.cer`; the private key is ignored by Git. Uninstall the earlier preview or upstream package `HardwareMonitorExtension` before installing. The COM class, executable, temperature service (`HardwareTempTemperatures`), pipe and Inno setup identity are independent. The installer intentionally blocks older conflicting installations until removed; side-by-side operation is not supported. The Advanced Installer files are legacy and are not maintained for this MSIX identity.

## Build and validate

On Windows, install PowerShell 7.4+, .NET 11 SDK, Windows SDK 10.0.26100 tooling, and Inno Setup 6.3+.

```powershell
.\build-inno-installer.ps1
```

The default `build-exe.ps1` also delegates to this script. `-SkipInstaller` retains the MSIX-only build path. The current version is sourced from the extension project rather than hardcoded into the setup script. The installer is written to `artifacts/InnoInstaller/HardwareTemp-Setup-<version>-x64.exe`.

GitHub Actions also builds a test artifact on a Windows runner. This is not a production release. The MSIX development certificate is not a production signing identity. Do not distribute private keys or PFX files. Obtain a suitable production signing identity and update the package publisher and signing inputs together before public distribution. Sign and verify the EXE, including a trusted timestamp. Review certificate registration and the bundled PawnIO prerequisite redistribution terms and confirm the project license and third-party notices.

Verify the actual signed package inside a clean Windows x64 VM and on physical hardware with PowerToys enabled. Test standard user plus administrator elevation, PawnIO missing/compatible/conflicting states, initial installation, live readings, upgrade, failure recovery, uninstall, and silent installation. Confirm the temperature service and Command Palette extension are working and uninstall preserves unrelated drivers, certificates and packages. Resolve any test failures before release.

## Publish and submit to WinGet

1. Merge the reviewed release changes into the default branch and create a GitHub release tagged `v<version>`.
2. Upload the exact tested, production-signed EXE to that release. Confirm the public download works. Never upload PFX files.
3. Generate and validate the WinGet package manifests after confirming the license identifier. Example for the current version (replace the license placeholder with the verified identifier):

```powershell
.\winget\New-PublicReleaseManifests.ps1 -Version 0.1.16.0 -License VERIFIED_LICENSE -InstallerPath .\artifacts\InnoInstaller\HardwareTemp-Setup-0.1.16.0-x64.exe -VerifyPublishedAsset
```

Use the generated package `ymg2006.HardwareTemp`; the existing upstream manifests are not submissions for this release. Submit the generated files via a pull request to [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) and wait for acceptance. The generator refuses an invalid Authenticode signature and verifies the SHA-256 against the actual public asset.

## PowerToys Command Palette Gallery

After the new WinGet package is available, follow [Microsoft's gallery submission instructions](https://learn.microsoft.com/windows/powertoys/command-palette/extension-gallery). Use the fork's own name and WinGet identifier, public project URL, accurate description, and a suitable icon. Credit the upstream project and describe replacement-only compatibility because the installer requires prior versions to be removed. Microsoft controls approval and listing; a GitHub release alone is not gallery registration.
