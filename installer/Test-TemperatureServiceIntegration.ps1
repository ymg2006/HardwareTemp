#requires -RunAsAdministrator
param(
    [Parameter(Mandatory)][string]$PublishDirectory,
    [Parameter(Mandatory)][string]$ReadyFile,
    [Parameter(Mandatory)][string]$StopFile
)
$ErrorActionPreference = 'Stop'
trap { $_ | Out-String | Set-Content -LiteralPath ($ReadyFile + '.error.txt'); break }
$serviceName = 'HardwareTempTemperatures'
if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
    throw 'An installed temperature service already exists; this isolated test will not modify it.'
}
if ((Get-Service PawnIO).Status -ne 'Running') { throw 'The PawnIO driver must already be running.' }
$testParent = Join-Path $env:ProgramFiles 'HardwareTempIntegration'
$testDirectory = Join-Path $testParent ('Verification-' + [guid]::NewGuid().ToString('N'))
$createdService = $false
try {
    New-Item -ItemType Directory -Path $testDirectory | Out-Null
    Copy-Item -Path (Join-Path $PublishDirectory '*') -Destination $testDirectory -Recurse
    $executable = Join-Path $testDirectory 'HardwareTemp.TemperatureService.exe'
    & $executable --diagnose | Set-Content -LiteralPath ($ReadyFile + '.diagnostics.json') -Encoding UTF8
    New-Service -Name $serviceName -BinaryPathName ('"' + $executable + '"') -StartupType Manual -DependsOn PawnIO | Out-Null
    $createdService = $true
    Start-Service -Name $serviceName
    (Get-Service $serviceName).WaitForStatus('Running', [TimeSpan]::FromSeconds(15))
    Get-CimInstance Win32_Service -Filter "Name='$serviceName'" |
        Select-Object Name, StartName, State, ProcessId, PathName |
        ConvertTo-Json | Set-Content -LiteralPath $ReadyFile -Encoding UTF8
    $deadline = [DateTime]::UtcNow.AddSeconds(40)
    while (-not (Test-Path -LiteralPath $StopFile) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 250 }
}
finally {
    if ($createdService) {
        Stop-Service -Name $serviceName -ErrorAction Continue
        (Get-Service $serviceName).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(15))
        & "$env:SystemRoot\System32\sc.exe" delete $serviceName | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Could not remove the isolated test service.' }
    }
    # Resolve and validate the absolute target before deleting only this test's protected directory.
    $resolved = [IO.Path]::GetFullPath($testDirectory)
    $allowed = [IO.Path]::GetFullPath($testParent) + [IO.Path]::DirectorySeparatorChar
    if (-not $resolved.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($resolved) -notmatch '^Verification-[a-f0-9]{32}$') { throw 'Unexpected cleanup target.' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
