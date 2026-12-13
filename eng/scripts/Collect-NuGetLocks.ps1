# Capture verified tracked NuGet lock files after successful locked restores.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory,[switch]$ProductionOnly)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Test-NuGetLockInputs.ps1')
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$inventory = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'resolved-inventory.json') | ConvertFrom-Json
if ($inventory.projectCount -ne 17) { throw 'Unexpected production project count.' }
$paths = @($inventory.projects | ForEach-Object {
    $project = Join-Path (Join-Path $root 'src/Lively') $_.path
    Join-Path (Split-Path -Parent $project) 'packages.lock.json'
})
if (-not $ProductionOnly) { $paths += (Join-Path $root 'tests/Lively.Tests.Contracts/packages.lock.json') }
$records = @(foreach ($path in $paths) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing generated NuGet lock: $path" }
    $relative = [IO.Path]::GetRelativePath($root,$path).Replace('\','/')
    $lock = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json -AsHashtable
    if ($lock['version'] -notin @(1,2,3) -or $null -eq $lock['dependencies'] -or $lock['dependencies'].Count -lt 1) {
        throw "Unexpected NuGet lock format: $relative"
    }
    $count = 0
    foreach ($graph in $lock['dependencies'].Values) {
        foreach ($entry in $graph.Values) {
            if ($entry['type'] -eq 'Project') { continue }
            if ([string]::IsNullOrWhiteSpace($entry['resolved']) -or
                [string]::IsNullOrWhiteSpace($entry['contentHash']) -or
                [Convert]::FromBase64String($entry['contentHash']).Length -ne 64) {
                throw "Invalid package content hash or version: $relative"
            }
            $count++
        }
    }
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    $destination = Join-Path (Join-Path $LogDirectory 'nuget-locks') $relative
    if ($ProductionOnly) {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
        Copy-Item -LiteralPath $path -Destination $destination
    } elseif ($relative.StartsWith('src/',[StringComparison]::Ordinal)) {
        if (-not (Test-Path -LiteralPath $destination -PathType Leaf) -or
            (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant() -cne $hash) {
            throw "Production lock changed during contract restore: $relative"
        }
    } else {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
        Copy-Item -LiteralPath $path -Destination $destination
    }
    [ordered]@{ path=$relative; sha256=$hash; bytes=(Get-Item -LiteralPath $path).Length; version=$lock['version']; graphCount=$lock['dependencies'].Count; packageRecords=$count }
})
$expected = if ($ProductionOnly) { 17 } else { 18 }
if ($records.Count -ne $expected -or @($records.path | Sort-Object -Unique).Count -ne $expected) { throw 'Unexpected generated lock count.' }
$name = if ($ProductionOnly) { 'production-lock-capture.json' } else { 'nuget-lock-capture.json' }
[ordered]@{
    schemaVersion=1; commit=(& git -C $root rev-parse HEAD | Select-Object -First 1)
    lockCount=$records.Count; locks=$records; generatedByNuGet=$true
    trackedInputsVerified=$true; productionLockedRestoreVerified=$true
    contractLockedRestoreVerified=(-not $ProductionOnly.IsPresent)
    lockedRestoreVerified=(-not $ProductionOnly.IsPresent); releaseApproved=$false
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $LogDirectory $name) -Encoding utf8
Write-Host "Captured $expected byte-identical tracked NuGet lock files after locked restore."
