#requires -Version 7.4
param([string]$PublishDirectory = (Join-Path $PSScriptRoot '../artifacts/PawnIOServiceTest'))
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$payload = (Resolve-Path -LiteralPath $PublishDirectory).Path
$ready = Join-Path $repo ('artifacts/pawnio-system-' + [guid]::NewGuid().ToString('N') + '.json')
$stop = $ready + '.stop'
$script = Join-Path $PSScriptRoot 'Test-TemperatureServiceIntegration.ps1'
$process = Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Verb RunAs -WindowStyle Hidden `
    -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',('"'+$script+'"'),
        '-PublishDirectory',('"'+$payload+'"'),'-ReadyFile',('"'+$ready+'"'),'-StopFile',('"'+$stop+'"')) -PassThru
try {
    $deadline = [DateTime]::UtcNow.AddSeconds(25)
    while (-not (Test-Path -LiteralPath $ready) -and [DateTime]::UtcNow -lt $deadline -and -not $process.HasExited) { Start-Sleep -Milliseconds 250 }
    if (-not (Test-Path -LiteralPath $ready)) { throw 'SYSTEM service did not start.' }
    $service = Get-Content -LiteralPath $ready -Raw | ConvertFrom-Json
    if ($service.StartName -ne 'LocalSystem' -or $service.State -ne 'Running') { throw 'Expected a running LocalSystem collector.' }
    $service | ConvertTo-Json | Set-Content (Join-Path $repo 'artifacts/pawnio-system-service.json')
    $probe = Join-Path $payload 'HardwareMonitor.TemperatureService.exe'
    $samples = @()
    # SCM reports Running before asynchronous backend initialization finishes. Allow a bounded warm-up.
    $deadline = [DateTime]::UtcNow.AddSeconds(25)
    while ($samples.Count -lt 3 -and [DateTime]::UtcNow -lt $deadline) {
        $sample = & $probe --pipe-probe | ConvertFrom-Json
        if ($sample -and $sample.Devices.Count -gt 0) { $samples += $sample }
        Start-Sleep -Milliseconds 1100
    }
    if ($samples.Count -lt 3) { throw 'The SYSTEM service did not return three fresh snapshots.' }
    foreach ($sample in $samples) {
        foreach ($category in 0..2) {
            if (-not ($sample.Devices | Where-Object { $_.Category -eq $category -and $_.Celsius -gt 0 })) {
                throw "Missing measured temperature for category $category."
            }
        }
    }
    $samples | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $repo 'artifacts/pawnio-system-samples.json')
    Get-Content -LiteralPath ($ready + '.diagnostics.json') -Raw | Set-Content (Join-Path $repo 'artifacts/pawnio-diagnostics.json')
    $samples[-1].Devices | Select-Object HardwareName, Celsius, SensorId | Format-Table -AutoSize
}
finally {
    Set-Content -LiteralPath $stop -Value 'stop'
    $null = $process.WaitForExit(20000)
    if (Test-Path -LiteralPath ($ready + '.error.txt')) { Write-Host (Get-Content -LiteralPath ($ready + '.error.txt') -Raw) }
}
if ($process.ExitCode -ne 0) { throw "SYSTEM integration test exited $($process.ExitCode)." }
if (Get-Service HardwareMonitorTemperatures -ErrorAction SilentlyContinue) { throw 'Isolated test service was not removed.' }
Write-Host 'SYSTEM service startup, real temperature reads, shutdown and cleanup passed.'
