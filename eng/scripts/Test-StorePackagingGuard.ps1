[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$project = Join-Path $root 'src/Lively/Lively.UI.WinUI/Lively.UI.WinUI.csproj'
# Evaluate the actual project/guard target only; no build or publish.
$cases = @(
    @{ property='IsMsixRelease=true'; name='legacy-msix' },
    @{ property='WindowsPackageType=MSIX'; name='package-type' },
    @{ property='GenerateAppxPackageOnBuild=true'; name='appx-on-build' },
    @{ property='EnablePreviewMsixTooling=true'; name='preview-tooling' }
)
foreach ($case in $cases) {
    $output = @(& dotnet msbuild $project '-nologo' '-t:RejectForkStorePackaging' '-p:Configuration=Release' '-p:Platform=x64' "-p:$($case.property)" 2>&1)
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $LogDirectory "store-guard-$($case.name).txt")
    if ($exit -eq 0 -or ($output -join ' ') -notmatch 'Store/MSIX packaging is unsupported by this fork[.]') {
        throw "Store packaging guard did not explicitly reject $($case.property) (exit=$exit)"
    }
    Write-Host "Store guard rejected: $($case.property)"
}
