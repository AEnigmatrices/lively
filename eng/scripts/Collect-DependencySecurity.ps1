# Collect restore-warning evidence; diagnostic builds remain diagnostic.
# This report is NOT a complete supply-chain audit or release approval.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LogDirectory,
    [switch]$RequireCleanAdvisoryEvidence
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path

function Read-Advisories([string[]]$Lines) {
    $pattern = "warning\s+(NU190[1-4]):\s+Package '([^']+)' ([^\s]+) has a known (low|moderate|high|critical) severity vulnerability,\s+(https://[^\s]+)"
    $rows = [System.Collections.Generic.List[object]]::new()
    $unparsed = 0
    $auditWarnings = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $resolutionWarnings = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($line in $Lines) {
        if ($line -match $pattern) {
            $rows.Add([ordered]@{ code=$Matches[1]; package=$Matches[2]; version=$Matches[3]; severity=$Matches[4].ToLowerInvariant(); advisory=$Matches[5] })
        }
        elseif ($line -match '(?:warning|error)\s+NU190[1-4]:') {
            $unparsed++
        }
        if ($line -match '(?:warning|error)\s+(NU1900|NU1905):') { $null = $auditWarnings.Add($Matches[1]) }
        if ($line -match '(?:warning|error)\s+(NU1603|NU1605|NU1608|NU1701):') { $null = $resolutionWarnings.Add($Matches[1]) }
    }
    $unique = @($rows | Sort-Object -Property { "$($_.package)/$($_.version)/$($_.code)/$($_.advisory)" } -Unique)
    [pscustomobject]@{
        advisories=$unique; unparsed=$unparsed
        auditWarnings=@($auditWarnings | Sort-Object)
        resolutionWarnings=@($resolutionWarnings | Sort-Object)
    }
}

# Exercise parser, deduplication and adverse conditions before consuming logs.
$sample = "warning NU1903: Package 'Synthetic' 1.0.0 has a known high severity vulnerability, https://example.invalid/advisory"
$control = Read-Advisories @($sample, $sample, 'warning NU1900: unavailable', 'warning NU1605: downgrade', 'warning NU1902: unrecognized format')
if ($control.advisories.Count -ne 1 -or $control.advisories[0].severity -cne 'high' -or
    $control.unparsed -ne 1 -or 'NU1900' -notin $control.auditWarnings -or 'NU1605' -notin $control.resolutionWarnings) {
    throw 'Dependency advisory parser self-check failed.'
}

Push-Location $root
try {
    $inventory = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'resolved-inventory.json') | ConvertFrom-Json
    $logs = @('restore.txt','contract-restore.txt')
    $lines = foreach ($name in $logs) {
        $path = Join-Path $LogDirectory $name
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing restore evidence: $name" }
        Get-Content -LiteralPath $path
    }
    $result = Read-Advisories @($lines)
    $packages = @($inventory.projects | ForEach-Object { $_.targets } | ForEach-Object { $_.packages } | ForEach-Object { $_.package } | Sort-Object -Unique)
    if ($packages.Count -ne $inventory.distinctPackageVersions -or $inventory.projectCount -ne 17) { throw 'Resolved package inventory inconsistent.' }
    # Require exactly the reviewed Magick package pair in production and
    # contract restore graphs. This is a resolution gate, not binary approval.
    $expectedMagick = @('Magick.NET.Core/15.1.2', 'Magick.NET-Q8-AnyCPU/15.1.2')
    $productionMagick = @($packages | Where-Object { $_ -match '^Magick\.NET' })
    $testAssets = Get-Content -Raw -LiteralPath (Join-Path $root 'tests/Lively.Tests.Contracts/obj/project.assets.json') | ConvertFrom-Json -AsHashtable
    $testMagick = @($testAssets.targets.Values | ForEach-Object { $_.Keys } | Where-Object { $_ -match '^Magick\.NET' } | Sort-Object -Unique)
    foreach ($graph in @(@{ name='production'; packages=$productionMagick }, @{ name='contracts'; packages=$testMagick })) {
        if (@($graph.packages).Count -ne $expectedMagick.Count -or
            @($expectedMagick | Where-Object { $_ -cnotin $graph.packages }).Count -ne 0) {
            throw "Unexpected Magick.NET resolution in $($graph.name): $($graph.packages -join ', ')"
        }
    }
    # Retain the full contract graph inventory for this targeted version gate.
    $testPackages = @($testAssets.targets.Values | ForEach-Object { $_.GetEnumerator() } |
        Where-Object { $_.Value['type'] -eq 'package' } | ForEach-Object { $_.Key } | Sort-Object -Unique)
    # B7.4a: .NET 11 supplies these APIs; the explicit legacy packages
    # were flagged NU1510 and appeared only in their declaring library graphs.
    $retiredFrameworkPackages = @('System.Drawing.Primitives','System.Buffers','System.Memory','System.Runtime.CompilerServices.Unsafe')
    $retiredProduction = @($packages | Where-Object { ($_ -split '/', 2)[0] -in $retiredFrameworkPackages })
    $retiredContracts = @($testPackages | Where-Object { ($_ -split '/', 2)[0] -in $retiredFrameworkPackages })
    $redundancyWarnings = @($lines | Where-Object { $_ -match '\bNU1510:' })
    # B7.4b2: require complete absence, not merely a patched version.
    # Any return of these historical package identities needs explicit review.
    $retiredSecurityPins = @('System.Private.Uri','System.Text.RegularExpressions')
    $productionCompatibility = @($packages | Where-Object { ($_ -split '/', 2)[0] -in $retiredSecurityPins })
    $testCompatibility = @($testPackages | Where-Object { ($_ -split '/', 2)[0] -in $retiredSecurityPins })
    $compatibilityAbsent = $productionCompatibility.Count -eq 0 -and $testCompatibility.Count -eq 0
    # Browser wrapper and Chromium native runtime must resolve as the
    # upstream package's coordinated release set, not independent upgrades.
    $cefRequired = @('CefSharp.Common.NETCore/158.0.70', 'CefSharp.WinForms.NETCore/158.0.70',
        'chromiumembeddedframework.runtime/158.0.7',
        'chromiumembeddedframework.runtime.win-x64/158.0.7')
    $cefAllowed = $cefRequired + @('chromiumembeddedframework.runtime.win-x86/158.0.7',
        'chromiumembeddedframework.runtime.win-arm64/158.0.7')
    $cefPackages = @($packages | Where-Object { $_ -match '^(CefSharp[.]|chromiumembeddedframework[.])' })
    $cefTestPackages = @($testPackages | Where-Object { $_ -match '^(CefSharp[.]|chromiumembeddedframework[.])' })
    if (@($cefRequired | Where-Object { $_ -notin $cefPackages }).Count -ne 0 -or
        @($cefPackages | Where-Object { $_ -notin $cefAllowed }).Count -ne 0 -or
        $cefTestPackages.Count -ne 0) {
        throw "Unexpected CefSharp/Chromium resolution: production=$($cefPackages -join ', '); contracts=$($cefTestPackages -join ', ')"
    }
    $counts = [ordered]@{}
    foreach ($severity in @('low','moderate','high','critical')) {
        $counts[$severity] = @($result.advisories | Where-Object { $_.severity -eq $severity }).Count
    }
    $affected = @($result.advisories | Group-Object -Property { "$($_.package)/$($_.version)" } | ForEach-Object {
        $key = $_.Name
        $consumers = @($inventory.projects | Where-Object {
            $key -in @($_.targets | ForEach-Object { $_.packages } | ForEach-Object { $_.package })
        } | ForEach-Object { $_.project } | Sort-Object -Unique)
        [ordered]@{ packageVersion=$key; advisoryCount=$_.Count; productionConsumers=$consumers }
    })
    $blockers = [System.Collections.Generic.List[string]]::new()
    if ($counts.high + $counts.critical -gt 0) { $blockers.Add('High or critical NuGet advisories observed.') }
    if ($result.auditWarnings.Count -gt 0 -or $result.unparsed -gt 0) { $blockers.Add('Audit source or advisory parsing evidence incomplete.') }
    if ($result.resolutionWarnings.Count -gt 0) { $blockers.Add('Dependency resolution or compatibility warnings observed.') }
    $commit = (& git rev-parse HEAD | Select-Object -First 1)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve current commit.' }
    $report = [ordered]@{
        schemaVersion=1; commit=$commit; auditRequested='all/low'; evidenceFiles=$logs
        productionProjectCount=$inventory.projectCount; productionPackageVersionCount=$packages.Count
        productionProjectsWithoutAssets=@($inventory.projects | Where-Object { -not $_.assetsPresent } | ForEach-Object { $_.project })
        magickResolution=@{ expected=$expectedMagick; production=$productionMagick; contracts=$testMagick }
        compatibilityResolution=@{ retiredIdentities=$retiredSecurityPins; production=$productionCompatibility; contracts=$testCompatibility; absenceVerified=$compatibilityAbsent }
        retiredFrameworkResolution=@{ identities=$retiredFrameworkPackages; production=$retiredProduction; contracts=$retiredContracts; redundancyWarningCount=$redundancyWarnings.Count }
        cefResolution=@{ required=$cefRequired; allowed=$cefAllowed; production=$cefPackages; contracts=$cefTestPackages }
        contractPackageVersionCount=$testPackages.Count
        advisoryCounts=$counts; affectedPackages=$affected; advisories=@($result.advisories)
        auditWarningCodes=@($result.auditWarnings); resolutionWarningCodes=@($result.resolutionWarnings)
        unparsedAdvisoryWarningLines=$result.unparsed
        observedReleaseBlockers=@($blockers.ToArray())
        releaseApproved=$false
        scope='Observed restore-warning diagnostics only. Audit source freshness, all project-level suppression/effective settings, test graph inventory, native binaries, framework support, and distribution approval require independent evidence. No warnings is not proof of safety.'
    }
    $report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $LogDirectory 'dependency-security.json') -Encoding utf8
    Write-Host "Dependency evidence: $($packages.Count) production package/version pairs; low=$($counts.low), moderate=$($counts.moderate), high=$($counts.high), critical=$($counts.critical). Release not approved."
    if (-not $compatibilityAbsent) {
        throw "Retired security-pin package reappeared: production=$($productionCompatibility -join ', '); contracts=$($testCompatibility -join ', '). Review dependency evidence."
    }
    Write-Host 'Verified both retired security-pin package identities absent from all production and contract graphs.'
    if ($retiredProduction.Count -ne 0 -or $retiredContracts.Count -ne 0 -or $redundancyWarnings.Count -ne 0) {
        throw 'Redundant framework package resolution or NU1510 warning remains; review dependency evidence.'
    }
    Write-Host 'Verified retired framework package identities absent from production and contract graphs; no NU1510 warnings.'
    if ($blockers.Count -gt 0) {
        Write-Warning ($blockers -join ' ')
        if ($RequireCleanAdvisoryEvidence) { throw 'Observed dependency security blockers remain.' }
    }
}
finally { Pop-Location }
