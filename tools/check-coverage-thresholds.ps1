<#
.SYNOPSIS
    Enforces the AC-Q2 coverage gate (Domain / Application >= 85% line coverage) from the
    Cobertura reports `dotnet test -- --coverage --coverage-output-format cobertura` writes to
    TestResults/*.cobertura.xml, without any coverage-reporting tool beyond PowerShell's built-in
    XML support.

.DESCRIPTION
    Microsoft.Testing.Platform writes one Cobertura file per test project. Because several test
    projects exercise the same production assembly (e.g. both Application.Tests and every other
    unit-test project load AtomikSocialFlow.Domain.dll), a given source line can appear once per
    report with different hit counts, so this script cannot just read one report's <package
    line-rate="..."> attribute: it merges the reports first, keyed by (source file, line number),
    taking the maximum hit count seen for that line across all reports, and only then computes the
    combined rate per package (assembly). This mirrors what `reportgenerator` would do, at the
    cost of only handling line coverage (branch coverage is not read).

    Attribute values are read with GetAttribute(...) rather than dot-property access
    ($node.someAttribute): PowerShell's XML adapter lets a real .NET property on XmlElement (e.g.
    "Name", the element's tag name) silently shadow a same-named XML attribute accessed the same
    way, which would otherwise make every package's $package.name return the literal string
    "package" instead of the assembly name in its name="..." attribute.

.PARAMETER ResultsDirectory
    Where to look for *.cobertura.xml files. Defaults to TestResults under the repo root.

.PARAMETER Threshold
    Minimum acceptable line-coverage percentage. Defaults to 85 (AC-Q2).

.PARAMETER GatedPackages
    The assembly name(s) (Cobertura <package name="...">) to gate. Defaults to the two AC-Q2
    names: AtomikSocialFlow.Domain and AtomikSocialFlow.Application.

.EXAMPLE
    dotnet test AtomikSocialFlow.slnx --no-build -- --filter-not-trait "Category=Hardware" `
      --coverage --coverage-output-format cobertura --ignore-exit-code 8
    pwsh tools/check-coverage-thresholds.ps1

.NOTES
    Exits 1 (failing the CI step) when any gated package is below its threshold, or when no
    Cobertura reports are found at all (a silently-empty report is worse than a loud failure).
    See docs/testing.md "Coverage" for the numbers as of this writing and why Infrastructure.Adb /
    Platforms.Android(.YouTube) are not gated yet.
#>
[CmdletBinding()]
param(
    [string]$ResultsDirectory = (Join-Path $PSScriptRoot "..\TestResults"),
    [double]$Threshold = 85.0,
    [string[]]$GatedPackages = @("AtomikSocialFlow.Domain", "AtomikSocialFlow.Application")
)

$reportFiles = Get-ChildItem -Path $ResultsDirectory -Filter "*.cobertura.xml" -Recurse -ErrorAction SilentlyContinue
if (-not $reportFiles) {
    Write-Host "::error::No *.cobertura.xml reports found under '$ResultsDirectory'. Run 'dotnet test -- --coverage --coverage-output-format cobertura' first."
    exit 1
}

Write-Host "Merging $($reportFiles.Count) Cobertura report(s) from '$ResultsDirectory'..."

# filename -> lineNumber -> max hits seen across all reports
$fileLineHits = @{}
# filename -> package (assembly) name
$fileToPackageName = @{}

foreach ($reportFile in $reportFiles) {
    [xml]$xml = Get-Content -Path $reportFile.FullName -Raw
    foreach ($packageNode in $xml.SelectNodes("//package")) {
        $packageName = $packageNode.GetAttribute("name")
        foreach ($classNode in $packageNode.SelectNodes(".//class")) {
            $filename = $classNode.GetAttribute("filename")
            $fileToPackageName[$filename] = $packageName
            if (-not $fileLineHits.ContainsKey($filename)) {
                $fileLineHits[$filename] = @{}
            }

            $lineHits = $fileLineHits[$filename]
            foreach ($lineNode in $classNode.SelectNodes(".//line")) {
                $lineNumber = [int]$lineNode.GetAttribute("number")
                $hits = [int]$lineNode.GetAttribute("hits")
                if (-not $lineHits.ContainsKey($lineNumber) -or $hits -gt $lineHits[$lineNumber]) {
                    $lineHits[$lineNumber] = $hits
                }
            }
        }
    }
}

# Aggregate the merged per-line hit counts into one valid/covered total per package.
$packageValidLines = @{}
$packageCoveredLines = @{}
foreach ($filename in $fileLineHits.Keys) {
    $packageName = $fileToPackageName[$filename]
    if (-not $packageValidLines.ContainsKey($packageName)) {
        $packageValidLines[$packageName] = 0
        $packageCoveredLines[$packageName] = 0
    }

    foreach ($hits in $fileLineHits[$filename].Values) {
        $packageValidLines[$packageName]++
        if ($hits -gt 0) {
            $packageCoveredLines[$packageName]++
        }
    }
}

Write-Host ""
Write-Host ("{0,-45} {1,8} {2,8} {3,8}" -f "Package", "Lines", "Covered", "Rate")
$anyBelowThreshold = $false
foreach ($packageName in $GatedPackages) {
    $validLines = $packageValidLines[$packageName]
    $coveredLines = $packageCoveredLines[$packageName]
    if (-not $validLines) {
        Write-Host "::error::Package '$packageName' was not found in any Cobertura report (0 instrumented lines) - treating as a failure."
        $anyBelowThreshold = $true
        Write-Host ("{0,-45} {1,8} {2,8} {3,7}%" -f $packageName, 0, 0, "0.00")
        continue
    }

    $rate = [math]::Round(($coveredLines / $validLines) * 100, 2)
    Write-Host ("{0,-45} {1,8} {2,8} {3,7}%" -f $packageName, $validLines, $coveredLines, $rate)
    if ($rate -lt $Threshold) {
        Write-Host "::error::$packageName line coverage $rate% is below the required $Threshold% threshold."
        $anyBelowThreshold = $true
    }
}

if ($anyBelowThreshold) {
    exit 1
}

Write-Host ""
Write-Host "All gated packages meet the $Threshold% line-coverage threshold."
