$ErrorActionPreference = 'Stop'
# Remove only this extension for the user running the MSI transaction.
# Keep other publishers, other users and the separate settings directory intact.
Get-AppxPackage -Name 'HardwareMonitorExtension' |
    Where-Object { $_.Name -eq 'HardwareMonitorExtension' -and $_.Publisher -eq 'CN=HardwareMonitor' } |
    ForEach-Object { Remove-AppxPackage -Package $_.PackageFullName -ErrorAction Stop }
