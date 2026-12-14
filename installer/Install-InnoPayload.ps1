# Windows-only helper invoked by setup.iss. Never run this script from an untrusted location.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Prepare','Install','Register','Remove')][string]$Action,
    [Parameter(Mandatory)][string]$InstallRoot,
    [string]$PawnIOInstaller
)
$ErrorActionPreference = 'Stop'
$expectedRoot = Join-Path $env:ProgramFiles 'HardwareTemp'
if ([IO.Path]::GetFullPath($InstallRoot).TrimEnd('\') -ne $expectedRoot) { throw 'Installation requires the fixed, protected Program Files directory.' }
$serviceName = 'HardwareTempTemperatures'
$serviceExe = Join-Path $expectedRoot 'TemperatureService\HardwareTemp.TemperatureService.exe'
$packageName = 'HardwareTemp'
$publisher = 'CN=HardwareTemp'
$msix = Join-Path $expectedRoot 'HardwareTemp.msix'
$cert = Join-Path $expectedRoot 'HardwareTemp.cer'
$uninstallKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{25E8AA87-9E86-4135-A7D6-F6AF8FF2D24F}_is1'

function Get-OwnedService {
    $existing = Get-CimInstance Win32_Service -Filter "Name='$serviceName'"
    if ($existing -and $existing.PathName.Trim('"') -ne $serviceExe) {
        throw 'A conflicting Hardware Monitor service is installed. Uninstall that product before proceeding.'
    }
    if ($existing) { Get-Service -Name $serviceName }
}
function Stop-OwnedService {
    $service = Get-OwnedService
    if ($service -and $service.Status -ne 'Stopped') {
        Stop-Service -Name $serviceName -ErrorAction Stop
        $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
    }
}
function Assert-NotReparsePoint([string]$Path) {
    if (Test-Path -LiteralPath $Path) {
        if ((Get-Item -LiteralPath $Path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing to use a reparse point: $Path"
        }
    }
}
function Test-CompatiblePawnIO {
    if (-not (Get-Service PawnIO -ErrorAction SilentlyContinue)) { return $false }
    foreach ($entry in @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue)) {
        if ($entry.DisplayName -match '^PawnIO(?:\s|$)') {
            $version = $null
            if ([version]::TryParse([string]$entry.DisplayVersion, [ref]$version) -and $version -ge [version]'2.0') { return $true }
        }
    }
    return $false
}

try {
    switch ($Action) {
        'Prepare' {
            Assert-NotReparsePoint $expectedRoot
            Assert-NotReparsePoint (Split-Path -Parent $serviceExe)
            $existing = Get-OwnedService
            # The previous preview/upstream package has another MSIX identity. Never remove other users' packages automatically.
            if (Get-AppxPackage -AllUsers -Name 'HardwareMonitorExtension' | Where-Object Publisher -eq 'CN=HardwareMonitor') {
                throw 'Remove the old HardwareMonitorExtension MSIX before installing HardwareTemp. The identity has changed.'
            }
            if ((Get-Service -Name 'HardwareMonitorTemperatures' -ErrorAction SilentlyContinue) -or (Test-Path -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{F29D43B2-4F87-4B9D-A1F6-AE34B12D6267}_is1')) {
                throw 'Uninstall the earlier Hardware Monitor / HardwareTemp preview installer before installing the renamed service.'
            }
            $ownInstall = Test-Path -LiteralPath $uninstallKey
            if (-not $ownInstall -and (Get-AppxPackage -AllUsers -Name $packageName)) {
                throw 'An existing MSIX of Hardware Monitor was detected. Uninstall the other version before installing this fork.'
            }
            if ($existing -and -not $ownInstall) { throw 'An existing temperature service is not owned by this installer.' }
            if (-not (Test-CompatiblePawnIO)) {
                if (Get-Service PawnIO -ErrorAction SilentlyContinue) { throw 'An existing PawnIO installation could not be verified as compatible. Upgrade it using the official PawnIO installer first.' }
                $expectedHash = '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032'
                if ((Get-FileHash -LiteralPath $PawnIOInstaller -Algorithm SHA256).Hash -ne $expectedHash) { throw 'PawnIO checksum mismatch.' }
                $signature = Get-AuthenticodeSignature -LiteralPath $PawnIOInstaller
                if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'CN=namazso\.eu(?:,|$)') { throw 'PawnIO signature validation failed.' }
                $result = Start-Process -FilePath $PawnIOInstaller -ArgumentList '-install','-silent' -Wait -PassThru
                if ($result.ExitCode -in 3010,1641) { exit 3010 }
                if ($result.ExitCode -ne 0 -or -not (Test-CompatiblePawnIO)) { throw 'PawnIO installation failed or requires a restart.' }
            }
            Stop-OwnedService
        }
        'Install' {
            Assert-NotReparsePoint $expectedRoot
            Assert-NotReparsePoint (Split-Path -Parent $serviceExe)
            if (-not (Test-Path -LiteralPath $serviceExe -PathType Leaf)) { throw 'The temperature service executable is missing.' }
            # This is the exact public certificate paired with the signed MSIX at build time.
            $packageCertificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($cert)
            try {
                if ($packageCertificate.Subject -ne $publisher) { throw 'The packaged certificate does not match the HardwareTemp publisher.' }
            } finally { $packageCertificate.Dispose() }
            Import-Certificate -FilePath $cert -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
            $created = $false
            try {
                if (-not (Get-OwnedService)) {
                    New-Service -Name $serviceName -BinaryPathName ('"' + $serviceExe + '"') -DisplayName 'HardwareTemp Temperature Service' -StartupType Automatic -DependsOn 'PawnIO' | Out-Null
                    $created = $true
                }
                Start-Service -Name $serviceName
                (Get-Service -Name $serviceName).WaitForStatus('Running', [TimeSpan]::FromSeconds(30))
            } catch {
                if ($created) {
                    Stop-OwnedService
                    & sc.exe delete $serviceName | Out-Null
                }
                throw
            }
        }
        'Register' {
            # Inno invokes this phase in the initiating desktop user's context.
            Add-AppxPackage -Path $msix -ForceApplicationShutdown -ErrorAction Stop
            if (-not (Get-AppxPackage -Name $packageName | Where-Object Publisher -eq $publisher)) { throw 'MSIX registration was not found for the initiating user.' }
        }
        'Remove' {
            # Do not remove the shared PawnIO driver or certificates, and never remove all users' packages.
            $service = Get-OwnedService
            if ($service) {
                Stop-OwnedService
                & sc.exe delete $serviceName | Out-Null
                if ($LASTEXITCODE -ne 0) { throw 'Could not remove the owned temperature service.' }
            }
            Get-AppxPackage -Name $packageName | Where-Object Publisher -eq $publisher | Remove-AppxPackage -ErrorAction Stop
        }
    }
    exit 0
} catch {
    Write-Error -ErrorAction Continue $_
    exit 1
}
