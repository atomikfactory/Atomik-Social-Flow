<#
.SYNOPSIS
    Rebuilds the on-device helper (tools/android-helper/src/asf/*.java: Clip.java and Dump.java)
    into the small dex embedded in AtomikSocialFlow.Infrastructure.Adb.

.DESCRIPTION
    adb shell input text cannot type non-ASCII characters reliably (it throws on Android 17 for
    anything outside printable ASCII). Clip.java sets the device clipboard through the hidden
    IClipboard binder so the platform automation can paste instead (see
    docs/plan/10-pixel-11-field-fixes.md, finding F2, and IAdbClient.SendTextAsync's doc comment).
    Dump.java prints the UI hierarchy without uiautomator's idle wait, for screens that never go
    idle while a video preview plays (IAdbClient.DumpUiHierarchyAsync's fallback).

    This script compiles every helper class (--release 8, so the output dex is valid on every Android
    version the app supports) against android.jar, dexes it with d8 (--min-api 26), and copies the
    result to src/AtomikSocialFlow.Infrastructure.Adb/Resources/asf-clip.dex, the file the .NET
    build embeds as a resource -- so the .NET build itself never needs an Android SDK, only this
    script does, and only when the helper's source actually changes. A SHA-256 sidecar
    (asf-clip.dex.sha256, "<hex>  asf-clip.dex", the same shape `sha256sum` uses) is written next
    to it so a reviewer (or a test) can confirm the committed dex matches the committed source
    without recompiling.

    Nothing here touches adb or a device; it only invokes local build tools.

.PARAMETER JavacPath
    Explicit path to javac.exe. Default: the search order in Locate-Javac below.

.PARAMETER AndroidJarPath
    Explicit path to android.jar. Default: the highest-numbered platform under
    %LOCALAPPDATA%\Android\Sdk\platforms.

.PARAMETER D8Path
    Explicit path to d8.bat. Default: the highest-versioned build-tools under
    %LOCALAPPDATA%\Android\Sdk\build-tools.

.EXAMPLE
    pwsh tools/build-android-helper.ps1
#>
[CmdletBinding()]
param(
    [string]$JavacPath,
    [string]$AndroidJarPath,
    [string]$D8Path
)

$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
$SourceDir = Join-Path $PSScriptRoot 'android-helper\src\asf'
$ResourcesDir = Join-Path $RepoRoot 'src\AtomikSocialFlow.Infrastructure.Adb\Resources'
$OutputDexPath = Join-Path $ResourcesDir 'asf-clip.dex'
$OutputHashPath = Join-Path $ResourcesDir 'asf-clip.dex.sha256'
$MinApi = 26

function Fail([string]$Message) {
    Write-Error $Message
    exit 1
}

function Find-Javac {
    if ($JavacPath) {
        if (-not (Test-Path $JavacPath)) { Fail "-JavacPath '$JavacPath' does not exist." }
        return $JavacPath
    }

    if ($env:ASF_JAVAC -and (Test-Path $env:ASF_JAVAC)) { return $env:ASF_JAVAC }

    # Android Studio ships its own JBR (Java Build Runtime), which is what the validated prototype
    # used, and is reliably present even when no separate JDK is installed.
    $studioJavac = "${env:ProgramFiles}\Android\Android Studio\jbr\bin\javac.exe"
    if (Test-Path $studioJavac) { return $studioJavac }

    if ($env:JAVA_HOME) {
        $javaHomeJavac = Join-Path $env:JAVA_HOME 'bin\javac.exe'
        if (Test-Path $javaHomeJavac) { return $javaHomeJavac }
    }

    $onPath = Get-Command javac.exe -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }

    Fail (
        "Could not find javac.exe. Looked at:`n" +
        "  - '$studioJavac' (Android Studio's bundled JBR)`n" +
        "  - `$env:JAVA_HOME\bin\javac.exe (JAVA_HOME=$($env:JAVA_HOME))`n" +
        "  - javac.exe on PATH`n" +
        "Install Android Studio or a JDK, or pass -JavacPath explicitly."
    )
}

function Find-AndroidJar {
    if ($AndroidJarPath) {
        if (-not (Test-Path $AndroidJarPath)) { Fail "-AndroidJarPath '$AndroidJarPath' does not exist." }
        return $AndroidJarPath
    }

    if ($env:ASF_ANDROID_JAR -and (Test-Path $env:ASF_ANDROID_JAR)) { return $env:ASF_ANDROID_JAR }

    $sdkRoot = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } elseif ($env:ANDROID_SDK_ROOT) { $env:ANDROID_SDK_ROOT } else { "$env:LOCALAPPDATA\Android\Sdk" }
    $platformsDir = Join-Path $sdkRoot 'platforms'
    if (-not (Test-Path $platformsDir)) {
        Fail "No Android SDK 'platforms' directory found at '$platformsDir'. Install an Android SDK platform (any recent API level) via Android Studio's SDK Manager, or pass -AndroidJarPath explicitly."
    }

    $best = Get-ChildItem $platformsDir -Directory |
        Where-Object { Test-Path (Join-Path $_.FullName 'android.jar') } |
        ForEach-Object {
            $version = 0.0
            if ($_.Name -match 'android-(\d+(\.\d+)?)') { $version = [double]$Matches[1] }
            [PSCustomObject]@{ Path = (Join-Path $_.FullName 'android.jar'); Version = $version }
        } |
        Sort-Object Version -Descending |
        Select-Object -First 1

    if (-not $best) {
        Fail "No 'android.jar' found under any platform in '$platformsDir'. Install an Android SDK platform via Android Studio's SDK Manager, or pass -AndroidJarPath explicitly."
    }

    return $best.Path
}

function Find-D8 {
    if ($D8Path) {
        if (-not (Test-Path $D8Path)) { Fail "-D8Path '$D8Path' does not exist." }
        return $D8Path
    }

    if ($env:ASF_D8 -and (Test-Path $env:ASF_D8)) { return $env:ASF_D8 }

    $sdkRoot = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } elseif ($env:ANDROID_SDK_ROOT) { $env:ANDROID_SDK_ROOT } else { "$env:LOCALAPPDATA\Android\Sdk" }
    $buildToolsDir = Join-Path $sdkRoot 'build-tools'
    if (-not (Test-Path $buildToolsDir)) {
        Fail "No Android SDK 'build-tools' directory found at '$buildToolsDir'. Install Build-Tools via Android Studio's SDK Manager, or pass -D8Path explicitly."
    }

    $best = Get-ChildItem $buildToolsDir -Directory |
        Where-Object { Test-Path (Join-Path $_.FullName 'd8.bat') } |
        ForEach-Object {
            $version = [version]'0.0.0'
            [version]::TryParse($_.Name, [ref]$version) | Out-Null
            [PSCustomObject]@{ Path = (Join-Path $_.FullName 'd8.bat'); Version = $version }
        } |
        Sort-Object Version -Descending |
        Select-Object -First 1

    if (-not $best) {
        Fail "No 'd8.bat' found under any build-tools version in '$buildToolsDir'. Install Build-Tools via Android Studio's SDK Manager, or pass -D8Path explicitly."
    }

    return $best.Path
}

$SourceFiles = @(Get-ChildItem -Path $SourceDir -Filter '*.java' | ForEach-Object { $_.FullName })
if ($SourceFiles.Count -eq 0) {
    Fail "No helper sources found under '$SourceDir'."
}

$javac = Find-Javac
$androidJar = Find-AndroidJar
$d8 = Find-D8
Write-Host "javac:      $javac"
Write-Host "android.jar: $androidJar"
Write-Host "d8:         $d8"

$buildDir = Join-Path ([System.IO.Path]::GetTempPath()) ("asf-android-helper-build-" + [Guid]::NewGuid().ToString('N'))
$classesDir = Join-Path $buildDir 'classes'
$dexOutDir = Join-Path $buildDir 'out'
New-Item -ItemType Directory -Path $classesDir -Force | Out-Null
New-Item -ItemType Directory -Path $dexOutDir -Force | Out-Null

try {
    Write-Host "Compiling $($SourceFiles -join ', ') ..."
    # Windows PowerShell 5.1 turns any native stderr line (javac's "source value 8 is obsolete" warning)
    # into a terminating error under 'Stop'; exit codes are checked explicitly instead.
    $ErrorActionPreference = 'Continue'
    & $javac --release 8 -cp $androidJar -d $classesDir @SourceFiles
    if ($LASTEXITCODE -ne 0) { Fail "javac failed with exit code $LASTEXITCODE." }

    foreach ($expected in 'Clip.class', 'Dump.class') {
        if (-not (Test-Path (Join-Path $classesDir "asf\$expected"))) { Fail "javac did not produce 'asf\$expected'." }
    }

    # Sorted so the dex is reproducible regardless of directory enumeration order.
    $classFiles = @(Get-ChildItem -Path (Join-Path $classesDir 'asf') -Filter '*.class' | Sort-Object Name | ForEach-Object { $_.FullName })

    Write-Host "Dexing (--min-api $MinApi) ..."
    & $d8 --min-api $MinApi --output $dexOutDir @classFiles
    if ($LASTEXITCODE -ne 0) { Fail "d8 failed with exit code $LASTEXITCODE." }
    $ErrorActionPreference = 'Stop'

    $dexFile = Join-Path $dexOutDir 'classes.dex'
    if (-not (Test-Path $dexFile)) { Fail "d8 did not produce '$dexFile'." }

    New-Item -ItemType Directory -Path $ResourcesDir -Force | Out-Null
    Copy-Item $dexFile $OutputDexPath -Force

    $hash = (Get-FileHash -Path $OutputDexPath -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  asf-clip.dex`n" | Set-Content -Path $OutputHashPath -Encoding ascii -NoNewline

    $size = (Get-Item $OutputDexPath).Length
    Write-Host "Wrote $OutputDexPath ($size bytes, sha256 $hash)"
}
finally {
    Remove-Item -Recurse -Force $buildDir -ErrorAction SilentlyContinue
}
