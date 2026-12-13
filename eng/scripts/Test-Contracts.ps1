[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$project = Join-Path $root 'tests/Lively.Tests.Contracts/Lively.Tests.Contracts.csproj'
$results = Join-Path $LogDirectory 'contract-results'
New-Item -ItemType Directory -Force -Path $results | Out-Null

function Invoke-TestCommand([string[]]$Arguments, [string]$LogName) {
    & dotnet @Arguments 2>&1 | Tee-Object -FilePath (Join-Path $LogDirectory $LogName) | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($Arguments[0]) failed: $LASTEXITCODE" }
}

Push-Location $root
try {
    & (Join-Path $PSScriptRoot 'Test-ExecutableIdentity.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Test-InstallerIsolation.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Test-StorePackagingGuard.ps1') -LogDirectory $LogDirectory
    Invoke-TestCommand -Arguments @('restore', $project, '-p:NuGetAudit=true', '-p:NuGetAuditMode=all', '-p:NuGetAuditLevel=low') -LogName 'contract-restore.txt'
    Invoke-TestCommand -Arguments @('build', $project, '--no-restore', '--configuration', 'Release') -LogName 'contract-build.txt'
    $runtimeConfigPath = Join-Path $root 'tests/Lively.Tests.Contracts/bin/Release/net11.0/Lively.Tests.Contracts.runtimeconfig.json'
    $runtimeConfig = Get-Content -Raw -LiteralPath $runtimeConfigPath | ConvertFrom-Json -AsHashtable
    $runtimeOptions = $runtimeConfig['runtimeOptions']
    if ($null -eq $runtimeOptions -or $runtimeOptions['tfm'] -cne 'net11.0' -or
        $runtimeOptions.ContainsKey('includedFrameworks') -or $null -eq $runtimeOptions['framework'] -or
        $runtimeOptions['framework']['name'] -cne 'Microsoft.NETCore.App' -or
        $runtimeOptions['framework']['version'] -notmatch '^11[.]\d+[.]\d+$') {
        throw 'Contract runner is not configured for framework-dependent .NET 11.'
    }
    $runtimeConfig | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $LogDirectory 'contract-runtime.json') -Encoding utf8
    Write-Host 'Verified contract runner net11.0 runtime configuration.'
    Invoke-TestCommand -Arguments @('run', '--project', $project, '--no-build', '--no-restore', '--configuration', 'Release', '--', '--minimum-expected-tests', '247', '--report-trx', '--results-directory', $results) -LogName 'contract-test.txt'
    $reports = @(Get-ChildItem -LiteralPath $results -Filter '*.trx' -File)
    if ($reports.Count -ne 1) { throw "Expected one TRX report; found $($reports.Count)." }
    [xml]$trx = Get-Content -Raw -LiteralPath $reports[0].FullName
    $counters = $trx.SelectSingleNode("//*[local-name()='ResultSummary']/*[local-name()='Counters']")
    if ($null -eq $counters) { throw 'TRX counters missing.' }
    $total = [int]$counters.GetAttribute('total')
    $passed = [int]$counters.GetAttribute('passed')
    $failed = [int]$counters.GetAttribute('failed')
    Write-Host "Contract test evidence: total=$total passed=$passed failed=$failed"
    if ($total -lt 247 -or $passed -ne $total -or $failed -ne 0) {
        throw 'Contract suite did not execute and pass all expected tests.'
    }
    & (Join-Path $PSScriptRoot 'Test-B3Isolation.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Test-AssetAcquisition.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Collect-DependencySecurity.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Collect-NativeOutputEvidence.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Test-B4Security.ps1') -LogDirectory $LogDirectory
}
finally { Pop-Location }
