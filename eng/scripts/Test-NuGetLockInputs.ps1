# Require tracked, byte-identical NuGet locks before and after each locked restore.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$projects = @(& git -C $root ls-files -- '*.csproj')
if ($LASTEXITCODE -ne 0 -or $projects.Count -ne 18) { throw 'Unexpected tracked C# project count for locked restore.' }
$expected = @(foreach ($project in $projects) {
    if ($project -cnotmatch '^(src/Lively/Lively(?:[.][A-Za-z0-9]+)*|tests/Lively[.]Tests[.]Contracts)/[^/]+[.]csproj$') {
        throw "Unexpected locked restore project: $project"
    }
    ([IO.Path]::GetDirectoryName($project).Replace('\','/') + '/packages.lock.json')
})
$tracked = @(& git -C $root ls-files -- 'packages.lock.json' '*/packages.lock.json')
if ($LASTEXITCODE -ne 0 -or $tracked.Count -ne 18 -or @($expected | Where-Object { $_ -cnotin $tracked }).Count -ne 0) {
    throw 'Tracked NuGet lock file coverage differs from maintained project inventory.'
}
foreach ($relative in $expected) {
    $path = Join-Path $root $relative
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing tracked NuGet lock: $relative" }
    $committed = (& git -C $root rev-parse --verify "HEAD:$relative" | Select-Object -First 1)
    if ($LASTEXITCODE -ne 0 -or $committed -cnotmatch '^[0-9a-f]{40}$') { throw "Missing HEAD lock blob: $relative" }
    $actual = (& git -C $root hash-object --no-filters -- $path | Select-Object -First 1)
    if ($LASTEXITCODE -ne 0 -or $actual -cne $committed) { throw "Lock bytes differ from HEAD: $relative" }
}
Write-Host 'Verified all 18 tracked NuGet locks match HEAD byte-for-byte.'
