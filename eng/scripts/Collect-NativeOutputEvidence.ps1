# Inspect compiled outputs without loading or running them. Diagnostics only.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path

function Read-PeHeader([string]$Path) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    $reader = [IO.BinaryReader]::new($stream)
    try {
        if ($stream.Length -lt 64 -or $reader.ReadUInt16() -ne 0x5a4d) { throw 'Missing DOS header.' }
        $stream.Position = 60
        $offset = [long]$reader.ReadUInt32()
        if ($offset -lt 64 -or $offset -gt $stream.Length - 24) { throw 'Invalid PE offset.' }
        $stream.Position = $offset
        if ($reader.ReadUInt32() -ne 0x4550) { throw 'Invalid PE signature.' }
        $machine = $reader.ReadUInt16()
        $sections = $reader.ReadUInt16()
        $stream.Position = $offset + 20
        $optionalSize = $reader.ReadUInt16()
        $null = $reader.ReadUInt16()
        $optional = $offset + 24
        if ($optionalSize -lt 2 -or $optional + $optionalSize -gt $stream.Length) { throw 'Invalid optional header size.' }
        $magic = $reader.ReadUInt16()
        $directoryOffset = switch ($magic) { 0x10b { 96 }; 0x20b { 112 }; default { throw 'Unsupported optional header.' } }
        if ($optionalSize -lt $directoryOffset) { throw 'Truncated optional header.' }
        $stream.Position = $optional + $directoryOffset - 4
        $directoryCount = $reader.ReadUInt32()
        $hasClr = $false
        if ($directoryCount -gt 14) {
            if ($optionalSize -lt $directoryOffset + 15 * 8) { throw 'Truncated CLR directory.' }
            $stream.Position = $optional + $directoryOffset + 14 * 8
            $rva = $reader.ReadUInt32()
            $size = $reader.ReadUInt32()
            $hasClr = $rva -ne 0 -and $size -ne 0
        }
        $architecture = switch ($machine) { 0x8664 { 'x64' }; 0x14c { 'x86-or-IL' }; 0xaa64 { 'arm64' }; default { 'other' } }
        [ordered]@{ machine=('0x{0:x4}' -f $machine); architecture=$architecture; hasClrDirectory=$hasClr; sections=$sections }
    }
    finally { $reader.Dispose(); $stream.Dispose() }
}

$identities = @(Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'executable-identities.json') | ConvertFrom-Json)
$packageEvidence = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'native-package-evidence.json') | ConvertFrom-Json
if ($identities.Count -ne 10 -or $packageEvidence.schemaVersion -ne 2 -or @($packageEvidence.packages).Count -lt 10) { throw 'Native evidence input coverage insufficient.' }
$files = [System.Collections.Generic.List[object]]::new()
$invalid = [System.Collections.Generic.List[string]]::new()
$entrypoints = [System.Collections.Generic.List[object]]::new()
$visited = 0
foreach ($entry in $identities) {
    $folder = Join-Path $root "src/Lively/$($entry.project)/$($entry.outputDirectory)"
    $folder = (Get-Item -LiteralPath $folder).FullName
    $queue = [System.Collections.Generic.Stack[string]]::new()
    $queue.Push($folder)
    while ($queue.Count -gt 0) {
        $directory = $queue.Pop()
        if ((Get-Item -LiteralPath $directory -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Redirected compilation output directory.' }
        foreach ($item in Get-ChildItem -LiteralPath $directory -Force) {
            if (++$visited -gt 100000) { throw 'Compilation inventory path budget exceeded.' }
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Redirected compilation output entry.' }
            if ($item.PSIsContainer) { $queue.Push($item.FullName); continue }
            if ($item.Extension -notin @('.exe','.dll','.scr','.ocx')) { continue }
            $relative = [IO.Path]::GetRelativePath($folder,$item.FullName).Replace('\','/')
            try { $pe = Read-PeHeader $item.FullName }
            catch { $invalid.Add("$($entry.project)/$relative"); continue }
            $record = [ordered]@{
                project=$entry.project; path=$relative; bytes=$item.Length
                sha256=(Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                machine=$pe.machine; architecture=$pe.architecture; hasClrDirectory=$pe.hasClrDirectory
            }
            $files.Add($record)
            if ($relative -ceq $entry.executable) { $entrypoints.Add($record) }
        }
    }
}
$nonX64Native = @($files | Where-Object { -not $_.hasClrDirectory -and $_.architecture -ne 'x64' })
$hashMismatches = @($packageEvidence.packages | Where-Object {
    -not $_.rawArchiveMatchesSidecar -or -not $_.computedContentMatchesRestore -or
    -not $_.metadataContentMatchesRestore -or $null -ne $_.archiveReadError
} | ForEach-Object { $_.package })
$manifest = Get-Content -Raw -LiteralPath (Join-Path $root 'eng/asset-trust-manifest.json') | ConvertFrom-Json
$checks = [ordered]@{
    outputCoverage=$entrypoints.Count -eq 10 -and $files.Count -ge 10
    peHeadersReadable=$invalid.Count -eq 0
    packageArchiveConsistency=$hashMismatches.Count -eq 0
    manifestDenied=@($manifest.approvedAssets).Count -eq 0 -and -not $manifest.runtimeAcquisitionEnabled
}
$commit = (& git -C $root rev-parse HEAD | Select-Object -First 1)
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve source commit.' }
$report = [ordered]@{
    schemaVersion=1; commit=$commit; checks=$checks
    outputFileCount=$files.Count; entrypoints=@($entrypoints.ToArray())
    nativeOrApphostCount=@($files | Where-Object { -not $_.hasClrDirectory }).Count
    nonX64NativeOrApphost=$nonX64Native
    invalidPePaths=@($invalid.ToArray()); packageArchiveMismatches=$hashMismatches
    selectedPackageCount=@($packageEvidence.packages).Count
    files=@($files.ToArray()); releaseApproved=$false
    scope='Compilation output PE headers and SHA-256 only; no assembly load, signature verification, imports/dependency closure, package-to-output byte attribution or approved installer manifest. Multiple RID directories may legitimately contain non-x64 binaries; distribution selection is a later gate.'
}
$report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $LogDirectory 'native-output-evidence.json') -Encoding utf8
$failed = @($checks.Keys | Where-Object { -not $checks[$_] })
if ($failed.Count -ne 0) { throw "Native output evidence failed: $($failed -join ', ')" }
Write-Host "Native output evidence: $($files.Count) PE files, $($entrypoints.Count) entrypoints, $($packageEvidence.packages.Count) selected package archives; $($nonX64Native.Count) non-x64 native/apphost records. No release approval."
