# B7.5a: verify that centralizing version declarations changes no production package graph.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$inventory = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'resolved-inventory.json') | ConvertFrom-Json -AsHashtable
$dependency = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'dependency-security.json') | ConvertFrom-Json -AsHashtable
$rows = [System.Collections.Generic.List[string]]::new()
$graphCount = 0
$uncentralized = [System.Collections.Generic.List[string]]::new()
$inlineVersions = [System.Collections.Generic.List[string]]::new()
foreach ($project in $inventory['projects']) {
    if ($project['properties']['ManagePackageVersionsCentrally'] -ne 'true' -or
        $project['properties']['CentralPackageTransitivePinningEnabled'] -ne 'false' -or
        $project['properties']['CentralPackageVersionOverrideEnabled'] -ne 'false') {
        $uncentralized.Add($project['project'])
    }
    [xml]$source = Get-Content -Raw -LiteralPath (Join-Path (Join-Path $root 'src/Lively') $project['path'])
    foreach ($reference in $source.SelectNodes("//*[local-name()='PackageReference']")) {
        if ($reference.HasAttribute('Version') -or $reference.HasAttribute('VersionOverride') -or
            $null -ne $reference.SelectSingleNode("*[local-name()='Version' or local-name()='VersionOverride']")) {
            $inlineVersions.Add("$($project['project']): $($reference.GetAttribute('Include'))")
        }
    }
    foreach ($target in $project['targets']) {
        $prefix = "$($project['project'])|$($target['target'])"
        $rows.Add("G|$prefix")
        $graphCount++
        foreach ($package in $target['packages']) {
            $record = "$prefix|$($package['package'])"
            $rows.Add("P|$record")
            foreach ($edge in $package['dependencies'].GetEnumerator()) {
                $rows.Add("D|$record|$($edge.Key)|$($edge.Value)")
            }
        }
    }
}
$rows.Sort([StringComparer]::Ordinal)
$hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($rows -join [string][char]10)))).ToLowerInvariant()
$expected = '43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12'
$checks = [ordered]@{
    productionCentralized=($inventory['projectCount'] -eq 17 -and $uncentralized.Count -eq 0 -and $inlineVersions.Count -eq 0)
    graphUnchanged=($graphCount -eq 27 -and $rows.Count -eq 1330 -and $hash -ceq $expected -and $inventory['distinctPackageVersions'] -eq 87)
    contractPackageCountUnchanged=($dependency['contractPackageVersionCount'] -eq 45)
}
[ordered]@{
    schemaVersion=1; commit=$dependency['commit']; baselineCommit='41ad645c96dc6a546be93efc1640a9dbb75c0250'; baselineRun=49096042656
    checks=$checks; expectedGraphSha256=$expected; actualGraphSha256=$hash; graphCount=$graphCount; rowCount=$rows.Count
    uncentralizedProjects=@($uncentralized.ToArray()); inlineVersions=@($inlineVersions.ToArray())
    productionPackageVersionCount=$inventory['distinctPackageVersions']; contractPackageVersionCount=$dependency['contractPackageVersionCount']
    scope='Production graph identity/version/dependency edges only; contract count and existing contract/security gates, not complete contract graph equality or locked restore. Intentional future dependency changes require reviewed baseline update.'
    releaseApproved=$false
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $LogDirectory 'central-package-convergence.json') -Encoding utf8
$failed = @($checks.Keys | Where-Object { -not $checks[$_] })
if ($failed.Count -ne 0) { throw "Central package convergence failed: $($failed -join ', ')" }
Write-Host 'Verified centralized production package management and unchanged production restore graphs.'
