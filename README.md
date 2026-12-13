# Hardware temperatures for PowerToys Command Palette

Show **CPU, GPU and HDD temperatures together in one native Command Palette Dock widget**. HDD includes supported hard drives, SATA SSDs, NVMe drives and RAID volumes.

The widget uses PowerToys' standard `WrappedDockItem` and `ListItem` controls: monochrome hardware icons, temperatures such as **45°C**, and short **CPU**, **GPU** or **HDD** labels. Multiple supported devices appear separately inside the same widget. Open it to see device names. Failed readings show **--°C**; devices that never expose a usable drive temperature are omitted.

The extension provides only temperature readings. There are no extension-specific settings or controls. The former dashboard, charts, history, alerts, sensor visibility editor, pinned-sensor editor and non-temperature metrics are excluded from the build and package. Earlier source remains for recovery; it is not part of the current product. Existing preference files are left untouched and are no longer read.

## Install

Build or run the Advanced Installer setup, then reload the extension in Command Palette. Remove the old separate temperature bands and add **CPU, GPU and HDD temperatures** once through PowerToys' native Dock customization.

```powershell
./build-advanced-installer.ps1
```

Output: `artifacts/AdvancedInstaller/HardwareMonitorExtension-Setup-0.1.11-x64.exe`.

The installer requires no Inno Setup. It installs the extension, a read-only temperature service and the official PawnIO driver when a compatible installation is missing. PowerToys stays unelevated. Version 0.1.11.0 preserves the MSIX identity, publisher and MSI upgrade code. Installing the MSIX alone does not install the service or driver. See [Advanced Installer packaging](docs/advanced-installer.md).

## Requirements and sampling

- Windows 10 version 2004 or newer, with PowerToys Command Palette and Dock support.
- .NET 11 SDK and Windows SDK 10.0.26100 for development; the installer includes the runtime.
- Advanced Installer for building the setup EXE.
- PawnIO 2.0 or newer for supported CPU access. Setup bundles the signed official 2.2.0 installer and preserves compatible existing installations.

All hardware access lives in one LocalSystem service. It uses LibreHardwareMonitor 0.9.6 with PawnIO for CPU access and normal vendor APIs for GPUs. Read-only Windows storage reliability, temperature-property and NVMe SMART queries fill missing drive data. The extension contains no hardware-monitoring library and only reads fresh snapshots through a local named pipe. It shares those values between the list and the combined Dock widget.

The service samples when requested, at most once per second, and waits while idle. Slow storage queries are cached for ten seconds and invalidated by device notifications. Driver startup precedes service startup. CPU Package/Tctl/Tdie, GPU core and drive composite measurements are preferred. Thresholds, TjMax distances and zero SMART placeholders are never shown as live temperatures. No temperature files are written. The old CPU-only scheduled helper and duplicate in-extension sampling are excluded.

## Build and verify

```powershell
./verify.ps1
```

Verification audits English-only project text, rebuilds the extension and service for x64 and ARM64 with warnings treated as errors, and runs 73 regression checks. An isolated real SYSTEM service test returned CPU, GPU and RAID temperatures to an unelevated client, then stopped and removed the test service. See [the verification report](docs/temperature-verification.md) for evidence and remaining interactive checks.

To repeat the privileged integration check explicitly on this laptop, publish the service to `artifacts/PawnIOServiceTest` and run `./installer/Invoke-TemperatureServiceIntegration.ps1`. It prompts for UAC, uses a temporary protected Program Files directory and refuses to modify an existing installed temperature service.

## Icons

The CPU (`E9D9`), GPU (`E950`) and hard-drive (`EDA2`) glyphs match [Microsoft PowerToys' Performance Monitor icons](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/ext/Microsoft.CmdPal.Ext.PerformanceMonitor/Icons.cs). PowerToys renders these native monochrome symbols and controls the Dock's layout, hover card and compact appearance.
