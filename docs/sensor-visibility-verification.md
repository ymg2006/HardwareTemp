> Historical report: superseded by the temperature-only product. See [current verification](temperature-verification.md). The features described below are excluded from the current build.

# Sensor visibility: build, testing and final verification

Date: December 13, 2026.

## Delivered changes

- The extension and both publish profiles target `net11.0-windows10.0.26100.0`. Build prerequisites and examples use .NET 11.
- All sensors remain visible without configuration. The existing pinned Dock selection remains independent.
- Native settings toggles control CPU, GPU, Storage, Motherboard, Memory, Battery, Network and Other separately for Command Palette, Dock widgets and the web dashboard.
- Type controls cover Temperature, Load, Power, Voltage, Current, Clock Speed, Fan Speed, Data Transfer Rate and Other. Data amounts/capacities are classified as Other rather than transfer rates.
- The Sensor visibility command offers native individual sensor settings grouped by category and hardware identifier, plus Select All, Deselect All and Restore Defaults for each view.
- One presentation policy filters all three views. Hidden sensors remain in the sampling snapshot and history. Dock merged load percentages honor the source load sensor's visibility.
- Preferences are atomically saved beside the existing user settings. Remembered sensor descriptors retain individual choices and category/type information for disconnected devices. Discovery does not overwrite choices or write preferences each sampling tick.
- Device arrival/removal notifications coalesce into a refresh on the existing sampling loop. Newly readable sensors are discovered from every complete snapshot. If Windows refuses WMI event subscription, normal LHM collection discovery remains available; no additional polling timer is introduced.
- An empty dashboard snapshot clears readings and charts. Visibility refreshes continue while charts are paused. Loaded script elements are removed after each refresh.
- The README, comments, all remaining runtime labels and the historical specification are English. This includes extension names, settings, commands, Dock messages, chart headings, sensor labels, dashboard controls, demo data and fallback messages. The dashboard declares an English locale, and WinGet uses its existing English default locale; the Chinese locale manifest was removed. Hardware group comparisons and default-pin selection were updated together, preserving stable sensor identifiers and settings keys.

## Automated evidence

SDK reported by `dotnet --list-sdks`: **11.0.101**.

Run the complete checks from the repository root:

```powershell
./verify.ps1
```

| Check | Result |
| --- | --- |
| .NET 11 x64 Debug compilation | Passed |
| .NET 11 x64 Release compilation | Passed |
| .NET 11 ARM64 Release cross-compilation | Passed |
| .NET 11 ARM64 Debug cross-compilation | Passed |
| Core visibility and chart checks | 61 passed |
| Shipped dashboard behavior checks | 3 passed |
| English-only tracked text audit | Passed (no Han characters) |
| `git diff --check` | Passed |

The warning cleanup reduced the original 69 source warnings to **zero warnings and zero errors** in x64 and ARM64 Debug and Release builds. Verification rebuilds from source with warnings treated as errors, including the test executable. Nullable chart options and colors are annotated correctly, intentional ANSI color aliases are explicit, private collection types match their actual implementations, and numeric/date formatting uses explicit culture providers. All 141 ANSI color names retain their original numeric values. Chart checks cover default options, English/French decimal formatting and multiple series colors. No warning suppression was added.

The signed x64 MSIX build also completes with **zero warnings and zero errors** (the original package build reported 73 warnings). Packaging treats CmdPal's interface-only WinMD as contract metadata while preserving explicit COM registration. The build locates Visual Studio's installed symbols tool using `vswhere` and signs the completed MSIX directly with SDK SignTool, which accepts the password-protected PFX. The public certificate is copied beside the signed package. No build-machine trust changes are needed. The Advanced Installer wrapper was rebuilt, its MSI validation passed, and the extracted MSI passed the action permission, ordering and upgrade-condition checks.

Core checks compile the production visibility store, reading model, pinned store and live snapshot writer into a dependency-free .NET 11 executable. A test adapter supplies only the Toolkit settings-directory lookup. Checks cover defaults, independent views, all categories and kinds, individual selections across two GPUs, translated/renamed labels, reload persistence, temporary disconnection, reconnection, new hardware, no-op writes, filter caching, bulk actions, retained pins/history, merged loads, empty/restored dashboard payloads and corrupt-file recovery.

Dashboard tests run the shipped `app.js` in Node with DOM/canvas adapters. They verify empty/restored output across all dashboard surfaces, hidden CPU metrics without GPU fallback, updates while paused, and cleanup of script elements. These are behavior tests with adapters, not browser-rendering or physical hardware tests.

Local verification output is saved under `artifacts/sensor-visibility/` and `artifacts/warnings-*.log` (ignored by Git). The final complete packaging log is `artifacts/warnings-installer-final.log`.

## Acceptance assessment and interactive limits

Automated checks verify independent rule evaluation, immediate notifications, on-disk reload, newly discovered devices, remembered disconnected devices and default restoration. Source review confirms all three production display paths use the shared policy and sampling/history remain upstream of filtering. The installer removes old files under the installation directory, not the separate per-user settings directory; the package identity and settings namespace were preserved.

The following checks require the installed extension and representative hardware and were not performed in this session:

1. Save native settings in a live Command Palette session and inspect list and Dock changes.
2. Inspect an open dashboard in a real browser while changing settings, including Deselect All and Restore Defaults.
3. Physically connect/disconnect a drive or external GPU and verify Windows notification delivery and LHM re-enumeration.
4. Reboot Windows and install an update over the configured extension, then verify its saved selections. File reload is covered automatically; actual reboot/update execution is not.
5. Run on an ARM64 device. ARM64 compilation was verified on the x64 workstation.

The signed x64 MSIX and an Advanced Installer setup EXE were subsequently built and validated; see [Advanced Installer packaging](advanced-installer.md). Installation and live host deployment were not run. Live UI, hardware and OS lifecycle validation remain pending.

## English-only follow-up (0.1.8.0)

`verify.ps1` now checks all tracked text files for Han characters before building. The full translation was followed by x64/ARM64 Release builds with warnings treated as errors, the existing 61 core/chart checks and three dashboard behavior checks, and a rebuilt signed x64 MSIX and Advanced Installer setup. The translated extension still needs to be loaded in Command Palette for interactive visual verification. The package version is now `0.1.8.0` so Windows can apply it over `0.1.7.0`. Install the rebuilt setup, reload the extension and reopen the dashboard to load the updated packaged assets.
