# Temperature sources: build, tests and verification

Date: December 13, 2026. Package version: 0.1.15.0.

## Delivered behavior

- One native Dock band named **Temperatures** retains the original CPU, GPU and drive summary by default and uses the PowerToys CPU, GPU and hard-drive glyphs.
- The service discovers valid thermal sensors with stable identifiers, labels, Celsius values and core/package/GPU/board/storage/other groups. Available-only source pickers support hottest core, average core, all cores, package/Tctl/Tdie, GPU, motherboard/storage and custom selection.
- Each Dock item has a Hide action. Hidden (N) opens a one-click restore picker. The single-click native card also provides individual Hide/Show, Previous/Next, Restore Defaults and an explicit all-hidden Restore state. The custom picker provides Select All and Deselect All.
- Native settings control units and warning/critical thresholds (Celsius, 80/90 by default). Centralized source and visibility filtering applies immediately. Missing sensors fall back without deleting saved choices.
- Atomic preferences are written only on changes in the existing per-user extension settings directory. Discovery never rewrites them. Matching uses identifiers first, then unique labels when identifiers shift; disconnected preferences remain saved.
- The native Adaptive Card follows the PowerToys v0.102 Performance Monitor SVG graph pattern. It collects at most 60 samples per visible sensor only while open. Closing clears session history. No temperature data is written to disk.
- Hardware access remains exclusively in the read-only LocalSystem collector. One request-driven sampling worker prevents slow hardware access from blocking the pipe responder. Responses retain their original timestamp and expire after ten seconds. Sampling never overlaps. Hidden sensors remain sampled; the one-second cadence and ten-second Windows storage-query interval remain intact.
- Only TemperatureMonitor and the two COM entry points compile into the extension. Retired features remain excluded. No package dependencies were added.

## Actual installation and hardware evidence

The original installation had PawnIO running but no `HardwareMonitorTemperatures` service. Installing only the MSIX could not supply readings. Complete setup now installs the protected automatic LocalSystem collector and registers the MSIX for the initiating user.

Advanced Installer's native MSIX action rolled back during installation testing. The repaired action uses Windows `Add-AppxPackage` in the initiating user's context, with explicit failure propagation and application shutdown during replacement. Certificate trust remains a deferred SYSTEM action. MSI service lifecycle and upgrade identity are preserved.

On the tested Core i9-13980HX / RTX 4090 Laptop system, the existing PawnIO **2.0.1.0** was retained. LibreHardwareMonitor reports **0.9.6.0**. Actual normal-user reads from the installed SYSTEM service returned **37 thermal sensors**: 24 cores, one package sensor, three GPU sensors, one storage sensor and eight other sensors. No board group was available. Unsupported USB/image drives were omitted.

After fixing the blocked responder, **20 consecutive installed-service reads passed**, each with all 37 sensors and latency **37–61 ms**. Live examples were CPU package 38°C, GPU core 30°C and the Intel RAID volume 29°C; temperatures naturally vary. Evidence: `artifacts/temperature-options-installed-samples.json`.

A repeat against the final installed 0.1.15 service passed **20/20 reads**, again with 37 sensors in every response, at **42–46 ms**. Evidence: `artifacts/temperature-options-installed-samples-final.json` and `artifacts/temperature-options-installed-service.json`.

Windows UI Automation exercised the actual native card: real CPU/GPU/drive values, Next switching focus to GPU, Hide removing the CPU row and exposing Hidden (1), and individual restore bringing it back. Selecting Average CPU core through the source dropdown and Apply Source displayed a live average. A stale search result after MSIX replacement initially referenced the terminated provider; refreshing the search obtained the new command.

The saved average-core mode survived the setup upgrade from 0.1.14 to 0.1.15 and provider replacement. The actual native graph accumulated 44 points while open and retained zero after Back closed the card, confirmed through its COM content interface. Hiding its only item displayed the explicit all-hidden state. Restore Defaults returned to summary mode with three visible CPU/GPU/drive readings and zero hidden items. Evidence: `artifacts/temperature-options-native-open.log`, `artifacts/temperature-options-native-closed.log` and `artifacts/temperature-options-native-restored.log`.

## Automated verification

```powershell
./verify.ps1
./build-advanced-installer.ps1
./installer/Test-AdvancedInstallerProject.ps1 -MsiPath <extracted-msi>
```

The unchanged verification gate audits tracked/untracked text for Han characters, checks the compile graph, rebuilds extension and service for x64/ARM64 with warnings as errors, builds/runs TemperatureChecks and runs `git diff --check`.

The **131 regression checks** include temperature validity, multiple devices, glyphs, Dock reuse, storage parsing, IPC freshness, source modes, derived averages, available-only discovery, safe fallback, unique/ambiguous labels, disk reload, disconnected preferences, hide/restore/default transitions, native settings validation, session graph lifecycle and nonblocking serialized snapshot publication. Unit UI checks use Toolkit adapters; the installed native-host checks are separate evidence.

The x64 setup includes the signed MSIX, self-contained .NET 11 collector and checksum-pinned official PawnIO prerequisite. Compatible existing PawnIO installations are preserved. The wrapper remains unsigned. Logs: `artifacts/temperature-options-*.log`. Output: `artifacts/AdvancedInstaller/HardwareMonitorExtension-Setup-0.1.15-x64.exe`. No release upload or WinGet publication was performed; existing WinGet metadata describes the earlier release.

Final verification, setup build, extracted-MSI checks and setup upgrade all exited with code 0. Extension and service x64/ARM64 builds completed with zero warnings and errors. The final MSIX excludes hardware libraries and retired dashboard assets. Setup SHA-256: `215BCEA634AAF6ACFACD0BDF9CC578E507DF5FCB0E81A1D48F6EE10659A93564`.

## Limits

ARM64 was compiled, not executed on physical ARM64 hardware. Physical hot-plug, reboot, a missing-driver installation, repair/uninstall/rollback and deployment from another account were not exercised in this pass. Persistence, topology changes and fallback have regression coverage; this does not replace physical lifecycle testing. Readings were not calibrated against an external thermometer. Native layout and scrolling remain controlled by PowerToys.
