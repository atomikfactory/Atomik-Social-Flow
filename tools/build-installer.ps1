<#
.SYNOPSIS
    Builds the Windows installer (and a portable zip) for Atomik Social Flow.

.DESCRIPTION
    1. `dotnet publish` of src/AtomikSocialFlow.App as a self-contained, unpackaged win-x64 folder
       into artifacts/publish/win-x64 (the folder is wiped first so nothing stale ships; skip the
       whole step with -SkipPublish when the folder is already up to date).
    2. Locates the Inno Setup compiler (ISCC.exe), in this order: -InnoSetupCompiler, the
       INNOSETUP_ISCC environment variable, ISCC.exe on PATH, the usual Inno Setup 6 install
       locations, then a repo-local copy under .tools/. If none exists it downloads the pinned
       Tools.InnoSetup NuGet package (the official compiler, redistributed as-is) into .tools/,
       verifying its SHA-256 before extracting. Nothing is installed machine-wide.
    3. Compiles installer/AtomikSocialFlow.iss into
       artifacts/installer/AtomikSocialFlow-<version>-win-x64-Setup.exe.
    4. Unless -NoZip, also zips the publish folder into
       artifacts/installer/AtomikSocialFlow-<version>-win-x64.zip (portable, no installer), and
       writes SHA256SUMS.txt next to both.

    The version comes from <Version> in Directory.Build.props unless -Version is given.

.PARAMETER Configuration
    Build configuration to publish. Defaults to Release.

.PARAMETER Version
    Overrides the version read from Directory.Build.props (e.g. for a pre-release build).

.PARAMETER InnoSetupCompiler
    Full path to ISCC.exe. Skips the search and the download.

.PARAMETER SignToolCommand
    Optional Authenticode signing command run by Inno Setup on the setup executable and the
    uninstaller, without the file argument, which is appended as $f by Inno Setup. Use $q for a
    double quote. Example:
      'signtool.exe sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /sha1 <thumbprint>'
    When omitted the installer is unsigned and Windows SmartScreen will warn on first run.

.PARAMETER SkipPublish
    Reuse the existing artifacts/publish/win-x64 folder instead of publishing again.

.PARAMETER NoZip
    Do not produce the portable zip.

.EXAMPLE
    ./tools/build-installer.ps1
    Publishes, compiles the installer, zips, and prints the output paths.

.EXAMPLE
    ./tools/build-installer.ps1 -SkipPublish -NoZip
    Recompiles only the installer after editing installer/AtomikSocialFlow.iss.
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Version,
    [string]$InnoSetupCompiler,
    [string]$SignToolCommand,
    [switch]$SkipPublish,
    [switch]$NoZip
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$appProject = Join-Path $repoRoot 'src\AtomikSocialFlow.App\AtomikSocialFlow.App.csproj'
$setupScript = Join-Path $repoRoot 'installer\AtomikSocialFlow.iss'
$publishDir = Join-Path $repoRoot 'artifacts\publish\win-x64'
$outputDir = Join-Path $repoRoot 'artifacts\installer'
$toolsCache = Join-Path $repoRoot '.tools'

# Pinned Inno Setup compiler, fetched only when no local ISCC.exe is found. Bump both values together.
$innoPackageVersion = '6.4.3'
$innoPackageSha256 = '9D67A2B1155CA5BC825475CEB907AA357C5FEB42E474CFD5347EDDEEF5AD92A5'

function Get-ProjectVersion {
    $propsPath = Join-Path $repoRoot 'Directory.Build.props'
    $props = [xml](Get-Content -LiteralPath $propsPath -Raw)
    $node = $props.SelectSingleNode('/Project/PropertyGroup/Version')
    if ($null -eq $node -or [string]::IsNullOrWhiteSpace($node.InnerText)) {
        throw "No <Version> element found in $propsPath."
    }
    return $node.InnerText.Trim()
}

# Windows VERSIONINFO needs a purely numeric a.b.c.d; strip any SemVer pre-release/build suffix and pad.
function ConvertTo-FileVersion([string]$semver) {
    $match = [regex]::Match($semver, '^\d+(\.\d+){0,3}')
    if (-not $match.Success) {
        throw "Version '$semver' does not start with a numeric a.b.c part."
    }
    $parts = @($match.Value.Split('.'))
    while ($parts.Count -lt 4) { $parts += '0' }
    return ($parts -join '.')
}

function Find-InnoSetupCompiler {
    $candidates = New-Object System.Collections.Generic.List[string]
    if ($InnoSetupCompiler) { $candidates.Add($InnoSetupCompiler) }
    if ($env:INNOSETUP_ISCC) { $candidates.Add($env:INNOSETUP_ISCC) }
    $onPath = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($null -ne $onPath) { $candidates.Add($onPath.Source) }
    foreach ($root in @(${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs'))) {
        if ($root) { $candidates.Add((Join-Path $root 'Inno Setup 6\ISCC.exe')) }
    }
    $candidates.Add((Join-Path $toolsCache "innosetup\$innoPackageVersion\tools\ISCC.exe"))

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    if ($InnoSetupCompiler) {
        throw "ISCC.exe not found at -InnoSetupCompiler '$InnoSetupCompiler'."
    }
    return Install-InnoSetupCompiler
}

function Install-InnoSetupCompiler {
    $packageDir = Join-Path $toolsCache "innosetup\$innoPackageVersion"
    $nupkg = Join-Path $toolsCache "innosetup\tools.innosetup.$innoPackageVersion.nupkg"
    $url = "https://api.nuget.org/v3-flatcontainer/tools.innosetup/$innoPackageVersion/tools.innosetup.$innoPackageVersion.nupkg"

    Write-Host "Inno Setup compiler not found; downloading Tools.InnoSetup $innoPackageVersion from nuget.org into $packageDir"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $nupkg) | Out-Null
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $url -OutFile $nupkg -UseBasicParsing

    $actual = (Get-FileHash -LiteralPath $nupkg -Algorithm SHA256).Hash
    if ($actual -ne $innoPackageSha256) {
        Remove-Item -LiteralPath $nupkg -Force
        throw "SHA-256 mismatch for $url. Expected $innoPackageSha256, got $actual. Refusing to use it."
    }

    if (Test-Path -LiteralPath $packageDir) { Remove-Item -LiteralPath $packageDir -Recurse -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($nupkg, $packageDir)
    Remove-Item -LiteralPath $nupkg -Force

    $iscc = Join-Path $packageDir 'tools\ISCC.exe'
    if (-not (Test-Path -LiteralPath $iscc -PathType Leaf)) {
        throw "The downloaded package did not contain tools\ISCC.exe (looked in $packageDir)."
    }
    return $iscc
}

function Invoke-Publish {
    if (Test-Path -LiteralPath $publishDir) {
        Write-Host "Cleaning $publishDir"
        Remove-Item -LiteralPath $publishDir -Recurse -Force
    }
    Write-Host "Publishing $appProject ($Configuration, win-x64, self-contained) to $publishDir"
    & dotnet publish $appProject -c $Configuration -r win-x64 --self-contained true -o $publishDir -nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }
}

function Invoke-InnoSetup([string]$iscc, [string]$appVersion, [string]$fileVersion) {
    New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
    $arguments = @(
        "/DAppVersion=$appVersion",
        "/DAppFileVersion=$fileVersion",
        "/DPublishDir=$publishDir",
        "/DOutputDir=$outputDir"
    )
    if ($SignToolCommand) {
        # Inno Setup substitutes $f with the file to sign; PowerShell must not expand it, hence the single quotes.
        $arguments += ('/Ssigntool=' + $SignToolCommand + ' $f')
        $arguments += '/DSignTool=signtool'
    }
    $arguments += $setupScript

    Write-Host "Compiling $setupScript with $iscc"
    # ISCC prints one line per file it parses and compresses; keep only status, warnings, and errors.
    & $iscc @arguments | Where-Object { $_ -notmatch '^\s*(Compressing|Parsing \[|Reading file)' } | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "ISCC.exe failed with exit code $LASTEXITCODE." }

    $setupExe = Join-Path $outputDir "AtomikSocialFlow-$appVersion-win-x64-Setup.exe"
    if (-not (Test-Path -LiteralPath $setupExe -PathType Leaf)) {
        throw "ISCC.exe reported success but $setupExe was not produced."
    }
    return $setupExe
}

function New-PortableZip([string]$appVersion) {
    $zipPath = Join-Path $outputDir "AtomikSocialFlow-$appVersion-win-x64.zip"
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    Write-Host "Zipping $publishDir to $zipPath"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($publishDir, $zipPath, [IO.Compression.CompressionLevel]::Optimal, $false)
    return $zipPath
}

function Write-Checksums([string[]]$files) {
    $sumsPath = Join-Path $outputDir 'SHA256SUMS.txt'
    $lines = foreach ($file in $files) {
        $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $(Split-Path -Leaf $file)"
    }
    # sha256sum-compatible format: lowercase hash, two spaces, file name, LF line endings, no BOM.
    [IO.File]::WriteAllText($sumsPath, (($lines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
    return $sumsPath
}

if ($Version) { $appVersion = $Version } else { $appVersion = Get-ProjectVersion }
$fileVersion = ConvertTo-FileVersion $appVersion
Write-Host "Building Atomik Social Flow $appVersion (file version $fileVersion)"

if (-not $SkipPublish) {
    Invoke-Publish
}
elseif (-not (Test-Path -LiteralPath (Join-Path $publishDir 'AtomikSocialFlow.App.exe') -PathType Leaf)) {
    throw "-SkipPublish was given but $publishDir does not contain a published app. Run without -SkipPublish first."
}

$iscc = Find-InnoSetupCompiler
$outputs = @()
$outputs += Invoke-InnoSetup -iscc $iscc -appVersion $appVersion -fileVersion $fileVersion
if (-not $NoZip) {
    $outputs += New-PortableZip -appVersion $appVersion
}
$outputs += Write-Checksums -files $outputs

Write-Host ''
Write-Host 'Done:'
foreach ($output in $outputs) {
    $size = [math]::Round((Get-Item -LiteralPath $output).Length / 1MB, 1)
    Write-Host ("  {0}  ({1} MB)" -f $output, $size)
}
