param([string]$Configuration = "Release")
$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    $remainingText = & git grep -n -I --untracked --exclude-standard -P '(*UTF)\p{sc=Han}' -- .
    if ($LASTEXITCODE -eq 0) {
        $remainingText | Write-Host
        throw "English-only audit failed: untranslated text remains."
    }
    if ($LASTEXITCODE -gt 1) { throw "English-only audit could not run." }
    Write-Host "English-only audit passed: no Han characters in project text files."

    $compileGraph = & dotnet msbuild HardwareMonitorExtension/HardwareMonitorExtension.csproj -p:Platform=x64 -p:EnableMsixTooling=false -getItem:Compile
    if ($LASTEXITCODE -ne 0) { throw "Compile graph inspection failed" }
    $unexpected = ($compileGraph | ConvertFrom-Json).Items.Compile.Identity | Where-Object {
        $_ -notmatch '^(TemperatureMonitor[\\/]|HardwareMonitorExtension\.cs$|Program\.cs$)'
    }
    if ($unexpected) { throw "Retired or unexpected source included in build: $unexpected" }
    Write-Host "Temperature-only compile graph passed."
    foreach ($architecture in @("x64", "ARM64")) {
        $runtime = if ($architecture -eq "ARM64") { "win-arm64" } else { "win-x64" }
        & dotnet build HardwareMonitorExtension/HardwareMonitorExtension.csproj -c $Configuration --no-incremental -warnaserror `
            "-p:Platform=$architecture" -r $runtime -p:GenerateAppxPackageOnBuild=false -p:EnableMsixTooling=false
        if ($LASTEXITCODE -ne 0) { throw "Build failed: $architecture" }
        & dotnet build TemperatureService/TemperatureService.csproj -c $Configuration --no-incremental -warnaserror "-p:Platform=$architecture" -r $runtime
        if ($LASTEXITCODE -ne 0) { throw "Temperature service build failed: $architecture" }
    }
    & dotnet build tests/TemperatureChecks/TemperatureChecks.csproj -c $Configuration --no-incremental -warnaserror
    if ($LASTEXITCODE -ne 0) { throw "Temperature checks build failed" }
    & dotnet run --project tests/TemperatureChecks/TemperatureChecks.csproj -c $Configuration --no-build
    if ($LASTEXITCODE -ne 0) { throw "Temperature checks failed" }
    & git diff --check
    if ($LASTEXITCODE -ne 0) { throw "Diff whitespace check failed" }
}
finally { Pop-Location }
