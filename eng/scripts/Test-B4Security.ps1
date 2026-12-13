# Consolidated B4 source/contract checkpoint. Never grants release approval.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$commit = (& git -C $root rev-parse HEAD | Select-Object -First 1)
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve source commit.' }
function Read-Evidence([string]$Name) {
    Get-Content -Raw -LiteralPath (Join-Path $LogDirectory $Name) | ConvertFrom-Json -AsHashtable
}
function All-True($Map, [int]$Minimum) {
    if ($null -eq $Map -or $Map.Count -lt $Minimum) { return $false }
    return @($Map.Values | Where-Object { $_ -isnot [bool] -or -not $_ }).Count -eq 0
}
if (-not (All-True @{ a=$true; b=$true } 2) -or
    (All-True @{ a=$true; b=$false } 2) -or
    (All-True @{ a='true' } 1) -or
    (All-True @{ a=$true } 2)) { throw 'Checkpoint predicate self-check failed.' }
$b3 = Read-Evidence 'b3-isolation-checkpoint.json'
$acquisition = Read-Evidence 'asset-acquisition-checkpoint.json'
$dependency = Read-Evidence 'dependency-security.json'
$native = Read-Evidence 'native-output-evidence.json'
$packages = Read-Evidence 'native-package-evidence.json'
$installer = Read-Evidence 'installer-isolation.json'
$identities = @(Read-Evidence 'executable-identities.json')
$manifest = Get-Content -Raw -LiteralPath (Join-Path $root 'eng/asset-trust-manifest.json') | ConvertFrom-Json -AsHashtable
$trxFiles = @(Get-ChildItem -LiteralPath (Join-Path $LogDirectory 'contract-results') -Filter '*.trx' -File)
if ($trxFiles.Count -ne 1) { throw 'Expected exactly one contract TRX.' }
[xml]$trx = Get-Content -Raw -LiteralPath $trxFiles[0].FullName
$outcomes = @($trx.SelectNodes("//*[local-name()='UnitTestResult']"))
$counter = $trx.SelectSingleNode("//*[local-name()='ResultSummary']/*[local-name()='Counters']")
$passed = @($outcomes | Where-Object { $_.GetAttribute('outcome') -ceq 'Passed' }).Count
$runLines = @(Get-Content -LiteralPath (Join-Path $LogDirectory 'run.txt'))
$syntax = @(Get-Content -LiteralPath (Join-Path $LogDirectory 'powershell-syntax.txt'))
$dispositions = @('x64-header-review-required','neutral-il-review-required','exclude-alternate-runtime','block-non-x64-or-ambiguous','block-ambiguous-clr')
$summaryValid = @($native.architectureDispositionCounts).Count -eq $dispositions.Count
foreach ($name in $dispositions) {
    $rows = @($native.architectureDispositionCounts | Where-Object { $_.disposition -ceq $name })
    $actualCount = @($native.files | Where-Object { $_.architectureDisposition -ceq $name }).Count
    if ($rows.Count -ne 1 -or $rows[0].count -ne $actualCount) { $summaryValid = $false }
}
$badNative = @($native.files | Where-Object {
    $_.architectureDisposition -cnotin $dispositions -or $_.distributionApproved -isnot [bool] -or $_.distributionApproved -or
    $_.bytes -le 0 -or $_.sha256 -cnotmatch '^[0-9a-f]{64}$'
})
$blocked = @($native.files | Where-Object { $_.architectureDisposition -match '^(block-|exclude-)' })
$badPackages = @($packages.packages | Where-Object {
    $_.rawArchiveMatchesSidecar -ne $true -or $_.computedContentMatchesRestore -ne $true -or
    $_.metadataContentMatchesRestore -ne $true -or $null -ne $_.archiveReadError
})
$checks = [ordered]@{
    revisionBinding=($runLines -ccontains "Commit: $commit") -and @(@($b3,$acquisition,$dependency,$native) | Where-Object { $_.commit -cne $commit }).Count -eq 0
    syntaxEvidence=($syntax -contains 'Parse errors: 0') -and @($syntax | Where-Object { $_ -match '^Scripts parsed: [1-9][0-9]*$' }).Count -eq 1
    contractOutcomes=$null -ne $counter -and $outcomes.Count -ge 247 -and $passed -eq $outcomes.Count -and [int]$counter.GetAttribute('total') -eq $outcomes.Count -and [int]$counter.GetAttribute('passed') -eq $passed -and [int]$counter.GetAttribute('failed') -eq 0
    b3Isolation=(All-True $b3.checks 19) -and $b3.contractResults -eq $outcomes.Count
    historicalSchemas=@($b3.schemaBlobs).Count -eq 6 -and @($b3.schemaBlobs | Where-Object { $_.unchanged -ne $true -or $_.actual -cne $_.expected }).Count -eq 0
    acquisitionBoundaries=(All-True $acquisition.checks 15) -and $acquisition.approvedAssetCount -eq 0 -and @($acquisition.unexpectedKnownCallers).Count -eq 0
    installersBlocked=(All-True $installer 20) -and $identities.Count -eq 10
    dependencyAudit=$dependency.auditRequested -ceq 'all/low' -and $dependency.advisoryCounts.Count -eq 4 -and @($dependency.advisoryCounts.Values | Where-Object { $_ -ne 0 }).Count -eq 0 -and @($dependency.advisories).Count -eq 0 -and @($dependency.auditWarningCodes).Count -eq 0 -and @($dependency.resolutionWarningCodes).Count -eq 0 -and $dependency.unparsedAdvisoryWarningLines -eq 0
    packageConsistency=$packages.schemaVersion -eq 2 -and @($packages.packages).Count -ge 19 -and $badPackages.Count -eq 0 -and $native.selectedPackageCount -eq @($packages.packages).Count
    nativeEvidence=(All-True $native.checks 7) -and $native.outputFileCount -eq @($native.files).Count -and $native.outputFileCount -gt 0 -and @($native.entrypoints).Count -eq 10 -and $badNative.Count -eq 0 -and $summaryValid -and @($native.blockedOrAlternate).Count -eq $blocked.Count
    distributionDenied=$manifest.runtimeAcquisitionEnabled -eq $false -and @($manifest.approvedAssets).Count -eq 0 -and $native.approvedFileCount -eq 0 -and $dependency.releaseApproved -eq $false -and $native.releaseApproved -eq $false
}
$evidenceNames = @('run.txt','powershell-syntax.txt','b3-isolation-checkpoint.json','asset-acquisition-checkpoint.json','dependency-security.json','native-package-evidence.json','native-output-evidence.json','installer-isolation.json','executable-identities.json',("contract-results/" + $trxFiles[0].Name))
$evidence = @(foreach ($name in $evidenceNames) {
    [ordered]@{ path=$name; sha256=(Get-FileHash -LiteralPath (Join-Path $LogDirectory $name) -Algorithm SHA256).Hash.ToLowerInvariant() }
})
$report = [ordered]@{
    schemaVersion=1; commit=$commit; checks=$checks; sourceContractCheckpointPassed=(All-True $checks 11)
    contractResults=$outcomes.Count; passedContracts=$passed; observedAdvisoryCount=@($dependency.advisories).Count
    nativeFileCount=$native.outputFileCount; nativeBlockedOrAlternateCount=$blocked.Count
    selectedPackageCount=@($packages.packages).Count; approvedAssetCount=0; approvedFileCount=0
    evidence=$evidence; releaseApproved=$false
    remainingReleaseGates=@(
        'B5-B7: supported runtime, coordinated Windows App SDK and legacy/shared project convergence, reproducible package locks and ongoing advisory review.'
        'B6/B11: VLC process architecture, optional renderer selection and actual x64 payload closure; root ARM64 and alternate RID files excluded from consideration.'
        'B8-B10: real process ownership/lifecycle, IPC ACL and session behavior, bounded storage/recovery and Windows native correctness.'
        'B11: independent publisher/asset provenance and signatures, package-to-output attribution, redistribution licenses, verified mpv/WebView2/prerequisites, explicit payload allowlist, installer and desktop acceptance.'
        'B12: measured stabilization; no release until all applicable gates pass.'
    )
    scope='Consolidated diagnostic source/contract evidence only; not a security certification, installer approval or runtime verification.'
}
$report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $LogDirectory 'b4-security-checkpoint.json') -Encoding utf8
$failed = @($checks.Keys | Where-Object { -not $checks[$_] })
if ($failed.Count -ne 0) { throw "B4 checkpoint failed: $($failed -join ', ')" }
Write-Host "B4 security checkpoint: $($checks.Count) checks passed; $passed contract outcomes; release remains blocked."
