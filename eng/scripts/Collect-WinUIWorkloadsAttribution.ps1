# Focused read-only package-to-output attribution for the three WinUI Workloads DLLs.
# Direct ZIP-entry matches are not provenance, copy-selection or distribution approval.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$projectDir = Join-Path $root 'src/Lively/Lively.UI.WinUI'
$assets = Get-Content -Raw -LiteralPath (Join-Path $projectDir 'obj/project.assets.json') | ConvertFrom-Json -AsHashtable
$native = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'native-output-evidence.json') | ConvertFrom-Json
$packageEvidence = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'native-package-evidence.json') | ConvertFrom-Json
$identities = @(Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'executable-identities.json') | ConvertFrom-Json)
$identity = @($identities | Where-Object { $_.project -ceq 'Lively.UI.WinUI' })
if ($identity.Count -ne 1) { throw 'Missing WinUI output identity.' }
$output = Join-Path $projectDir $identity[0].outputDirectory
$names = @('Microsoft.Windows.Workloads.dll', 'Microsoft.Windows.Workloads.Resources.dll', 'Microsoft.Windows.Workloads.Resources_ec.dll')
$rows = @(foreach ($name in $names) {
    $matches = @($native.files | Where-Object { $_.project -ceq 'Lively.UI.WinUI' -and $_.path -ceq $name })
    if ($matches.Count -ne 1 -or $matches[0].distributionApproved -ne $false) { throw "Unexpected Workloads output record: $name" }
    $record = $matches[0]
    $path = Join-Path $output $name
    if ((Get-Item -LiteralPath $path).Length -ne $record.bytes -or
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $record.sha256) {
        throw "Workloads output changed after native inventory: $name"
    }
    $stream = [IO.File]::OpenRead($path)
    try {
        $reader = [System.Reflection.PortableExecutable.PEReader]::new($stream, [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
        try {
            $header = $reader.PEHeaders.PEHeader
            if ($null -eq $header) { throw "Missing PE optional header: $name" }
            [ordered]@{
                path=$name; bytes=$record.bytes; sha256=$record.sha256; machine=$record.machine
                architectureDisposition=$record.architectureDisposition; distributionApproved=$false
                entryPointRva=$header.AddressOfEntryPoint
                importDirectoryBytes=$header.ImportTableDirectory.Size
                exportDirectoryBytes=$header.ExportTableDirectory.Size
                resourceDirectoryBytes=$header.ResourceTableDirectory.Size
                sections=@($reader.PEHeaders.SectionHeaders | ForEach-Object { $_.Name })
                candidates=[System.Collections.Generic.List[object]]::new()
            }
        }
        finally { $reader.Dispose() }
    }
    finally { $stream.Dispose() }
})
$archivesInspected = 0
$entriesInspected = 0
$candidatesInspected = 0
foreach ($library in $assets.libraries.GetEnumerator()) {
    if ($library.Value['type'] -ne 'package') { continue }
    # Use only the restored package manifest to select archives containing a matching filename.
    $listed = @($library.Value['files'] | Where-Object { [IO.Path]::GetFileName($_) -in $names })
    if ($listed.Count -eq 0) { continue }
    $locations = @($assets.packageFolders.Keys | ForEach-Object { Join-Path $_ ([string]$library.Value['path']) } | Where-Object { Test-Path -LiteralPath $_ -PathType Container })
    if ($locations.Count -ne 1) { throw "Missing or ambiguous package cache: $($library.Key)" }
    $archives = @(Get-ChildItem -LiteralPath $locations[0] -Filter '*.nupkg' -File)
    if ($archives.Count -ne 1 -or ++$archivesInspected -gt 64) { throw "Unexpected archive count or attribution budget exceeded: $($library.Key)" }
    $archiveHash = (Get-FileHash -LiteralPath $archives[0].FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $prior = @($packageEvidence.packages | Where-Object { $_.package -ceq $library.Key })
    if ($prior.Count -gt 1) { throw "Duplicate native package evidence: $($library.Key)" }
    $integrityRecorded = $prior.Count -eq 1
    if ($integrityRecorded -and ($archiveHash -cne $prior[0].archiveSha256 -or
        -not $prior[0].rawArchiveMatchesSidecar -or -not $prior[0].computedContentMatchesRestore -or
        -not $prior[0].metadataContentMatchesRestore)) { throw "Archive integrity mismatch: $($library.Key)" }
    $archive = [IO.Compression.ZipFile]::OpenRead($archives[0].FullName)
    try {
        $entriesInspected += $archive.Entries.Count
        if ($entriesInspected -gt 100000) { throw 'Archive entry budget exceeded.' }
        foreach ($entry in $archive.Entries) {
            $leaf = [IO.Path]::GetFileName($entry.FullName)
            if ($leaf -notin $names) { continue }
            if (++$candidatesInspected -gt 256 -or $entry.Length -gt 32MB) { throw 'Attribution candidate budget exceeded.' }
            $row = @($rows | Where-Object { $_['path'] -ieq $leaf })[0]
            $entryStream = $entry.Open()
            try { $hash = (Get-FileHash -InputStream $entryStream -Algorithm SHA256).Hash.ToLowerInvariant() }
            finally { $entryStream.Dispose() }
            $targetMembership = @($assets.targets.GetEnumerator() | Where-Object { $_.Value.ContainsKey($library.Key) } | ForEach-Object { $_.Key } | Sort-Object)
            $row['candidates'].Add([ordered]@{
                package=$library.Key; entry=$entry.FullName; bytes=$entry.Length; sha256=$hash
                archiveSha256=$archiveHash; priorArchiveIntegrityRecorded=$integrityRecorded
                targetMembership=$targetMembership
                exactByteMatch=($entry.Length -eq $row['bytes'] -and $hash -ceq $row['sha256'])
            })
        }
    }
    finally { $archive.Dispose() }
}
foreach ($row in $rows) {
    $exact = @($row['candidates'] | Where-Object { $_['exactByteMatch'] })
    $row['exactMatchCount'] = $exact.Count
    $row['attribution'] = if ($exact.Count -eq 1) { 'unique-direct-archive-byte-match' } elseif ($exact.Count -gt 1) { 'multiple-direct-archive-byte-matches' } else { 'inconclusive-no-direct-archive-byte-match' }
    $row['candidates'] = @($row['candidates'].ToArray())
}
$report = [ordered]@{
    schemaVersion=1; commit=$native.commit; archivesInspected=$archivesInspected
    entriesInspected=$entriesInspected; candidatesInspected=$candidatesInspected
    files=$rows; releaseApproved=$false
    scope='Direct archive filename and byte comparison only; no nested archive search, dependency closure, signature verification, build copy selection, execution or distribution authorization.'
}
$report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $LogDirectory 'winui-workloads-attribution.json') -Encoding utf8
foreach ($row in $rows) { Write-Host "Workloads attribution: $($row['path']) : $($row['attribution']) ($($row['exactMatchCount']) exact matches); distribution denied." }
