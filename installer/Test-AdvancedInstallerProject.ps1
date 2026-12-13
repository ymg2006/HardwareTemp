param([string]$MsiPath)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
[xml]$project = Get-Content -LiteralPath (Join-Path $repo 'HardwareMonitor.aip') -Raw
function Assert($Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}
function Rows([string]$Component) {
    @($project.DOCUMENT.COMPONENT | Where-Object cid -eq "caphyon.advinst.msicomp.$Component").ROW
}
$actions = @(Rows 'MsiCustActComponent')
# Use action-bearing rows if a future Advanced Installer version renames the component.
if (-not $actions.Count) {
    $actions = @($project.DOCUMENT.COMPONENT.ROW | Where-Object { $_.Action -and $_.Type })
}
$sequence = @(Rows 'MsiInstExSeqComponent')
function CheckActions($Actions, $Sequence) {
    $trust = $Actions | Where-Object Action -eq 'TrustHardwareMonitorCertificate'
    $register = $Actions | Where-Object Action -eq 'RegisterHardwareMonitorMsix'
    $remove = $Actions | Where-Object Action -eq 'RemoveHardwareMonitorMsix'
    Assert ($trust.Type -eq 3074 -and $trust.Source -eq 'certificateinstaller.exe' -and
        $trust.Target -eq '/add "[APPDIR]HardwareMonitor.cer" machine TrustedPeople') 'Certificate trust must run deferred as SYSTEM.'
    Assert ($register.Type -eq 1025 -and $register.Source -eq 'msixinstaller.dll' -and
        $register.Target -eq 'InstallMsix') 'MSIX registration must use the deferred native action with user impersonation.'
    Assert ($remove.Type -eq 1025 -and $remove.Source -eq 'PowerShellScriptLauncher.dll') 'Removal must run deferred with user impersonation.'
    $trustSeq = $Sequence | Where-Object Action -eq $trust.Action
    $registerSeq = $Sequence | Where-Object Action -eq $register.Action
    $removeSeq = $Sequence | Where-Object Action -eq $remove.Action
    Assert ([int]$trustSeq.Sequence -lt [int]$registerSeq.Sequence -and [int]$trustSeq.Sequence -gt 4000) 'Trust must precede registration after files are installed.'
    Assert ($removeSeq.Condition -match 'NOT UPGRADINGPRODUCTCODE' -and $removeSeq.Condition -match 'Installed' -and
        $removeSeq.Condition -match 'REMOVE') 'Removal must exclude major upgrades and run only on uninstall.'
    Assert ($registerSeq.Condition -match 'NOT Installed' -and $registerSeq.Condition -match 'REMOVE <> "ALL"') 'Registration must run on install and repair, excluding removal.'
}
CheckActions $actions $sequence
$files = @(Rows 'MsiFilesComponent')
Assert ($files.Count -eq 2) 'The wrapper must contain exactly the MSIX and public certificate.'
Assert (@($files | Where-Object { $_.SourcePath -match '\.pfx$' }).Count -eq 0) 'Private signing material must never be embedded.'
foreach ($file in $files) {
    Assert ($file.SourcePath -in @('installer\payload\HardwareMonitorExtension.msix', 'installer\payload\HardwareMonitor.cer')) 'Unexpected installer payload.'
    Assert (Test-Path -LiteralPath (Join-Path $repo $file.SourcePath)) "Missing payload: $($file.SourcePath)"
}
$build = Rows 'BuildComponent'
Assert ($build.MsiPackageType -eq 'x64' -and $build.FilesInsideExe -eq 'true') 'The setup must be a self-contained x64 EXE.'

# Exercise removal with mocks; no package registration or certificate trust is changed.
& {
    $removedForTest = [System.Collections.Generic.List[string]]::new()
    function Get-AppxPackage([string]$Name) {
        Assert ($Name -eq 'HardwareMonitorExtension') 'Uninstall must query the exact package identity.'
        [pscustomobject]@{ Name = $Name; Publisher = 'CN=HardwareMonitor'; PackageFullName = 'expected' }
        [pscustomobject]@{ Name = $Name; Publisher = 'CN=AnotherPublisher'; PackageFullName = 'unrelated' }
    }
    function Remove-AppxPackage([string]$Package, [string]$ErrorAction) { $removedForTest.Add($Package) }
    & (Join-Path $PSScriptRoot 'Remove-HardwareMonitorPackage.ps1')
    Assert ($removedForTest.Count -eq 1 -and $removedForTest[0] -eq 'expected') 'Removal must preserve unrelated publishers.'
}

if ($MsiPath) {
    # OpenDatabase mode 0 is read-only. Query the compiled action flags and sequence.
    $installer = New-Object -ComObject WindowsInstaller.Installer
    $database = $installer.OpenDatabase((Resolve-Path -LiteralPath $MsiPath).Path, 0)
    function Query([string]$Sql, [string[]]$Columns) {
        $view = $database.OpenView($Sql)
        $view.Execute()
        try {
            while ($record = $view.Fetch()) {
                $row = @{}
                for ($i = 0; $i -lt $Columns.Count; $i++) { $row[$Columns[$i]] = $record.StringData($i + 1) }
                [pscustomobject]$row
            }
        }
        finally { $view.Close() }
    }
    $compiledActions = @(Query 'SELECT `Action`, `Type`, `Source`, `Target` FROM `CustomAction`' @('Action', 'Type', 'Source', 'Target'))
    $compiledSequence = @(Query 'SELECT `Action`, `Condition`, `Sequence` FROM `InstallExecuteSequence`' @('Action', 'Condition', 'Sequence'))
    CheckActions $compiledActions $compiledSequence
    Write-Host 'Compiled MSI action checks passed.'
}
Write-Host 'Advanced Installer project and scoped removal checks passed.'
