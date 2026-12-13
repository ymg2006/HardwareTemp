# Temperature-only build, tests and verification

Date: December 13, 2026. Package version: 0.1.11.0.

## Delivered behavior

- One Command Palette command shows only CPU, GPU and HDD temperatures.
- Exactly one native Dock widget is exposed: CPU, GPU and HDD temperatures. Supported physical devices share that widget. HDD includes SATA SSD, NVMe and supported RAID volumes.
- Native item title is a temperature such as `45°C`; its subtitle is CPU, GPU or HDD, numbered for multiple devices. Device names appear in the associated list. There are no emoji, load percentages or warning markers.
- CPU, GPU and hard-drive icons use the exact glyphs from [PowerToys Performance Monitor](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/ext/Microsoft.CmdPal.Ext.PerformanceMonitor/Icons.cs): E9D9, E950 and EDA2. The host renders its normal compact/default layouts and hover cards.
- CPU package/Tctl/Tdie, GPU core and drive composite sensors are preferred. Invalid or unavailable data shows `--°C`. Failed and disconnected devices cannot retain a previous temperature in the Dock.
- Only the LocalSystem service reads hardware. The extension is a display-only named-pipe client and no longer references LibreHardwareMonitor or System.Management. The service uses LibreHardwareMonitor 0.9.6 with PawnIO for CPU access and Windows storage queries for supported drives omitted by LHM. It samples when requested at most once per second, waits while idle and caches slow storage queries for ten seconds. Device notifications refresh enumeration. CPU access is retried after driver failures without starting another sampler.
- Dashboard, charts, history, alerts, visibility/pinning editors and all unrelated metric controls are excluded from compilation and packaging. Legacy source is retained for recovery and excluded by explicit compile-item rules. Existing preference files remain untouched and are not read by this product.
- The old CPU-only scheduled helper and in-extension sampling fallback are excluded. The read-only pipe accepts no commands, denies network-token access, allows local authenticated readers and bounds payload size, sample age and I/O waits. No temperature files are written. A failed service read clears displayed values.
- Setup bundles the checksum-pinned, Authenticode-verified official PawnIO 2.2.0 prerequisite, preserves existing compatible 2.0+ installations, and installs the self-contained .NET 11 service under a fixed Program Files directory. MSI service dependency ordering starts PawnIO before the collector; native lifecycle flags cover installation, file replacement and removal.
- MSIX identity, publisher and MSI upgrade code are retained; the release increments to 0.1.11.0.

## Actual hardware and SYSTEM service evidence

The laptop is an MSI Raider GE78HX 13VI / MS-17S1 with Core i9-13980HX, RTX 4090 Laptop GPU and an Intel RAID volume. The existing PawnIO driver reports 2.0.1.0. The original source and upstream both pinned LHM 0.9.4 and only checked whether PawnIO was installed. That check did not establish a working PawnIO sensor backend.

The repaired collector reports LHM 0.9.6.0 and reads live CPU values with the existing PawnIO driver. The isolated integration test copied the published service into a temporary protected Program Files directory, registered and started it as LocalSystem with a PawnIO dependency, and read three snapshots from an unelevated process. The final observed sample was:

| Source | Actual reading |
| --- | --- |
| CPU Package, LibreHardwareMonitor/PawnIO | 39°C |
| NVIDIA GPU Core | 31°C |
| Intel RAID, Windows storage fallback | 32°C |

The test then stopped and removed the temporary service and its protected files. SCM evidence records LocalSystem, Running and the process ID. The first request can arrive before asynchronous backend initialization completes; the test allows a bounded warm-up and the widget retries normally. Evidence: `artifacts/pawnio-system-service.json`, `artifacts/pawnio-system-samples.json`, `artifacts/pawnio-diagnostics.json`. The one-shot diagnostics run elevated; the pipe samples above came from the actual SYSTEM service.

The Samsung T7 USB bridge and Paragon image drive did not expose a usable live temperature through the tested APIs and are omitted. Warning/critical thresholds and zero composite placeholders must never masquerade as measured temperatures.

Sources: [LHM PawnIO implementation](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/PawnIo/PawnIo.cs), [official PawnIO release](https://github.com/namazso/PawnIO.Setup/releases/tag/2.2.0), [PowerToys native Dock implementation](https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/ext/Microsoft.CmdPal.Ext.PerformanceMonitor/PerformanceMonitorCommandsProvider.cs), [GhostDeck storage backend](https://github.com/ymg2006/ghostdeck/blob/main/Core/Perf.cs) and [Microsoft Windows storage queries](https://learn.microsoft.com/windows/win32/fileio/working-with-nvme-devices). No GhostDeck EC-write or fan-control code is included.

## Automated verification

`./verify.ps1` audits tracked and untracked project text for Han characters, checks the complete MSBuild compile-item graph, rebuilds x64 and ARM64 Release with warnings treated as errors, and runs the source-linked temperature behavior checks.

The 73 checks cover valid/invalid values, exclusion of thresholds and unsupported zeros, primary-sensor priorities, multiple devices in one widget, exact PowerToys glyphs, one command/one band, live updates, native item/collection reuse, disconnection/reconnection, Windows storage descriptor parsing, NVMe Kelvin conversion, truncated/overflowing buffers, IPC freshness, duplicates, invalid categories and payload limits. Dock/list tests use Toolkit adapters and do not execute the native PowerToys host. Physical evidence above is a separate real SYSTEM test.

Build/package validation includes:

- Extension and service x64/ARM64 Release compilation: zero warnings and errors.
- Extension source graph: only the temperature display/client module and COM entry points; hardware collection is service-only.
- Signed x64 MSIX and Advanced Installer setup rebuild.
- Package inspection for absence of retired dashboard assets.
- Advanced Installer MSI validation and extracted MSI checks for LocalSystem account, protected executable directory, PawnIO dependency and service lifecycle flags. The extracted EXE also contains the official PawnIO installer.
- MSIX inspection confirms absence of hardware backend libraries and retired dashboard assets.

Build evidence is saved in `artifacts/pawnio-final-verify.log` and `artifacts/pawnio-installer-build.log` (ignored by Git). The setup SHA-256 is `EEC524DC6EAB010C497CE4F9DF52F53E538AC6FBD057B6D18C54C8857DDBF66C`. WinGet metadata matches the local artifact; no release upload or WinGet publication was performed.

## Interactive limits

Full installer install/repair/uninstall/upgrade/reboot lifecycle, missing-driver installation, physical hot-plug, ARM64 execution and pixel-level PowerToys appearance remain untested. The temporary SYSTEM service start/read/stop/removal test passed. Temperature readings were not calibrated against an external thermometer. PowerToys controls fonts, spacing, layouts and hover behavior; the extension supplies its standard native items and official glyphs.

Install the 0.1.11 setup EXE, reload the extension, remove the old separate bands and add CPU, GPU and HDD temperatures once. Installing only the MSIX omits the service and driver prerequisite. The EXE wrapper remains unsigned; its embedded MSIX and official PawnIO prerequisite are signed.
