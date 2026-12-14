#requires -Version 7.4
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$InnoSetupPath,
    [switch]$SkipMsixBuild
)
$ErrorActionPreference = 'Stop'
$repo = $PSScriptRoot
if (-not $IsWindows) { throw 'Build the Inno Setup installer on Windows.' }
if (-not $InnoSetupPath) {
    $InnoSetupPath = @(
        (Join-Path $env:LOCALAPPDATA 'Programs/Inno Setup 6/ISCC.exe'),
        (Join-Path (Get-Item 'Env:ProgramFiles(x86)').Value 'Inno Setup 6/ISCC.exe')
    ) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (-not $InnoSetupPath -or -not (Test-Path -LiteralPath $InnoSetupPath -PathType Leaf)) { throw 'Install Inno Setup 6.3+ or pass -InnoSetupPath.' }
[xml]$project = Get-Content -LiteralPath (Join-Path $repo 'HardwareMonitorExtension/HardwareMonitorExtension.csproj') -Raw
$version = [version]($project.Project.PropertyGroup.AppxPackageVersion | Where-Object { $_ } | Select-Object -First 1)
if ($version.Revision -ne 0) { throw 'Use an MSIX version ending in .0.' }
if (-not $SkipMsixBuild) {
    & (Join-Path $repo 'build-exe.ps1') -Configuration $Configuration -Platforms @('x64') -SkipInstaller
}
$name = "HardwareMonitorExtension_$($version)_x64"
$msix = Join-Path $repo "artifacts/AppPackages/$($name)_Test/$name.msix"
$cer = Join-Path $repo 'cert/HardwareMonitor.cer'
foreach ($file in @($msix,$cer)) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing build input: $file" }
}
# Inspect the actual signed MSIX and confirm the paired public certificate, without installing trust.
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.Security.Cryptography.Pkcs
$archive = [IO.Compression.ZipFile]::OpenRead($msix)
try {
    $manifestEntry = $archive.GetEntry('AppxManifest.xml')
    $signatureEntry = $archive.GetEntry('AppxSignature.p7x')
    if (-not $manifestEntry -or -not $signatureEntry) { throw 'MSIX manifest or signature missing.' }
    $reader = [IO.StreamReader]::new($manifestEntry.Open())
    try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
    $identity = $manifest.Package.Identity
    if ($identity.Name -ne 'HardwareMonitorExtension' -or $identity.Publisher -ne 'CN=HardwareMonitor' -or
        $identity.ProcessorArchitecture -ne 'x64' -or $identity.Version -ne $version.ToString()) { throw 'Unexpected MSIX identity, version or architecture.' }
    $stream = $signatureEntry.Open()
    $memory = [IO.MemoryStream]::new()
    try { $stream.CopyTo($memory); $bytes = $memory.ToArray() } finally { $stream.Dispose(); $memory.Dispose() }
    if ($bytes.Length -lt 5 -or [Text.Encoding]::ASCII.GetString($bytes,0,4) -ne 'PKCX') { throw 'Invalid MSIX signature header.' }
    $cms = [Security.Cryptography.Pkcs.SignedCms]::new()
    $cms.Decode([byte[]]$bytes[4..($bytes.Length-1)])
    $cms.CheckSignature($true)
    $certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($cer)
    try {
        if ($cms.SignerInfos.Count -ne 1 -or $cms.SignerInfos[0].Certificate.Thumbprint -ne $certificate.Thumbprint) { throw 'MSIX signer does not match the public certificate.' }
    } finally { $certificate.Dispose() }
} finally { $archive.Dispose() }

$payload = Join-Path $repo 'artifacts/InnoPayload'
if (Test-Path -LiteralPath $payload) { Remove-Item -LiteralPath $payload -Recurse -Force }
New-Item -ItemType Directory -Path $payload -Force | Out-Null
Copy-Item -LiteralPath $msix -Destination (Join-Path $payload 'HardwareMonitorExtension.msix')
Copy-Item -LiteralPath $cer -Destination (Join-Path $payload 'HardwareMonitor.cer')
$pawnIO = Join-Path $payload 'PawnIO_setup.exe'
Invoke-WebRequest -Uri 'https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe' -OutFile $pawnIO
if ((Get-FileHash -LiteralPath $pawnIO -Algorithm SHA256).Hash -ne '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032') { throw 'PawnIO prerequisite hash mismatch.' }
$signature = Get-AuthenticodeSignature -LiteralPath $pawnIO
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'CN=namazso\.eu(?:,|$)') { throw 'PawnIO prerequisite signature verification failed.' }
$serviceDir = Join-Path $payload 'TemperatureService'
& dotnet publish (Join-Path $repo 'TemperatureService/TemperatureService.csproj') -c $Configuration -r win-x64 --self-contained true -p:Platform=x64 -warnaserror -o $serviceDir
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $serviceDir 'HardwareMonitor.TemperatureService.exe'))) { throw 'Temperature service publish failed.' }
& $InnoSetupPath "/DAppVersion=$version" (Join-Path $repo 'setup.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
$setup = Join-Path $repo "artifacts/InnoInstaller/HardwareMonitorExtension-Setup-$version-x64.exe"
if (-not (Test-Path -LiteralPath $setup -PathType Leaf)) { throw "Setup output not found: $setup" }
Write-Host "Installer: $setup"
Get-FileHash -LiteralPath $setup -Algorithm SHA256
Write-Warning 'This build is a test artifact until it is production-signed, licensed for redistribution, and installation, upgrade and removal are verified on Windows.'
