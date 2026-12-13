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
    Assert ($register.Type -eq 1025 -and $register.Source -eq 'PowerShellScriptLauncher.dll' -and
        $register.Target -eq 'RunPowerShellFileScript') 'MSIX registration must run deferred with user impersonation and fail the transaction on error.'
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
$registrationData = [Text.Encoding]::BigEndianUnicode.GetString([Convert]::FromBase64String(
    ($actions | Where-Object Action -eq 'AI_DATA_SETTER_RegisterHardwareMonitorMsix').Target))
Assert ($registrationData.Contains('-PackagePath "[APPDIR]HardwareMonitorExtension.msix"') -and
    $registrationData.Contains('InstallHardwareMonitorPackage.ps1')) 'Registration must pass the installed payload path to the attached script.'
& {
    $registeredForTest = [System.Collections.Generic.List[string]]::new()
    function Add-AppxPackage([string]$Path, [switch]$ForceApplicationShutdown, [string]$ErrorAction) {
        Assert ($ForceApplicationShutdown -and $ErrorAction -eq 'Stop') 'Registration must replace running extension instances and propagate deployment errors.'
        $registeredForTest.Add($Path)
    }
    & (Join-Path $PSScriptRoot 'Install-HardwareMonitorPackage.ps1') -PackagePath 'expected.msix'
    Assert ($registeredForTest.Count -eq 1 -and $registeredForTest[0] -eq 'expected.msix') 'Registration must use the supplied package path.'
}
$files = @(Rows 'MsiFilesComponent')
Assert ($files.Count -gt 2) 'The wrapper must contain the MSIX, public certificate and temperature service.'
Assert (@($files | Where-Object { $_.SourcePath -match '\.pfx$' }).Count -eq 0) 'Private signing material must never be embedded.'
foreach ($file in $files) {
    Assert ($file.SourcePath -in @('installer\payload\HardwareMonitorExtension.msix', 'installer\payload\HardwareMonitor.cer') -or
        $file.SourcePath.StartsWith('installer\payload\TemperatureService\')) 'Unexpected installer payload.'
    Assert (Test-Path -LiteralPath (Join-Path $repo $file.SourcePath)) "Missing payload: $($file.SourcePath)"
}
function CheckService($Services, $Controls, $Components, $Directories) {
    $service = @($Services | Where-Object Name -eq 'HardwareMonitorTemperatures')
    Assert ($service.Count -eq 1 -and $service.ServiceType -eq 16 -and $service.StartType -eq 2 -and
        -not $service.StartName) 'The collector must be one automatic LocalSystem service.'
    Assert ($service.Dependencies -match 'PawnIO') 'The driver must start before the collector.'
    $control = $Controls | Where-Object Name -eq 'HardwareMonitorTemperatures'
    Assert ($control.Event -eq 163 -and $control.Wait -eq 1) 'MSI must start the service on install, stop before file updates, and stop/remove on uninstall.'
    $component = $Components | Where-Object Component -eq $service.Component_
    Assert ($component.KeyPath -eq 'HardwareMonitor.TemperatureService.exe') 'The service component must use its executable as key path.'
    $directoryId = $component.Directory_
    $visited = [System.Collections.Generic.HashSet[string]]::new()
    while ($directoryId -ne 'ProgramFiles64Folder') {
        Assert ($directoryId -and $directoryId -ne 'APPDIR' -and $visited.Add($directoryId)) 'The SYSTEM executable must reside under a fixed Program Files folder.'
        $directoryId = ($Directories | Where-Object Directory -eq $directoryId).Directory_Parent
    }
}
CheckService @(Rows 'MsiServInstComponent') @(Rows 'MsiServCtrlComponent') @(Rows 'MsiCompsComponent') @(Rows 'MsiDirsComponent')
$prerequisite = @(Rows 'PreReqComponent' | Where-Object DisplayName -eq 'PawnIO')
$search = @(Rows 'PreReqSearchComponent' | Where-Object Prereq -eq $prerequisite.PrereqKey)
Assert ($prerequisite.Count -eq 1 -and $prerequisite.SetupFileUrl -eq 'installer\payload\PawnIO_setup.exe' -and
    $prerequisite.NoUiComLine -eq '-install -silent') 'Setup must bundle the official PawnIO installer as a prerequisite.'
Assert ($search.SearchString -eq 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO\DisplayVersion' -and
    $search.VerMin -eq '2.0.0') 'Setup must preserve existing compatible PawnIO installations.'
Assert ((Get-FileHash (Join-Path $repo $prerequisite.SetupFileUrl) -Algorithm SHA256).Hash -eq
    '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032') 'The PawnIO prerequisite must match its pinned official hash.'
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
    CheckService @(Query 'SELECT `Name`, `ServiceType`, `StartType`, `StartName`, `Dependencies`, `Component_` FROM `ServiceInstall`' @('Name','ServiceType','StartType','StartName','Dependencies','Component_')) `
        @(Query 'SELECT `Name`, `Event`, `Wait` FROM `ServiceControl`' @('Name','Event','Wait')) `
        @(Query 'SELECT `Component`, `Directory_`, `KeyPath` FROM `Component`' @('Component','Directory_','KeyPath')) `
        @(Query 'SELECT `Directory`, `Directory_Parent` FROM `Directory`' @('Directory','Directory_Parent'))
    Write-Host 'Compiled MSI action checks passed.'
}
Write-Host 'Advanced Installer project and scoped removal checks passed.'
