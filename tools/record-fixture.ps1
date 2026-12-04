<#
.SYNOPSIS
    Records a YouTube UI fixture (hierarchy.xml + screenshot.png + activity.txt) from a real
    device into tests/Fixtures/youtube/<youtube-version>/<ScreenName>/, without needing the app
    built or running. See docs/updating-selectors.md and docs/diagnostics.md.

.DESCRIPTION
    Wraps the same capture the app's diagnostics page performs (IFixtureRecorder /
    FixtureRecorder in src/AtomikSocialFlow.Infrastructure/Diagnostics/FixtureRecorder.cs):

      1. Locates adb.exe using the same search order as docs/adb-setup.md / AdbLocator:
         an explicit -AdbPath override > PATH > %LOCALAPPDATA%\Android\Sdk\platform-tools >
         %ANDROID_HOME%\platform-tools > %ANDROID_SDK_ROOT%\platform-tools >
         C:\Program Files (x86)\Android\android-sdk\platform-tools.
      2. Resolves a device serial (an explicit -Serial, or the sole attached device).
      3. Reads YouTube's installed versionName via `dumpsys package com.google.android.youtube`.
      4. Captures `uiautomator dump /dev/tty` (via exec-out), `screencap -p` (via exec-out), and
         `dumpsys activity activities` filtered to the resumed-activity line(s).
      5. Writes hierarchy.xml, screenshot.png, and activity.txt under
         tests/Fixtures/youtube/<version>/<ScreenName>/ (or -DestinationRoot if given).

    Read-only: this script never taps, swipes, types, or launches anything on the device. Put the
    phone on the screen you want to capture yourself first (see docs/updating-selectors.md §1 for
    the "video preview blocks the dump" caveat).

.PARAMETER ScreenName
    The screen's name, matching the catalog's screen names (e.g. "ShortsEditorWithSound") or a
    descriptive variant name for a non-catalog capture (e.g. "SoundSearchTyped"). Becomes the
    fixture's leaf directory name.

.PARAMETER Serial
    The device serial to target (`adb -s <serial> ...`). Optional when exactly one device is
    attached; required (and the script will list what it saw) when zero or more than one device
    is attached.

.PARAMETER AdbPath
    An explicit path to adb.exe, bypassing the search order below. Must point at a file literally
    named adb.exe.

.PARAMETER DestinationRoot
    The fixtures root to write under. Defaults to tests/Fixtures/youtube relative to this script's
    location (i.e. the repository's normal fixture location).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/record-fixture.ps1 -ScreenName ShortsEditorWithSound

.EXAMPLE
    pwsh -ExecutionPolicy Bypass -File tools/record-fixture.ps1 -ScreenName Home -Serial ABCDEF01234567

.NOTES
    If your shell's execution policy blocks local scripts, run it with
    `powershell -ExecutionPolicy Bypass -File tools/record-fixture.ps1 ...` (or `pwsh` on
    PowerShell 7+) rather than changing the machine's policy.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ScreenName,

    [string]$Serial,

    [string]$AdbPath,

    [string]$DestinationRoot = (Join-Path $PSScriptRoot "..\tests\Fixtures\youtube")
)

$ErrorActionPreference = "Stop"

# YouTube's package name; extend/parameterize this if you adapt the script for another platform
# automation project (see docs/adding-a-platform.md).
$YouTubePackage = "com.google.android.youtube"

function Resolve-AdbPath {
    param([string]$Override)

    if ($Override) {
        if ([System.IO.Path]::GetFileName($Override) -ne "adb.exe") {
            throw "The -AdbPath value '$Override' must point directly at a file named adb.exe."
        }
        if (-not (Test-Path -LiteralPath $Override -PathType Leaf)) {
            throw "The -AdbPath value '$Override' does not exist."
        }
        return (Resolve-Path -LiteralPath $Override).Path
    }

    # 1. PATH
    $onPath = Get-Command "adb.exe" -ErrorAction SilentlyContinue
    if ($onPath) {
        return $onPath.Source
    }

    # 2. %LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe (Android Studio / standalone Platform Tools default)
    if ($env:LOCALAPPDATA) {
        $candidate = Join-Path $env:LOCALAPPDATA "Android\Sdk\platform-tools\adb.exe"
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            return $candidate
        }
    }

    # 3. %ANDROID_HOME%\platform-tools\adb.exe, then %ANDROID_SDK_ROOT%\platform-tools\adb.exe
    foreach ($variable in @("ANDROID_HOME", "ANDROID_SDK_ROOT")) {
        $root = [System.Environment]::GetEnvironmentVariable($variable)
        if ($root) {
            $candidate = Join-Path $root "platform-tools\adb.exe"
            if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                return $candidate
            }
        }
    }

    # 4. Legacy default installer location
    $legacy = "C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe"
    if (Test-Path -LiteralPath $legacy -PathType Leaf) {
        return $legacy
    }

    throw "adb.exe could not be located (checked -AdbPath, PATH, %LOCALAPPDATA%\Android\Sdk\platform-tools, " +
        "%ANDROID_HOME%\platform-tools, %ANDROID_SDK_ROOT%\platform-tools, and the legacy Program Files location). " +
        "Install Android SDK Platform Tools (see docs/adb-setup.md) or pass -AdbPath."
}

function Invoke-AdbRawBytes {
    <#
        Runs adb and returns raw stdout bytes, byte-safe (screencap -p output is a PNG). Uses
        Start-Process with file-redirected output rather than PowerShell's '>'/pipeline (which can
        corrupt binary stdout on Windows PowerShell 5.1) or ProcessStartInfo.ArgumentList (not
        reliably populated on the .NET Framework build Windows PowerShell 5.1 runs on) — temp-file
        redirection works identically on Windows PowerShell 5.1 and PowerShell 7+.
    #>
    param(
        [string]$AdbExePath,
        [string[]]$Arguments
    )

    $stdoutFile = [System.IO.Path]::GetTempFileName()
    $stderrFile = [System.IO.Path]::GetTempFileName()
    try {
        $process = Start-Process -FilePath $AdbExePath -ArgumentList $Arguments -NoNewWindow -Wait -PassThru `
            -RedirectStandardOutput $stdoutFile -RedirectStandardError $stderrFile

        if ($process.ExitCode -ne 0) {
            $stderrText = Get-Content -Raw -Path $stderrFile -ErrorAction SilentlyContinue
            throw "adb $($Arguments -join ' ') failed (exit $($process.ExitCode)): $stderrText"
        }

        return [System.IO.File]::ReadAllBytes($stdoutFile)
    }
    finally {
        Remove-Item -Force -ErrorAction SilentlyContinue -Path $stdoutFile, $stderrFile
    }
}

function Invoke-AdbText {
    param(
        [string]$AdbExePath,
        [string[]]$Arguments
    )

    $bytes = Invoke-AdbRawBytes -AdbExePath $AdbExePath -Arguments $Arguments
    return [System.Text.Encoding]::UTF8.GetString($bytes)
}

function Resolve-DeviceSerial {
    param(
        [string]$AdbExePath,
        [string]$RequestedSerial
    )

    if ($RequestedSerial) {
        return $RequestedSerial
    }

    $output = Invoke-AdbText -AdbExePath $AdbExePath -Arguments @("devices")
    $deviceLines = $output -split "`r?`n" |
        Where-Object { $_ -match '^\S+\s+device\s*$' } |
        ForEach-Object { ($_ -split '\s+')[0] }

    if ($deviceLines.Count -eq 0) {
        throw "No authorized device is attached (checked 'adb devices'). Connect and authorize a device, or pass -Serial."
    }
    if ($deviceLines.Count -gt 1) {
        throw "Multiple devices are attached ($($deviceLines -join ', ')). Pass -Serial to pick one."
    }

    return $deviceLines[0]
}

function Get-YouTubeVersionName {
    param(
        [string]$AdbExePath,
        [string]$DeviceSerial
    )

    $output = Invoke-AdbText -AdbExePath $AdbExePath -Arguments @("-s", $DeviceSerial, "shell", "dumpsys", "package", $YouTubePackage)
    $match = [regex]::Match($output, 'versionName=(?<version>\S+)')
    if (-not $match.Success) {
        throw "Could not find 'versionName=' in 'dumpsys package $YouTubePackage' output. Is YouTube installed on this device?"
    }

    return $match.Groups["version"].Value
}

# --- Main ---

$adbExe = Resolve-AdbPath -Override $AdbPath
Write-Host "Using adb: $adbExe"

$serial = Resolve-DeviceSerial -AdbExePath $adbExe -RequestedSerial $Serial
Write-Host "Target device: $serial"

$youtubeVersion = Get-YouTubeVersionName -AdbExePath $adbExe -DeviceSerial $serial
Write-Host "YouTube versionName: $youtubeVersion"

$destinationFolder = Join-Path (Join-Path $DestinationRoot $youtubeVersion) $ScreenName
New-Item -ItemType Directory -Force -Path $destinationFolder | Out-Null
Write-Host "Writing fixture to: $destinationFolder"

# uiautomator dump: `exec-out uiautomator dump /dev/tty` writes the XML to stdout, but the device
# appends a trailing status line straight after the closing tag with no newline of its own — e.g.
# "...</hierarchy>UI hierchary dumped to: /dev/tty" (that misspelling is the device's own, not a
# typo here). Strip it (anywhere in the text, not just at a line start) rather than committing it
# as part of the fixture; see docs/updating-selectors.md §1.
$hierarchyBytes = Invoke-AdbRawBytes -AdbExePath $adbExe -Arguments @("-s", $serial, "exec-out", "uiautomator", "dump", "/dev/tty")
$hierarchyText = [System.Text.Encoding]::UTF8.GetString($hierarchyBytes)
$hierarchyText = [regex]::Replace($hierarchyText, '(?i)UI hier\w+ dumped to:\s*\S*', '')
$hierarchyPath = Join-Path $destinationFolder "hierarchy.xml"
$utf8NoBom = [System.Text.UTF8Encoding]::new($false)
[System.IO.File]::WriteAllText($hierarchyPath, $hierarchyText.Trim() + "`n", $utf8NoBom)

# screenshot.png: raw PNG bytes, written as-is.
$screenshotBytes = Invoke-AdbRawBytes -AdbExePath $adbExe -Arguments @("-s", $serial, "exec-out", "screencap", "-p")
$screenshotPath = Join-Path $destinationFolder "screenshot.png"
[System.IO.File]::WriteAllBytes($screenshotPath, $screenshotBytes)

# activity.txt: the resumed-activity line(s) only, not the full (very long) `dumpsys activity
# activities` dump.
$activitiesText = Invoke-AdbText -AdbExePath $adbExe -Arguments @("-s", $serial, "shell", "dumpsys", "activity", "activities")
$resumedLines = $activitiesText -split "`r?`n" | Select-String -Pattern "topResumedActivity|ResumedActivity"
$activityPath = Join-Path $destinationFolder "activity.txt"
if ($resumedLines) {
    $activityText = ($resumedLines | ForEach-Object { $_.Line }) -join "`n"
    [System.IO.File]::WriteAllText($activityPath, $activityText + "`n", $utf8NoBom)
}
else {
    Write-Warning "No 'topResumedActivity'/'ResumedActivity' line found in 'dumpsys activity activities' output; activity.txt will be empty."
    [System.IO.File]::WriteAllText($activityPath, "", $utf8NoBom)
}

Write-Host ""
Write-Host "Recorded:"
Write-Host "  $hierarchyPath"
Write-Host "  $screenshotPath"
Write-Host "  $activityPath"
Write-Host ""
Write-Host "Reminder before committing:" -ForegroundColor Yellow
Write-Host "  - screenshot.png is git-ignored on purpose (tests/Fixtures/**/screenshot.png in .gitignore)" -ForegroundColor Yellow
Write-Host "    because it shows your own photos/videos and channel - do not force-add it." -ForegroundColor Yellow
Write-Host "  - hierarchy.xml can expose personal file names (gallery thumbnails carry the file name" -ForegroundColor Yellow
Write-Host "    as their content-desc - see survey finding S7 in docs/plan/07-youtube-ui-survey.md)." -ForegroundColor Yellow
Write-Host "    Replace any personal file/track names with the repo's neutral test fixtures" -ForegroundColor Yellow
Write-Host "    (e.g. 'asf-test-clip.mp4') before committing. Never hand-edit the XML otherwise -" -ForegroundColor Yellow
Write-Host "    re-record from the device so it reflects real UIAutomator output." -ForegroundColor Yellow
