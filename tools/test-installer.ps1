<#
.SYNOPSIS
    Smoke-tests a built Atomik Social Flow installer: silent per-user install, checks, a second
    install over the first (upgrade path), then silent uninstall and clean-up checks.

.DESCRIPTION
    Runs on the current machine, for the current user only (nothing is elevated):
      1. installs with /VERYSILENT /CURRENTUSER and checks the app, the self-contained runtimes,
         the Start Menu shortcut and the Apps & features registration are all present;
      2. installs again and checks the setup log shows the previous version being removed first;
      3. uninstalls with /VERYSILENT and checks everything is gone again, and that the user data
         folder (%LOCALAPPDATA%\AtomikSocialFlow) is exactly as it was before.
    Exits non-zero on the first failed check. Run locally after tools/build-installer.ps1, as part
    of the release procedure in CONTRIBUTING.md (there is no CI/CD to wire it into).

.PARAMETER Installer
    Path to the AtomikSocialFlow-<version>-win-x64-Setup.exe to test.

.PARAMETER KeepInstalled
    Stop after the checks in step 2 and leave the app installed.

.PARAMETER NoLaunch
    Skip starting the installed app (step 1 normally launches it, waits a few seconds, checks it
    is still running with a main window, and closes it). For environments without a desktop
    session.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Installer,
    [switch]$KeepInstalled,
    [switch]$NoLaunch
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Installer = (Resolve-Path -LiteralPath $Installer).Path
$appName = 'Atomik Social Flow'
$exeName = 'AtomikSocialFlow.App.exe'
$installDir = Join-Path $env:LOCALAPPDATA "Programs\$appName"
$dataDir = Join-Path $env:LOCALAPPDATA 'AtomikSocialFlow'
$registryKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{92CE997B-E428-45E1-8C0F-36C5D9ADAEAC}_is1'
$shortcut = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$appName.lnk"
$logDir = Join-Path $env:TEMP 'AtomikSocialFlow-installer-test'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null

function Assert-True([bool]$condition, [string]$message) {
    if (-not $condition) { throw "FAIL: $message" }
    Write-Host "  ok   $message"
}

# Everything under the data folder except logs\, which the app itself appends to when step 1 launches it.
function Get-DataSnapshot {
    if (-not (Test-Path -LiteralPath $dataDir)) { return $null }
    $logsPrefix = (Join-Path $dataDir 'logs') + [IO.Path]::DirectorySeparatorChar
    return (Get-ChildItem -LiteralPath $dataDir -Recurse -File |
        Where-Object { -not $_.FullName.StartsWith($logsPrefix, [StringComparison]::OrdinalIgnoreCase) } |
        Sort-Object FullName | ForEach-Object { "$($_.FullName)|$($_.Length)" }) -join "`n"
}

function Invoke-Setup([string]$logName) {
    $log = Join-Path $logDir $logName
    $process = Start-Process -FilePath $Installer -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CURRENTUSER', "/LOG=`"$log`"") -Wait -PassThru
    Assert-True ($process.ExitCode -eq 0) "setup exited with code 0 (log: $log)"
    return $log
}

function Wait-ForPathToDisappear([string]$path, [int]$timeoutSeconds) {
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)
    while ((Test-Path -LiteralPath $path) -and ((Get-Date) -lt $deadline)) { Start-Sleep -Milliseconds 250 }
}

$dataBefore = Get-DataSnapshot

Write-Host "1. Silent per-user install of $Installer"
Invoke-Setup 'install-1.log' | Out-Null
Assert-True (Test-Path -LiteralPath (Join-Path $installDir $exeName)) "$exeName installed in $installDir"
Assert-True (Test-Path -LiteralPath (Join-Path $installDir 'coreclr.dll')) '.NET runtime shipped (self-contained)'
Assert-True (Test-Path -LiteralPath (Join-Path $installDir 'Microsoft.WindowsAppRuntime.dll')) 'Windows App SDK runtime shipped (self-contained)'
# Regression guard: `dotnet publish` used to drop the compiled XAML and the resource index, and the
# published app then crashed at startup with 0xC000027B (see PublishWinUIXamlPayload in the App csproj).
Assert-True (Test-Path -LiteralPath (Join-Path $installDir 'AtomikSocialFlow.App.pri')) 'resource index (AtomikSocialFlow.App.pri) installed'
Assert-True (Test-Path -LiteralPath (Join-Path $installDir 'MainWindow.xbf')) 'compiled XAML (MainWindow.xbf) installed'
Assert-True (Test-Path -LiteralPath (Join-Path $installDir 'Views\PreparePage.xbf')) 'compiled XAML (Views\PreparePage.xbf) installed'
Assert-True (Test-Path -LiteralPath (Join-Path $installDir 'LICENSE.txt')) 'LICENSE.txt installed'
Assert-True (-not (Test-Path -LiteralPath (Join-Path $installDir 'AtomikSocialFlow.Domain.xml'))) 'XML documentation files excluded'
Assert-True (Test-Path -LiteralPath $shortcut) 'Start Menu shortcut created'
$registration = Get-ItemProperty -Path $registryKey -ErrorAction SilentlyContinue
Assert-True ($null -ne $registration) 'registered in Apps & features for the current user'
Assert-True (-not [string]::IsNullOrWhiteSpace($registration.DisplayVersion)) "DisplayVersion recorded ($($registration.DisplayVersion))"
$uninstaller = $registration.UninstallString.Trim('"')
Assert-True (Test-Path -LiteralPath $uninstaller) "uninstaller present ($uninstaller)"

if (-not $NoLaunch) {
    # The app is local-only and never touches the phone without user action; starting it only
    # detects adb/devices and appends to its own log under %LOCALAPPDATA%\AtomikSocialFlow\logs.
    $windowTitle = ''
    $app = Start-Process -FilePath (Join-Path $installDir $exeName) -PassThru
    Start-Sleep -Seconds 8
    $running = Get-Process -Id $app.Id -ErrorAction SilentlyContinue
    $exitCode = if ($null -eq $running) { '0x{0:X8}' -f $app.ExitCode } else { 'n/a' }
    if ($null -ne $running) {
        $windowTitle = $running.MainWindowTitle
        Stop-Process -Id $app.Id -Force
    }
    Assert-True ($null -ne $running) "installed app still running 8 s after launch (exit code $exitCode)"
    Assert-True ($windowTitle -eq $appName) "main window titled '$appName' (got '$windowTitle')"
}

Write-Host '2. Second install over the first (upgrade path)'
$upgradeLog = Invoke-Setup 'install-2.log'
Assert-True (Select-String -LiteralPath $upgradeLog -Pattern 'Removing the previously installed version' -Quiet) 'previous version removed before installing'
Assert-True (Test-Path -LiteralPath (Join-Path $installDir $exeName)) "$exeName still installed after upgrade"
Assert-True (Test-Path -LiteralPath $shortcut) 'Start Menu shortcut still present after upgrade'

if ($KeepInstalled) {
    Write-Host "Leaving $appName installed as requested (-KeepInstalled)."
    exit 0
}

Write-Host '3. Silent uninstall'
$uninstaller = (Get-ItemProperty -Path $registryKey).UninstallString.Trim('"')
$process = Start-Process -FilePath $uninstaller -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -Wait -PassThru
Assert-True ($process.ExitCode -eq 0) 'uninstaller exited with code 0'
Wait-ForPathToDisappear (Join-Path $installDir $exeName) 60
Assert-True (-not (Test-Path -LiteralPath (Join-Path $installDir $exeName))) 'application files removed'
Assert-True (-not (Test-Path -LiteralPath $shortcut)) 'Start Menu shortcut removed'
Assert-True ($null -eq (Get-ItemProperty -Path $registryKey -ErrorAction SilentlyContinue)) 'Apps & features registration removed'
Assert-True ((Get-DataSnapshot) -eq $dataBefore) "user data folder untouched ($dataDir)"

Write-Host 'PASS: installer smoke test succeeded.'
