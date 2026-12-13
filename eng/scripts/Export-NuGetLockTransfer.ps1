# Temporary B7.5b transfer bridge. Only independently reviewed public lock bytes.
# Remove after committing the lock files; no repository write permission required.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$manifest = Get-Content -Raw -LiteralPath (Join-Path $root 'eng/nuget-lock-transfer-manifest.json') | ConvertFrom-Json
$capture = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'nuget-lock-capture.json') | ConvertFrom-Json
if (@($manifest.locks).Count -ne 18 -or $capture.lockCount -ne 18 -or $manifest.sourceCommit -cne 'daa3b3d04562bde605f734800b26e4fe6caf05a9') {
    throw 'Unexpected lock transfer inventory.'
}
# Validate the complete allowlist before emitting any bytes. No other log,
# environment value, path or file may be transferred.
$payloads = @(foreach ($expected in $manifest.locks) {
    if ($expected.path -cnotmatch '^(src/Lively/Lively(?:[.][A-Za-z0-9]+)*|tests/Lively[.]Tests[.]Contracts)/packages[.]lock[.]json$') {
        throw 'Unexpected lock transfer path.'
    }
    $captured = @($capture.locks | Where-Object { $_.path -ceq $expected.path })
    if ($captured.Count -ne 1 -or $captured[0].sha256 -cne $expected.sha256 -or $captured[0].bytes -ne $expected.bytes) {
        throw "Lock differs from verified source artifact: $($expected.path)"
    }
    $path = Join-Path (Join-Path $LogDirectory 'nuget-locks') $expected.path
    $bytes = [IO.File]::ReadAllBytes($path)
    $sha = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
    $blob = (& git -C $root hash-object --no-filters -- $path | Select-Object -First 1)
    if ($LASTEXITCODE -ne 0 -or $sha -cne $expected.sha256 -or $blob -cne $expected.gitBlobSha1 -or $bytes.Length -ne $expected.bytes) {
        throw "Lock byte verification failed: $($expected.path)"
    }
    [ordered]@{ path=$expected.path; data=[Convert]::ToBase64String($bytes) }
})
if ($payloads.Count -ne 18 -or @($payloads | ForEach-Object { $_['path'] } | Sort-Object -Unique).Count -ne 18) {
    throw 'Unexpected lock transfer payload count.'
}
foreach ($payload in $payloads) {
    $data = $payload['data']
    $total = [int][Math]::Ceiling($data.Length / 768.0)
    for ($i = 0; $i -lt $total; $i++) {
        $offset = $i * 768
        $chunk = $data.Substring($offset, [Math]::Min(768, $data.Length - $offset))
        Write-Host ("LIVELYLOCKV1|{0}|{1}|{2}|{3}" -f $payload['path'],$i,$total,$chunk)
    }
}
Write-Host 'B7.5b transfer: all 18 lock files match the original reviewed archive; repository write not performed.'
