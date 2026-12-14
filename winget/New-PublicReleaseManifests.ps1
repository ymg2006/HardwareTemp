# Generate submission-ready WinGet manifests from a real, signed release installer.
# This script does not publish releases or submit pull requests.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+\.0$')]
    [string]$Version,
    [Parameter(Mandatory)]
    [ValidatePattern('^[A-Za-z0-9.+-]+$')]
    [string]$License,
    [Parameter(Mandatory)]
    [string]$InstallerPath,
    [switch]$VerifyPublishedAsset
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repo = 'https://github.com/ymg2006/HardwareMonitorCmdPal'
$id = 'ymg2006.HardwareMonitorCmdPal'
$shortVersion = $Version.Substring(0, $Version.Length - 2)
$expectedFile = "HardwareMonitorExtension-Setup-$shortVersion-x64.exe"
$installer = Get-Item -LiteralPath $InstallerPath
if ($installer.PSIsContainer -or $installer.Name -cne $expectedFile) {
    throw "Expected the x64 Advanced Installer asset named $expectedFile."
}
$project = Join-Path $root 'HardwareMonitorExtension/HardwareMonitorExtension.csproj'
$projectText = Get-Content -LiteralPath $project -Raw
if ($projectText -notmatch '<AppxPackageVersion>([^<]+)</AppxPackageVersion>' -or $Matches[1] -ne $Version) {
    throw 'The requested release version does not match AppxPackageVersion.'
}
$signature = Get-AuthenticodeSignature -LiteralPath $installer.FullName
if ($signature.Status -ne 'Valid') {
    throw "Installer Authenticode validation failed: $($signature.Status). Sign with the production publisher first."
}
$hash = (Get-FileHash -LiteralPath $installer.FullName -Algorithm SHA256).Hash
$url = "$repo/releases/download/v$Version/$expectedFile"
if ($VerifyPublishedAsset) {
    $temporaryFile = Join-Path ([System.IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString() + '.exe')
    try {
        Invoke-WebRequest -Uri $url -OutFile $temporaryFile -ErrorAction Stop
        if ((Get-FileHash -LiteralPath $temporaryFile -Algorithm SHA256).Hash -ne $hash) {
            throw 'The public GitHub release asset differs from the verified local installer.'
        }
    } finally {
        Remove-Item -LiteralPath $temporaryFile -Force -ErrorAction SilentlyContinue
    }
}

$out = Join-Path $root "artifacts/winget/manifests/y/ymg2006/HardwareMonitorCmdPal/$Version"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$versionManifest = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.version.1.6.0.schema.json
PackageIdentifier: $id
PackageVersion: $Version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: 1.6.0
"@
$installerManifest = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.installer.1.6.0.schema.json
PackageIdentifier: $id
PackageVersion: $Version
InstallerLocale: en-US
InstallerType: exe
InstallerSwitches:
  Silent: /exenoui /qn /norestart
  SilentWithProgress: /exenoui /qb /norestart
Scope: machine
InstallModes:
- interactive
- silent
- silentWithProgress
UpgradeBehavior: install
Installers:
- Architecture: x64
  InstallerUrl: $url
  InstallerSha256: $hash
ManifestType: installer
ManifestVersion: 1.6.0
"@
$localeManifest = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.defaultLocale.1.6.0.schema.json
PackageIdentifier: $id
PackageVersion: $Version
PackageLocale: en-US
Publisher: ymg2006
PublisherUrl: https://github.com/ymg2006
PackageName: Hardware Monitor Temperatures (ymg2006)
PackageUrl: $repo
License: $License
ShortDescription: Live CPU, GPU and storage temperatures in the PowerToys Command Palette Dock.
Description: A temperature-focused fork of HardwareMonitorCmdPal by zhang-astronaut. The extension supports live graphs, selectable sensors and a combined native Dock widget. A local read-only temperature service and PawnIO provide hardware readings.
Moniker: cmdpal-hardware-temperatures
Tags:
- windows-commandpalette-extension
- powertoys
- hardware
- temperature
- pawnio
ReleaseNotesUrl: $repo/releases/tag/v$Version
ManifestType: defaultLocale
ManifestVersion: 1.6.0
"@
foreach ($entry in @(
    @{ Name = "$id.yaml"; Content = $versionManifest },
    @{ Name = "$id.installer.yaml"; Content = $installerManifest },
    @{ Name = "$id.locale.en-US.yaml"; Content = $localeManifest }
)) {
    Set-Content -LiteralPath (Join-Path $out $entry.Name) -Value $entry.Content -Encoding utf8
}
& winget validate --manifest $out
if ($LASTEXITCODE -ne 0) { throw 'WinGet manifest validation failed.' }
Write-Host "Validated manifest directory: $out"
Write-Host "Installer SHA256: $hash"
if (-not $VerifyPublishedAsset) {
    Write-Warning 'Before submission, rerun with -VerifyPublishedAsset after publishing the exact installer.'
}
)]
    [string]$Version,
    [Parameter(Mandatory)]
    [ValidatePattern('^[A-Za-z0-9.+-]+$')]
    [string]$License,
    [Parameter(Mandatory)]
    [string]$InstallerPath,
    [switch]$VerifyPublishedAsset
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repo = 'https://github.com/ymg2006/HardwareMonitorCmdPal'
$id = 'ymg2006.HardwareMonitorCmdPal'
$shortVersion = $Version.Substring(0, $Version.Length - 2)
$expectedFile = "HardwareMonitorExtension-Setup-$shortVersion-x64.exe"
$installer = Get-Item -LiteralPath $InstallerPath
if ($installer.PSIsContainer -or $installer.Name -cne $expectedFile) {
    throw "Expected the x64 Advanced Installer asset named $expectedFile."
}
$project = Join-Path $root 'HardwareMonitorExtension/HardwareMonitorExtension.csproj'
$projectText = Get-Content -LiteralPath $project -Raw
if ($projectText -notmatch '<AppxPackageVersion>([^<]+)</AppxPackageVersion>' -or $Matches[1] -ne $Version) {
    throw 'The requested release version does not match AppxPackageVersion.'
}
$signature = Get-AuthenticodeSignature -LiteralPath $installer.FullName
if ($signature.Status -ne 'Valid') {
    throw "Installer Authenticode validation failed: $($signature.Status). Sign with the production publisher first."
}
$hash = (Get-FileHash -LiteralPath $installer.FullName -Algorithm SHA256).Hash
$url = "$repo/releases/download/v$Version/$expectedFile"
if ($VerifyPublishedAsset) {
    $temporaryFile = Join-Path ([System.IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString() + '.exe')
    try {
        Invoke-WebRequest -Uri $url -OutFile $temporaryFile -ErrorAction Stop
        if ((Get-FileHash -LiteralPath $temporaryFile -Algorithm SHA256).Hash -ne $hash) {
            throw 'The public GitHub release asset differs from the verified local installer.'
        }
    } finally {
        Remove-Item -LiteralPath $temporaryFile -Force -ErrorAction SilentlyContinue
    }
}

$out = Join-Path $root "artifacts/winget/manifests/y/ymg2006/HardwareMonitorCmdPal/$Version"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$versionManifest = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.version.1.6.0.schema.json
PackageIdentifier: $id
PackageVersion: $Version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: 1.6.0
"@
$installerManifest = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.installer.1.6.0.schema.json
PackageIdentifier: $id
PackageVersion: $Version
InstallerLocale: en-US
InstallerType: exe
InstallerSwitches:
  Silent: /exenoui /qn /norestart
  SilentWithProgress: /exenoui /qb /norestart
Scope: machine
InstallModes:
- interactive
- silent
- silentWithProgress
UpgradeBehavior: install
Installers:
- Architecture: x64
  InstallerUrl: $url
  InstallerSha256: $hash
ManifestType: installer
ManifestVersion: 1.6.0
"@
$localeManifest = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.defaultLocale.1.6.0.schema.json
PackageIdentifier: $id
PackageVersion: $Version
PackageLocale: en-US
Publisher: ymg2006
PublisherUrl: https://github.com/ymg2006
PackageName: Hardware Monitor Temperatures (ymg2006)
PackageUrl: $repo
License: $License
ShortDescription: Live CPU, GPU and storage temperatures in the PowerToys Command Palette Dock.
Description: A temperature-focused fork of HardwareMonitorCmdPal by zhang-astronaut. The extension supports live graphs, selectable sensors and a combined native Dock widget. A local read-only temperature service and PawnIO provide hardware readings.
Moniker: cmdpal-hardware-temperatures
Tags:
- windows-commandpalette-extension
- powertoys
- hardware
- temperature
- pawnio
ReleaseNotesUrl: $repo/releases/tag/v$Version
ManifestType: defaultLocale
ManifestVersion: 1.6.0
"@
foreach ($entry in @(
    @{ Name = "$id.yaml"; Content = $versionManifest },
    @{ Name = "$id.installer.yaml"; Content = $installerManifest },
    @{ Name = "$id.locale.en-US.yaml"; Content = $localeManifest }
)) {
    Set-Content -LiteralPath (Join-Path $out $entry.Name) -Value $entry.Content -Encoding utf8
}
& winget validate --manifest $out
if ($LASTEXITCODE -ne 0) { throw 'WinGet manifest validation failed.' }
Write-Host "Validated manifest directory: $out"
Write-Host "Installer SHA256: $hash"
if (-not $VerifyPublishedAsset) {
    Write-Warning 'Before submission, rerun with -VerifyPublishedAsset after publishing the exact installer.'
}
