# B7.3b: verify legacy native gRPC runtime removal without changing wire contracts.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
function Test-LegacyGrpcPackage([string]$Package) {
    return $Package -match '^(Grpc|Grpc[.]Core)/'
}
function Test-LegacyGrpcBinary([string]$Path) {
    $name = [IO.Path]::GetFileName($Path)
    return $name -ieq 'Grpc.Core.dll' -or $name -match '^(?:lib)?grpc_csharp_ext(?:[._-]|$)'
}
if (-not (Test-LegacyGrpcPackage 'Grpc/2.46.6') -or
    -not (Test-LegacyGrpcPackage 'grpc.core/9.9.9') -or
    (Test-LegacyGrpcPackage 'Grpc.Core.Api/2.71.0') -or
    (Test-LegacyGrpcPackage 'Grpc.Tools/2.76.0') -or
    (Test-LegacyGrpcPackage 'GrpcDotNetNamedPipes/3.1.0') -or
    -not (Test-LegacyGrpcBinary 'runtimes/win-x64/native/grpc_csharp_ext.x64.dll') -or
    -not (Test-LegacyGrpcBinary 'Grpc.Core.dll') -or
    (Test-LegacyGrpcBinary 'Grpc.Core.Api.dll') -or
    (Test-LegacyGrpcBinary 'grpc_csharp_plugin.exe')) {
    throw 'Managed gRPC convergence predicate self-check failed.'
}
$inventory = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'resolved-inventory.json') | ConvertFrom-Json
$native = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'native-output-evidence.json') | ConvertFrom-Json
$libraries = @(Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'modern-library-targets.json') | ConvertFrom-Json)
$contractAssets = Get-Content -Raw -LiteralPath (Join-Path $root 'tests/Lively.Tests.Contracts/obj/project.assets.json') | ConvertFrom-Json -AsHashtable
$contractOutput = Join-Path $root 'tests/Lively.Tests.Contracts/bin/Release/net11.0'
$consumers = @('Lively','Lively.UI.WinUI','Lively.Utility.Commandline','Lively.Utility.ConsoleDemo')
$expectedApi = @('Grpc.Core.Api/2.71.0','Google.Protobuf/3.33.1')
$expectedPipe = 'GrpcDotNetNamedPipes/3.1.0'
$expectedTools = 'Grpc.Tools/2.76.0'
$graphs = @(foreach ($record in $inventory.projects) {
    foreach ($target in $record.targets) {
        $packages = @($target.packages | ForEach-Object { $_.package })
        [ordered]@{
            project=$record.project; target=$target.target
            packages=@($packages | Where-Object { $_ -match '^(Grpc(?:[.]|/)|GrpcDotNetNamedPipes/|Google[.]Protobuf/)' })
            forbidden=@($packages | Where-Object { Test-LegacyGrpcPackage $_ })
        }
    }
})
$testGraphs = @(foreach ($target in $contractAssets.targets.GetEnumerator()) {
    $packages = @($target.Value.GetEnumerator() | Where-Object { $_.Value['type'] -eq 'package' } | ForEach-Object { $_.Key })
    [ordered]@{
        target=$target.Key
        packages=@($packages | Where-Object { $_ -match '^(Grpc(?:[.]|/)|GrpcDotNetNamedPipes/|Google[.]Protobuf/)' })
        forbidden=@($packages | Where-Object { Test-LegacyGrpcPackage $_ })
    }
})
$badPackages = @(@($graphs + $testGraphs) | ForEach-Object { $_['forbidden'] })
$badVersions = @(@($graphs + $testGraphs) | ForEach-Object { $_['packages'] } | Where-Object {
    $_ -notin ($expectedApi + @($expectedPipe,$expectedTools))
} | Sort-Object -Unique)
$missing = [System.Collections.Generic.List[string]]::new()
foreach ($name in ($consumers + @('Lively.Grpc.Client','Lively.Grpc.Common'))) {
    $matching = @($graphs | Where-Object { $_['project'] -ceq $name })
    if ($matching.Count -eq 0) { $missing.Add($name); continue }
    $required = if ($name -ceq 'Lively.Grpc.Common') { $expectedApi + @($expectedTools) } else { $expectedApi + @($expectedPipe) }
    foreach ($graph in $matching) {
        foreach ($package in $required) {
            if ($package -cnotin $graph['packages']) { $missing.Add("$name/$($graph['target']): $package") }
        }
    }
}
foreach ($graph in $testGraphs) {
    foreach ($package in $expectedApi) {
        if ($package -cnotin $graph['packages']) { $missing.Add("contracts/$($graph['target']): $package") }
    }
}
$forbiddenOutput = @($native.files | Where-Object { Test-LegacyGrpcBinary $_.path } | ForEach-Object { "$($_.project)/$($_.path)" })
# The native evidence covers ten executable roots. Inspect the remaining seven
# compiled library roots and test output as well; do not scan NuGet tools/cache.
$extraRoots = @($libraries | ForEach-Object { Split-Path -Parent (Join-Path $root $_.path) }) + @($contractOutput)
$extraForbidden = @(foreach ($folder in $extraRoots) {
    if (-not (Test-Path -LiteralPath $folder -PathType Container)) { throw "Missing gRPC evidence output root: $folder" }
    Get-ChildItem -LiteralPath $folder -Recurse -File | Where-Object { Test-LegacyGrpcBinary $_.Name } | ForEach-Object {
        [IO.Path]::GetRelativePath($root,$_.FullName).Replace('\','/')
    }
})
$managedOutputs = @(foreach ($name in $consumers) {
    foreach ($file in @('Grpc.Core.Api.dll','Google.Protobuf.dll','GrpcDotNetNamedPipes.dll')) {
        $match = @($native.files | Where-Object { $_.project -ceq $name -and $_.path -ceq $file })
        if ($match.Count -ne 1 -or -not $match[0].hasClrDirectory -or $match[0].distributionApproved -ne $false) {
            $missing.Add("$name/$file")
        } else {
            [ordered]@{ project=$name; path=$file; sha256=$match[0].sha256; bytes=$match[0].bytes }
        }
    }
})
$commit = (& git -C $root rev-parse HEAD | Select-Object -First 1)
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve current commit.' }
$checks = [ordered]@{
    coverage=($inventory.projectCount -eq 17 -and $libraries.Count -eq 7 -and @($native.entrypoints).Count -eq 10 -and $testGraphs.Count -ge 1)
    legacyPackagesAbsent=($badPackages.Count -eq 0)
    managedVersionsRetained=($badVersions.Count -eq 0 -and $missing.Count -eq 0 -and $managedOutputs.Count -eq 12)
    legacyOutputsAbsent=($forbiddenOutput.Count -eq 0 -and $extraForbidden.Count -eq 0)
}
[ordered]@{
    schemaVersion=1; commit=$commit; checks=$checks
    productionGraphs=$graphs; contractGraphs=$testGraphs
    forbiddenPackages=$badPackages; unexpectedVersions=$badVersions; missingRequired=@($missing.ToArray())
    forbiddenExecutableOutputs=$forbiddenOutput; forbiddenLibraryOrTestOutputs=$extraForbidden
    managedExecutableOutputs=$managedOutputs; additionalOutputRootCount=$extraRoots.Count
    actualPipeCommunicationVerified=$false; releaseApproved=$false
    scope='Restore graphs and compilation output filenames/managed PE evidence; not runtime communication or distribution approval. Grpc.Tools build-time code generator remains.'
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $LogDirectory 'managed-grpc-convergence.json') -Encoding utf8
$failed = @($checks.Keys | Where-Object { -not $checks[$_] })
if ($failed.Count -ne 0) { throw "Managed gRPC convergence failed: $($failed -join ', ')" }
Write-Host 'Verified legacy gRPC package and runtime binary absence; retained managed API, Protobuf, named-pipe transport and private build-time generator. Runtime communication unverified.'
