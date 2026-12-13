# HardwareMonitorExtension — PowerToys Command Palette extension

Read hardware metrics through **PawnIO / LibreHardwareMonitor**, with live Command Palette readings, pinned Dock widgets, an offline web dashboard, temperature alerts and 180-point in-memory sensor history.

## Requirements

| Component | Requirement |
| --- | --- |
| PowerToys | Command Palette enabled; default shortcut: Win+Alt+Space |
| .NET SDK | .NET 11; target: `net11.0-windows10.0.26100.0` |
| Windows SDK | 10.0.26100, including signing tools and the UAP platform for packaging |
| Visual Studio | Windows application development tools; Developer Mode for loose package registration |
| PawnIO | Installed under `C:\Program Files\PawnIO` when needed by the hardware backend |
| Inno Setup | Version 6, for building the EXE installer |

The optional SYSTEM helper supplies CPU temperatures when normal-user driver access is unavailable.

## Project structure

```text
HardwareMonitorCmdPal/
├─ Directory.Build.props
├─ Directory.Packages.props
├─ HardwareMonitorExtension.sln
├─ build-exe.ps1
├─ verify.ps1
├─ setup.iss
├─ HardwareMonitorExtension/
│  ├─ HardwareMonitorExtension.csproj
│  ├─ Package.appxmanifest
│  ├─ Program.cs
│  ├─ HardwareMonitorExtension.cs
│  ├─ HardwareMonitorCommandsProvider.cs
│  ├─ HardwareMonitorSettingsManager.cs
│  ├─ SensorHub.cs
│  ├─ Assets/                       # Dashboard assets and icons
│  ├─ Services/                     # Sampling, history, persistence and helper services
│  ├─ Pages/                        # Sensor list, charts and visibility settings
│  ├─ Dock/PinnedSensorsDockBand.cs
│  └─ Properties/PublishProfiles/   # x64 and ARM64
├─ tests/
└─ docs/
```

The extension CLSID must match its manifest registrations: `3F8A2C91-6B4E-4D2A-9C17-8E5F0A7B4D63`.

## Install

Download `HardwareMonitorExtension-Setup-<version>-<architecture>.exe` from the release and run it as administrator. The installer imports the signing certificate into the machine's `TrustedPeople` store and registers the MSIX extension for the original user. Developer Mode is not required for this installation method.

In Command Palette, run **Reload Command Palette Extension**, then open the hardware monitor extension. Use the sensor context menu to pin readings to the Dock. Default and Compact layouts keep sensor values readable when Dock subtitles are hidden.

Uninstalling through Windows removes the MSIX package and signing certificate.

## Local development

Open `HardwareMonitorExtension.sln` in Visual Studio, select **Debug | x64**, then build and deploy the extension. Use the packaged deployment configuration. Reload Command Palette extensions after deployment.

For command-line development:

```powershell
cd HardwareMonitorExtension
dotnet build -c Debug -p:Platform=x64
Add-AppxPackage -Register "bin\x64\Debug\net11.0-windows10.0.26100.0\win-x64\AppxManifest.xml"
```

Loose package registration does not require signing, but requires Developer Mode. Building alone does not register the package.

## Build installers

To build the x64 installer with Advanced Installer, without Inno Setup:

```powershell
.\build-advanced-installer.ps1
```

This builds the signed MSIX, prepares its public certificate and payload, then builds `HardwareMonitor.aip`. The setup EXE is written to `artifacts/AdvancedInstaller`. Open `HardwareMonitor.aip` in Advanced Installer to edit the installer. To prepare the files for a GUI build, use `./build-advanced-installer.ps1 -PrepareOnly`. PowerShell 7.4 or newer and an Advanced Installer edition supporting the project's custom actions are required.

The installer installs the public certificate into Local Machine TrustedPeople with elevation and registers the MSIX in the initiating user's context. Uninstall removes that user's extension package; major upgrades skip package removal to preserve preferences. The shared public certificate is retained on uninstall. See [Advanced Installer packaging](docs/advanced-installer.md) for details and verification limits.

The existing Inno Setup build remains available:

```powershell
.\build-exe.ps1
.\build-exe.ps1 -Platforms @("x64", "arm64")
```

The script reuses or creates a signing certificate in `cert/`, builds signed MSIX packages under `artifacts/AppPackages`, then uses Inno Setup to create installers under `bin/Release/installer`. Each installer includes the MSIX and public signing certificate and registers the extension after installation.

The certificate subject must exactly match the manifest publisher, `CN=HardwareMonitor`. Private `.pfx` files are ignored by Git and must not be committed.

## Sensor visibility

All sensors are visible by default. Open **Sensor visibility** in Command Palette to configure **Command Palette**, **Dock widgets** or **Web dashboard** independently. Category and sensor-type toggles are also available in the extension's standard settings page.

For each view, enable or disable hardware categories and sensor types, then open a device under its hardware category to select individual sensors using native settings toggles. Device identifiers distinguish multiple GPUs, drives and other devices. A sensor is visible only when its category, type and individual toggle are enabled.

**Select All**, **Deselect All** and **Restore Defaults** apply to the selected view. Restore Defaults removes that view's exclusions, returning to the original display behavior. Deselect All also hides future sensors until their category is enabled again.

Changes apply when the native settings form is saved, without restarting the extension. Command Palette and Dock update through change notifications. An open dashboard receives the change through its existing live-data refresh, normally within 1.5 seconds, including while its chart is paused.

Preferences use hardware and sensor identifiers and are stored atomically in `sensor-visibility.json`, alongside the existing settings and pinned-sensor files in the per-user extension settings directory. The installer does not replace these files. Preferences for disconnected hardware remain available. Newly discovered sensors inherit category and type rules and are otherwise visible; discovery never resets existing selections. Device arrival/removal notifications refresh hardware on the existing sampling loop, without a separate polling timer. Hardware names shown in the selector come from sensor metadata and do not determine identity.

Dock visibility filters existing pins without changing them. Merged load percentages also respect Dock visibility rules. Hidden sensors continue to be sampled and recorded in history. Current and Data Transfer Rate have dedicated type filters; capacity/data amounts and remaining types belong to Other.

## Data flow and thresholds

```text
LibreHardwareMonitor / optional CPU helper
└─ SensorHub sampling loop
   ├─ Complete snapshot and sensor history
   ├─ Command Palette visibility → SensorsListPage
   ├─ Dock visibility + saved pins → PinnedSensorsDockBand
   ├─ Web dashboard visibility → live-data.js → dashboard
   └─ SensorChartPage → historical text charts
```

Default temperature thresholds are 70°C for warm, 80°C for hot and 90°C for critical. Hot and critical thresholds can be changed in extension settings.

## Verification

Run `./verify.ps1` to rebuild both architectures on .NET 11 with warnings treated as errors and run the core, chart and dashboard visibility regression checks. Node.js is required for the dashboard checks. See [the build, testing and final verification report](docs/sensor-visibility-verification.md) for evidence and remaining interactive checks.

## Publishing and references

The repository includes [WinGet manifest templates](winget/HardwareMonitor.CmdPalExtension.yaml). Distribution uses the EXE installer and MSIX extension package.

Command Palette documentation: [extension architecture](https://learn.microsoft.com/en-us/windows/powertoys/command-palette/extensibility-overview), [development](https://learn.microsoft.com/en-us/windows/powertoys/command-palette/extension-development), [creating an extension](https://learn.microsoft.com/en-us/windows/powertoys/command-palette/creating-an-extension), [adding commands](https://learn.microsoft.com/en-us/windows/powertoys/command-palette/adding-commands), and [publishing](https://learn.microsoft.com/en-us/windows/powertoys/command-palette/publish-extension).
