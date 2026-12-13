> Historical report: superseded by the temperature-only product. See [current verification](../../temperature-verification.md). The features described below are excluded from the current build.

---
feature: all-sensors-visible
status: delivered
updated: 2026-09-13
branch: fix/all-sensors-visible
commits: 60590e2..HEAD
---

# Show all readable metrics, including CPU temperature

## Report

**What was built** — Collection retains `SensorKind.Other` and `0°C` temperatures, filtering only non-finite values and temperatures outside -50…200°C. Default and Compact lists show every metric in the snapshot, prioritizing CPU temperatures. ACPI fallback and peak statistics use the same valid temperature range as sampling.

**Verification** — Historical check: `dotnet build -c Debug -p:Platform=x64 -p:GenerateAppxPackageOnBuild=false -p:EnableMsixTooling=false` passed with zero errors and three pre-existing AsciiChart warnings. The original reviewer reported that specification tasks T1–T3 passed, with no critical findings. See the current verification report for subsequent warning cleanup.

**Journey log** — Filtering temperatures `<=0` could discard initial or low readings. Compact mode's catch-all behavior meets the requirement to show all metrics and is intentional. Three separate temperature range checks were unified as `[-50,200]`.

## [S1] Problem

CPU temperatures were missing, and all readable PawnIO/LHM metrics needed to appear. The old logic discarded `Other`, temperatures `<=0` or `>=150`, and truncated Compact lists.

## [S2] Design

1. Every LHM sensor with a finite value produces a reading; unknown types remain as `SensorKind.Other`.
2. Temperature filtering discards only non-finite values and values `<-50` or `>200`.
3. Default and Compact show all metrics; Compact prioritizes CPU temperatures.
4. Other UI, threshold and Dock behavior remains unchanged.

## [S3] Out of Scope

- Changes to asciichart, live-data disk writes or release publishing.
- Additional drivers or administrator permissions.

## Tasks

- [x] T1: Retain Other sensors and low temperatures in SensorService — acceptance: finite readings enter the snapshot (covers: S2).
- [x] T2: Show all metrics and retain CPU temperatures in FilterForLayout — acceptance: list count equals snapshot count (covers: S2; depends: T1).
- [x] T3: Verify the build — acceptance: compilation completes with zero errors (covers: S2; depends: T2).
