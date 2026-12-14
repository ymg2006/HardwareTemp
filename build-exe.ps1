# Build signed MSIX + out-of-box EXE installer for the CmdPal extension.
#
# Build steps:
#     1. Ensure cert/HardwareTemp.pfx and .cer match the manifest publisher CN=HardwareTemp.
#     2. Build signed MSIX packages under AppPackages/<Name>_<Version>_<Platform>/.
#     3. Compile the Inno Setup installer, which imports the certificate and runs Add-AppxPackage.
#
# Prerequisites: .NET 11 SDK, Windows SDK 10.0.26100 (signtool + UAP platform), Inno Setup 6.
param(
    [string]$Configuration = "Release",
    [string[]]$Platforms = @("x64"),
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"

# The public-facing EXE is built from setup.iss and the complete service/MSIX payload.
if (-not $SkipInstaller) {
    if ($Platforms.Count -ne 1 -or $Platforms[0] -ne 'x64') {
        throw 'The Inno wrapper supports x64 only. Use -SkipInstaller for other MSIX architectures.'
    }
    & (Join-Path $PSScriptRoot 'build-inno-installer.ps1') -Configuration $Configuration
    return
}
$env:Path = "C:\Program Files\dotnet;$env:Path"

$RootDir    = $PSScriptRoot
$ProjectDir = Join-Path $RootDir "HardwareMonitorExtension"
$ProjectFile = Join-Path $ProjectDir "HardwareMonitorExtension.csproj"
$CertDir    = Join-Path $RootDir "cert"
# Keep packages under the repository artifacts directory to avoid recursively packaging them into the MSIX.
$PackagesDir = Join-Path $RootDir "artifacts\AppPackages"
$CertSubject = "CN=HardwareTemp"   # Must exactly match the Publisher in Package.appxmanifest.
$PfxPassword = "HardwareMonitor"

$Inno = @(
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if (-not $SkipInstaller -and -not $Inno) { throw 'Inno Setup 6 not found' }

# ---------- 1. Reuse the signing certificate so updates do not need a new certificate import ----------
$pfx = Join-Path $CertDir "HardwareTemp.pfx"
$cer = Join-Path $CertDir "HardwareTemp.cer"
if (-not (Test-Path $pfx)) {
    New-Item -ItemType Directory -Force $CertDir | Out-Null
    $cert = Get-ChildItem Cert:\CurrentUser\My |
        Where-Object { $_.Subject -eq $CertSubject } | Select-Object -First 1
    if (-not $cert) {
        $cert = New-SelfSignedCertificate -Type Custom `
            -Subject $CertSubject `
            -KeyAlgorithm RSA -KeyLength 2048 `
            -KeyUsage DigitalSignature `
            -FriendlyName "HardwareTemp CmdPal signing" `
            -CertStoreLocation "Cert:\CurrentUser\My" `
            -TextExtension @(
                "2.5.29.37={text}1.3.6.1.5.5.7.3.3,1.3.6.1.4.1.311.10.3.13",  # Code Signing + Lifetime Signing
                "2.5.29.19={text}"                                             # End Entity
            )
    }
    # Export through .NET because Export-PfxDocument is unavailable in some PowerShell versions.
    [System.IO.File]::WriteAllBytes($pfx, $cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $PfxPassword))
    Export-Certificate   -Cert $cert -FilePath $cer -Type CERT             | Out-Null
    Write-Host "Created signing cert $($cert.Thumbprint) -> $pfx"
} else {
    Write-Host "Reusing existing signing cert -> $pfx"
}

# ---------- 2. Prefer Windows SDK signtool; fall back to NuGet BuildTools ----------
$signtool = @(
    (Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1).FullName,
    (Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools\*\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1).FullName
) | Where-Object { $_ } | Select-Object -First 1
if (-not $signtool) { throw 'signtool.exe not found (install Windows SDK 10.0.26100)' }
Write-Host "signtool: $signtool"

# dotnet MSBuild does not inherit Visual Studio's tools root. Resolve the real symbols tool
# rather than letting the MSIX targets search inside the .NET SDK directory.
$symbolsArguments = @()
$vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio/Installer/vswhere.exe"
if (Test-Path -LiteralPath $vswhere) {
    $symbolsTool = & $vswhere -all -products '*' -find '**/AppxPackage/x64/MsPdbCmf.exe' |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if ($symbolsTool) { $symbolsArguments += "-p:MsPdbCmfExeFullpath=$symbolsTool" }
}

foreach ($Platform in $Platforms) {
    $runtime = "win-$Platform"

    # Read AppxPackageVersion from the project and match the exact output to exclude stale packages.
    $version = ((Select-String -Path $ProjectFile -Pattern '<AppxPackageVersion>(.*?)</AppxPackageVersion>').Matches[0].Groups[1].Value)
    Write-Host "=== MSIX $Platform ($version) ==="

    & dotnet build $ProjectFile `
        --configuration $Configuration `
        --runtime $runtime `
        --self-contained true `
        -p:Platform=$Platform `
        -p:UapAppxPackageBuildMode=SideloadOnly `
        -p:GenerateAppxPackageOnBuild=true `
        -p:AppxPackageDir="$PackagesDir\" `
        -p:AppxPackageSigningEnabled=false `
        @symbolsArguments
    if ($LASTEXITCODE -ne 0) { throw "build failed for $Platform" }

    $msix = Get-ChildItem $PackagesDir -Recurse -Filter "*.msix" |
        Where-Object { $_.Name -in @("HardwareMonitorExtension_${version}_$Platform.msix", "HardwareTemp_${version}_$Platform.msix") } |
        Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    if (-not $msix) { throw "msix not found for $Platform ($version)" }
    # The manifest-generation task cannot read password-protected PFX files. Sign the completed
    # package directly with the SDK tool, which supports the PFX password without importing trust.
    & $signtool sign /fd SHA256 /f $pfx /p $PfxPassword $msix.FullName
    if ($LASTEXITCODE -ne 0) { throw "MSIX signing failed for $Platform" }
    Copy-Item -LiteralPath $cer -Destination (Join-Path $msix.DirectoryName ($msix.BaseName + ".cer")) -Force
    # Produce a stable filename independent of the MSBuild project name.
    $signedDir = Join-Path $RootDir 'artifacts/SignedMsix'
    New-Item -ItemType Directory -Path $signedDir -Force | Out-Null
    $signedPath = Join-Path $signedDir "HardwareTemp_${version}_$Platform.msix"
    Copy-Item -LiteralPath $msix.FullName -Destination $signedPath -Force
    Write-Host "MSIX: $($msix.FullName) ($([math]::Round($msix.Length/1MB,1)) MB)"

    if ($SkipInstaller) { continue }

    Write-Host "=== Installer $Platform ==="
    & $Inno "/DPlatform=$Platform" (Join-Path $RootDir "setup.iss")
    if ($LASTEXITCODE -ne 0) { throw "Inno failed for $Platform" }
}

Get-ChildItem (Join-Path $RootDir "bin\Release\installer") -ErrorAction SilentlyContinue |
    Select-Object Name, Length
