param([string]$Configuration = "Release")
$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    foreach ($architecture in @("x64", "ARM64")) {
        $runtime = if ($architecture -eq "ARM64") { "win-arm64" } else { "win-x64" }
        & dotnet build HardwareMonitorExtension/HardwareMonitorExtension.csproj -c $Configuration --no-incremental -warnaserror `
            "-p:Platform=$architecture" -r $runtime -p:GenerateAppxPackageOnBuild=false -p:EnableMsixTooling=false
        if ($LASTEXITCODE -ne 0) { throw "Build failed: $architecture" }
    }
    & dotnet build tests/VisibilityChecks/VisibilityChecks.csproj -c $Configuration --no-incremental -warnaserror
    if ($LASTEXITCODE -ne 0) { throw "Core checks build failed" }
    & dotnet run --project tests/VisibilityChecks/VisibilityChecks.csproj -c $Configuration --no-build
    if ($LASTEXITCODE -ne 0) { throw "Core visibility checks failed" }
    & node --test tests/dashboard-visibility.test.cjs
    if ($LASTEXITCODE -ne 0) { throw "Dashboard visibility checks failed" }
    & git diff --check
    if ($LASTEXITCODE -ne 0) { throw "Diff whitespace check failed" }
}
finally { Pop-Location }
