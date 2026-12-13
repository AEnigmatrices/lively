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
    # Verify all three migrated libraries and preserve the legacy consumer target.
    $libraryInventory = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'resolved-inventory.json') | ConvertFrom-Json
    $libraryExpectations = @(
        @{ project='Lively.Gallery.Client'; tfms=@('net11.0') },
        @{ project='Lively.ML'; tfms=@('net11.0') },
        @{ project='Lively.Common.Services'; tfms=@('net11.0','net472') }
    )
    $libraryEvidence = @(foreach ($expected in $libraryExpectations) {
        $matches = @($libraryInventory.projects | Where-Object { $_.project -ceq $expected.project })
        if ($matches.Count -ne 1) { throw "Missing or duplicate library inventory: $($expected.project)." }
        $record = $matches[0]
        $properties = $record.properties
        $evaluated = if ($expected.tfms.Count -eq 1) { $properties.TargetFramework } else { $properties.TargetFrameworks }
        $restored = @($record.targets | ForEach-Object { $_.target })
        if ($evaluated -cne ($expected.tfms -join ';') -or $properties.OutputType -cne 'Library' -or
            $properties.AssemblyName -cne $expected.project -or $record.configuration -cne 'Release' -or
            -not $record.assetsPresent -or $restored.Count -ne $expected.tfms.Count -or
            @($expected.tfms | Where-Object { $_ -cnotin $restored }).Count -ne 0) {
            throw "Unexpected evaluated library targets: $($expected.project)."
        }
        foreach ($tfm in $expected.tfms) {
            $relative = "src/Lively/$($expected.project)/bin/Release/$tfm/$($expected.project).dll"
            $output = Join-Path $root $relative
            if (-not (Test-Path -LiteralPath $output -PathType Leaf) -or (Get-Item -LiteralPath $output).Length -le 0) {
                throw "Missing or empty compiled library: $relative."
            }
            if ([Reflection.AssemblyName]::GetAssemblyName($output).Name -cne $expected.project) {
                throw "Compiled library identity mismatch: $relative."
            }
            [ordered]@{ project=$expected.project; tfm=$tfm; path=$relative; sha256=(Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant() }
        }
    })
    if ($libraryEvidence.Count -ne 4) { throw 'Expected four library target output records.' }
    $libraryEvidence | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $LogDirectory 'modern-library-targets.json') -Encoding utf8
    Write-Host 'Verified three modern libraries and retained Common.Services net472 output.'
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
