# HardwareTemp

![HardwareTemp — CPU, GPU and storage temperatures in the PowerToys Command Palette Dock](hardwaretemp-dock.webp)

HardwareTemp is a temperature-focused fork of HardwareMonitorCmdPal for PowerToys Command Palette.

Show **CPU, GPU and HDD temperatures together in one native Command Palette Dock widget**. HDD includes supported hard drives, SATA SSDs, NVMe drives and RAID volumes.

The **Temperatures** widget uses PowerToys' standard `WrappedDockItem` and `ListItem` controls: monochrome hardware icons, temperatures such as **45°C**, and short **CPU**, **GPU** or **HDD** labels by default. Multiple supported devices appear separately inside the same widget. Unavailable measurements are omitted; a missing collector produces a clickable diagnostic state instead of an empty widget.

Click the widget to open a native live graph and temperature controls. The graph follows the SVG card used by PowerToys 0.102 Performance Monitor. It retains up to 60 samples **only while the card is open**, clears them on close, and offers **Previous sensor** and **Next sensor** actions in the card and native command menu.

## Temperature sources and visibility

Customization is optional. The default **Device temperatures** mode keeps one preferred CPU, GPU and drive reading per device. The source picker lists only modes supported by currently measured sensors:

- **Highest CPU core**: the hottest individual core, labeled with its name.
- **Average CPU core**: the mean of detected individual cores, excluding package and aggregate sensors.
- **All CPU cores**: every detected core.
- **CPU package / Tctl / Tdie**: available package measurements.
- **GPU temperatures**: individual GPU core, hotspot and other thermal measurements, including multiple GPUs.
- **Motherboard and storage**: available board, VRM, chipset and drive measurements.
- **Custom sensors**: a subset chosen through the native **Choose temperature sensors** command. It includes Select all and Deselect all actions.

Use each Dock item's **Hide this sensor** command or the card's **Hide** buttons. **+ Hidden (N)** opens a shallow picker that restores sensors one by one; the card also has direct restore buttons. Hiding every item leaves a clickable **Restore** state. **Restore defaults** returns to the original device mode and clears custom selections and hidden items. Native extension settings provide Fahrenheit and the warning/critical thresholds (80°C and 90°C by default); thresholds always use Celsius.

The extension stores mode, selected IDs, hidden IDs and remembered labels in `temperature-preferences.json` in its existing per-user settings directory. Writes occur only on user actions. Discovery never overwrites choices, disconnected hardware retains its preferences, and unique labels recover selections if enumeration IDs change. Ambiguous labels never select a different device. An unavailable source temporarily falls back to package, hottest core or another available source without replacing the saved mode. Visibility never changes hardware sampling or Dock pinning.

The former dashboard, persistent history, alerts, full-metric visibility editor, pinned-sensor editor and non-temperature metrics remain excluded from compilation and packaging. Earlier source and preference files are retained for recovery.

## Install

HardwareTemp uses Inno Setup for its x64 installer. See [GitHub releases](https://github.com/ymg2006/HardwareTemp/releases) for available builds. Review the release notes and signing status before installing.

To build on Windows with PowerShell 7.4+, .NET 11, Windows SDK 10.0.26100 and Inno Setup 6.3+:

```powershell
./build-inno-installer.ps1
```

Output: `artifacts/InnoInstaller/HardwareTemp-Setup-0.1.16.0-x64.exe`.

The installer stages the extension, read-only temperature service and official PawnIO prerequisite when required. PowerToys stays unelevated. The MSIX identity is `HardwareTemp` with publisher `CN=HardwareTemp`. This is a new Windows package identity: uninstall the earlier preview or upstream installation (`HardwareMonitorExtension`) before installing the new version. The installed service is `HardwareTempTemperatures` and the installer uses `%ProgramFiles%\HardwareTemp`. The new package and service do not migrate old settings automatically. Installing just the MSIX does not install the service or driver. After installation, reload Command Palette if needed, remove old temperature bands and add **Temperatures** once through native Dock customization. See [public release instructions](docs/public-release.md) for signing, licensing, testing and WinGet/Gallery submission.

## Requirements and sampling

- Windows 10 version 2004 or newer, with PowerToys Command Palette and Dock support.
- .NET 11 SDK and Windows SDK 10.0.26100 for development; the installer includes the runtime.
- Inno Setup 6.3+ for building the x64 setup EXE.
- PawnIO 2.0 or newer for supported CPU access. Setup bundles the signed official 2.2.0 installer and preserves compatible existing installations.

All hardware access lives in one LocalSystem service. It uses LibreHardwareMonitor 0.9.6 with PawnIO for CPU access and normal vendor APIs for GPUs. Read-only Windows storage reliability, temperature-property and NVMe SMART queries fill missing drive data. The extension contains no hardware-monitoring library and only reads fresh snapshots through a local named pipe. It shares those values between the list and the combined Dock widget.

The service starts at most one sampling operation per second when requested and waits while idle. One serialized worker discovers thermal sensors; the pipe responder remains available while hardware calls finish. Clients receive the latest snapshot with its original timestamp, reject samples older than ten seconds, and see an unavailable state if no fresh measurements exist. Initialization can require a warm-up. Slow storage queries retain their ten-second cadence and device notifications invalidate discovery. Driver startup precedes service startup. CPU Package/Tctl/Tdie, GPU core and drive composite measurements are preferred by default. Thresholds, TjMax distances and zero SMART placeholders are never shown as live temperatures. No temperature files are written. The old CPU-only scheduled helper and duplicate in-extension sampling are excluded.

If every temperature is unavailable, check the installed service first:

```powershell
Get-Service PawnIO, HardwareTempTemperatures
& "$env:ProgramFiles/HardwareTemp/TemperatureService/HardwareTemp.TemperatureService.exe" --pipe-diagnose
```

The unelevated probe reports connection errors, response latency and the normalized sensor catalog. PawnIO running by itself is insufficient: `HardwareTempTemperatures` must also be installed and running. Install the complete setup if it is missing. For backend investigation, run the same executable with `--diagnose` from an elevated terminal to report PawnIO/library versions and direct hardware measurements; routine widget use requires no elevation.

## Build and verify

```powershell
./verify.ps1
```

Verification audits English-only project text, checks the restricted compile graph, rebuilds the extension and service for x64 and ARM64 with warnings treated as errors, and runs 131 regression checks. These include source modes, fallback, hide/restore, persistence, native card lifecycle and nonblocking snapshot delivery. See [the verification report](docs/temperature-verification.md) for actual hardware evidence and verification limits.

To run an isolated privileged integration check on supported test hardware, publish the service to `artifacts/PawnIOServiceTest` and run `./installer/Invoke-TemperatureServiceIntegration.ps1`. It prompts for UAC, uses a temporary protected Program Files directory and refuses to modify an existing installed temperature service. Use `--pipe-diagnose` when the real service is already installed.

## Icons

The CPU (`E9D9`), GPU (`E950`) and hard-drive (`EDA2`) glyphs match [Microsoft PowerToys' Performance Monitor icons](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/ext/Microsoft.CmdPal.Ext.PerformanceMonitor/Icons.cs). PowerToys renders these native monochrome symbols and controls the Dock's layout, hover card and compact appearance.
