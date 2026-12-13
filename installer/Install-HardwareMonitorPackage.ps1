param([Parameter(Mandatory)][string]$PackagePath)
$ErrorActionPreference = 'Stop'
# Register only this setup's package for the initiating user; close the extension during replacement.
Add-AppxPackage -Path $PackagePath -ForceApplicationShutdown -ErrorAction Stop
