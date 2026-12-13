#requires -Version 7.4
param(
    [string]$Configuration = 'Release',
    [switch]$SkipMsixBuild,
    [switch]$PrepareOnly,
    [string]$AdvancedInstallerPath
)

$ErrorActionPreference = 'Stop'
$repo = $PSScriptRoot
$projectFile = Join-Path $repo 'HardwareMonitor.aip'
$payloadDir = Join-Path $repo 'installer/payload'

if (-not $AdvancedInstallerPath) {
    $AdvancedInstallerPath = ($env:ADVINST_COM ?? '').Trim('"')
}
if (-not $AdvancedInstallerPath -or -not (Test-Path -LiteralPath $AdvancedInstallerPath)) {
    $AdvancedInstallerPath = Get-ChildItem "${env:ProgramFiles(x86)}/Caphyon/Advanced Installer */bin/x86/AdvancedInstaller.com" |
        Sort-Object { [version]($_.Directory.Parent.Parent.Name -replace '^Advanced Installer ', '') } -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}
if (-not $AdvancedInstallerPath -or -not (Test-Path -LiteralPath $AdvancedInstallerPath)) {
    throw 'Advanced Installer was not found. Pass -AdvancedInstallerPath or set ADVINST_COM.'
}

if (-not $SkipMsixBuild) {
    & (Join-Path $repo 'build-exe.ps1') -Configuration $Configuration -Platforms @('x64') -SkipInstaller
}

[xml]$appProject = Get-Content -LiteralPath (Join-Path $repo 'HardwareMonitorExtension/HardwareMonitorExtension.csproj') -Raw
$packageVersion = [version]($appProject.Project.PropertyGroup.AppxPackageVersion | Where-Object { $_ } | Select-Object -First 1)
# MSI upgrade comparison uses three version fields. Require an explicit version bump instead of silently losing the fourth field.
if ($packageVersion.Revision -ne 0) { throw 'Use an MSIX version ending in .0 and increment its build field for MSI wrapper upgrades.' }
$msiVersion = $packageVersion.ToString(3)
$msixName = "HardwareMonitorExtension_${packageVersion}_x64.msix"
$msixPath = Join-Path $repo "artifacts/AppPackages/HardwareMonitorExtension_${packageVersion}_x64_Test/$msixName"
$cerPath = Join-Path $repo 'cert/HardwareMonitor.cer'
foreach ($required in @($msixPath, $cerPath)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing build input: $required" }
}

# Check package identity and signing material without installing a package or trusting a certificate on the build machine.
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.Security.Cryptography.Pkcs
$archive = [IO.Compression.ZipFile]::OpenRead($msixPath)
try {
    $manifestEntry = $archive.GetEntry('AppxManifest.xml')
    $signatureEntry = $archive.GetEntry('AppxSignature.p7x')
    if (-not $manifestEntry -or -not $signatureEntry) { throw 'The payload must be a signed MSIX with an AppxManifest.xml.' }
    $reader = [IO.StreamReader]::new($manifestEntry.Open())
    try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
    $identity = $manifest.Package.Identity
    if ($identity.Name -ne 'HardwareMonitorExtension' -or $identity.Publisher -ne 'CN=HardwareMonitor' -or
        $identity.ProcessorArchitecture -ne 'x64' -or $identity.Version -ne $packageVersion.ToString()) {
        throw 'MSIX identity, publisher, architecture or version does not match the installer project.'
    }
    $signatureStream = $signatureEntry.Open()
    $signatureBytes = [IO.MemoryStream]::new()
    try { $signatureStream.CopyTo($signatureBytes); $bytes = $signatureBytes.ToArray() }
    finally { $signatureStream.Dispose(); $signatureBytes.Dispose() }
    if ($bytes.Length -lt 5 -or [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -ne 'PKCX') { throw 'Invalid MSIX signature header.' }
    $cms = [Security.Cryptography.Pkcs.SignedCms]::new()
    $cms.Decode([byte[]]$bytes[4..($bytes.Length - 1)])
    $cms.CheckSignature($true)
    $certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($cerPath)
    try {
        if ($cms.SignerInfos.Count -ne 1 -or $cms.SignerInfos[0].Certificate.Thumbprint -ne $certificate.Thumbprint) {
            throw 'The public certificate does not match the MSIX signer.'
        }
    }
    finally { $certificate.Dispose() }
}
finally { $archive.Dispose() }

New-Item -ItemType Directory -Force $payloadDir | Out-Null
Copy-Item -LiteralPath $msixPath -Destination (Join-Path $payloadDir 'HardwareMonitorExtension.msix') -Force
Copy-Item -LiteralPath $cerPath -Destination (Join-Path $payloadDir 'HardwareMonitor.cer') -Force

# Pin the official prerequisite. Preserve existing compatible PawnIO installations at setup time.
$pawnIoPath = Join-Path $payloadDir 'PawnIO_setup.exe'
if (-not (Test-Path -LiteralPath $pawnIoPath)) {
    Invoke-WebRequest 'https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe' -OutFile $pawnIoPath
}
$pawnIoHash = '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032'
if ((Get-FileHash -LiteralPath $pawnIoPath -Algorithm SHA256).Hash -ne $pawnIoHash) {
    throw 'PawnIO prerequisite checksum does not match the pinned official release.'
}
$pawnIoSignature = Get-AuthenticodeSignature -LiteralPath $pawnIoPath
if ($pawnIoSignature.Status -ne 'Valid' -or $pawnIoSignature.SignerCertificate.Subject -notmatch 'CN=namazso\.eu(?:,|$)') {
    throw 'PawnIO prerequisite must have a valid official Authenticode signature.'
}
& dotnet publish (Join-Path $repo 'TemperatureService/TemperatureService.csproj') -c $Configuration -r win-x64 `
    --self-contained true -p:Platform=x64 -warnaserror -o (Join-Path $payloadDir 'TemperatureService')
if ($LASTEXITCODE -ne 0) { throw 'Temperature service publish failed.' }
& $AdvancedInstallerPath /edit $projectFile /RefreshSync
if ($LASTEXITCODE -ne 0) { throw 'Temperature service payload synchronization failed.' }

& $AdvancedInstallerPath /edit $projectFile /SetVersion $msiVersion
if ($LASTEXITCODE -ne 0) { throw 'Advanced Installer could not update the project version.' }
& $AdvancedInstallerPath /edit $projectFile /SetPackageName "HardwareMonitorExtension-Setup-$msiVersion-x64.exe"
if ($LASTEXITCODE -ne 0) { throw 'Advanced Installer could not update the output name.' }
& (Join-Path $repo 'installer/Test-AdvancedInstallerProject.ps1')
if ($PrepareOnly) {
    Write-Host "Prepared $projectFile. Open it in Advanced Installer and click Build."
    return
}
& $AdvancedInstallerPath /rebuild $projectFile
if ($LASTEXITCODE -ne 0) { throw 'Advanced Installer build failed.' }
$setup = Join-Path $repo "artifacts/AdvancedInstaller/HardwareMonitorExtension-Setup-$msiVersion-x64.exe"
if (-not (Test-Path -LiteralPath $setup -PathType Leaf)) { throw "Setup output not found: $setup" }
Write-Host "Installer: $setup"
Get-FileHash -LiteralPath $setup -Algorithm SHA256
