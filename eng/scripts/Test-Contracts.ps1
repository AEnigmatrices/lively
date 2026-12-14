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
    # B5.3: record package and resource outputs before identity/contract assertions.
    $uiInventory = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'resolved-inventory.json') | ConvertFrom-Json
    $uiRecords = @($uiInventory.projects | Where-Object { $_.project -ceq 'Lively.UI.WinUI' })
    if ($uiRecords.Count -ne 1) { throw 'Missing or duplicate WinUI inventory.' }
    $ui = $uiRecords[0]
    $sdkGraphs = @(foreach ($target in $ui.targets) {
        $sdkPackages = @($target.packages | ForEach-Object { $_.package } | Where-Object { $_ -match '^Microsoft[.]WindowsAppSDK(?:[.]|/)' } | Sort-Object)
        [ordered]@{ target=$target.target; packages=$sdkPackages }
    })
    $uiOutput = Join-Path $root 'src/Lively/Lively.UI.WinUI/bin/x64/Release/net11.0-windows10.0.22621.0'
    if (-not (Test-Path -LiteralPath $uiOutput -PathType Container)) { throw 'WinUI compilation output missing.' }
    $priFiles = @(Get-ChildItem -LiteralPath $uiOutput -Filter '*.pri' -File -Recurse | Sort-Object FullName | ForEach-Object {
        [ordered]@{ path=[IO.Path]::GetRelativePath($uiOutput, $_.FullName).Replace('\','/'); bytes=$_.Length; sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
    })
    $priWarnings = @(Get-Content -LiteralPath (Join-Path $LogDirectory 'build.txt') | Where-Object { $_ -match 'PRI263' })
    $sdkReport = [ordered]@{
        candidate='2.7.2'; targetFramework=$ui.properties.TargetFramework
        selfContained=$ui.properties.SelfContained; windowsAppSDKSelfContained=$ui.properties.WindowsAppSDKSelfContained
        graphs=$sdkGraphs; priFiles=$priFiles; pri263Count=$priWarnings.Count; pri263Warnings=$priWarnings
        runtimeResourceLoadingVerified=$false; releaseApproved=$false
    }
    $sdkReport | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $LogDirectory 'winui-sdk-resource-evidence.json') -Encoding utf8
    if ($sdkGraphs.Count -ne 4) { throw 'Expected four WinUI restore target graphs.' }
    foreach ($graph in $sdkGraphs) {
        $expectedSdk = @('Microsoft.WindowsAppSDK/2.7.2','Microsoft.WindowsAppSDK.AI/2.7.2',
            'Microsoft.WindowsAppSDK.Base/2.7.2','Microsoft.WindowsAppSDK.DWrite/2.7.2',
            'Microsoft.WindowsAppSDK.Foundation/2.7.2','Microsoft.WindowsAppSDK.InteractiveExperiences/2.7.2',
            'Microsoft.WindowsAppSDK.ML/2.7.2','Microsoft.WindowsAppSDK.Runtime/2.7.2',
            'Microsoft.WindowsAppSDK.Search/2.7.2','Microsoft.WindowsAppSDK.Widgets/2.7.2',
            'Microsoft.WindowsAppSDK.WinUI/2.7.2')
        if ($graph.packages.Count -ne $expectedSdk.Count) { throw "Unexpected App SDK component count in $($graph.target)." }
        foreach ($required in $expectedSdk) {
            if ($required -cnotin $graph.packages) { throw "Missing required App SDK package $required in $($graph.target)." }
        }
        if (@($graph.packages | Where-Object { $_ -match '^Microsoft[.]WindowsAppSDK/1[.]' }).Count -ne 0) {
            throw "Historical Windows App SDK umbrella remains in $($graph.target)."
        }
    }
    $appPri = @($priFiles | Where-Object { $_.path -ceq ($ui.properties.AssemblyName + '.pri') })
    if ($appPri.Count -ne 1 -or $appPri[0].bytes -le 0) { throw 'Application-named PRI missing or empty.' }
    if ($priWarnings.Count -ne 0) { throw 'Missing default or neutral resources (PRI263); inspect WinUI resource evidence.' }
    Write-Host "WinUI App SDK candidate graph verified; $($priFiles.Count) PRI files; $($priWarnings.Count) PRI263 warning lines. Resource loading not verified."
    & (Join-Path $PSScriptRoot 'Test-ExecutableIdentity.ps1') -LogDirectory $LogDirectory
    # Verify all migrated libraries and require retirement of the legacy target.
    $libraryInventory = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'resolved-inventory.json') | ConvertFrom-Json
    $libraryExpectations = @(
        @{ project='Lively.Gallery.Client'; tfms=@('net11.0') },
        @{ project='Lively.ML'; tfms=@('net11.0') },
        @{ project='Lively.Common.Services'; tfms=@('net11.0') },
        @{ project='Lively.Grpc.Client'; tfms=@('net11.0') },
        @{ project='Lively.Common'; tfms=@('net11.0') },
        @{ project='Lively.Models'; tfms=@('net11.0') },
        @{ project='Lively.Grpc.Common'; tfms=@('net11.0') }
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
    if ($libraryEvidence.Count -ne 7) { throw 'Expected seven library target output records.' }
    $libraryEvidence | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $LogDirectory 'modern-library-targets.json') -Encoding utf8
    Write-Host 'Verified seven modern libraries with a single net11.0 output each.'
    # B7.3a: all maintained production targets must now be modern .NET.
    $productionTargets = @(foreach ($record in $libraryInventory.projects) {
        $properties = $record.properties
        $tfm = $properties.TargetFramework
        if (-not $record.assetsPresent -or -not [string]::IsNullOrEmpty($properties.TargetFrameworks) -or
            $tfm -cnotmatch '^net11[.]0(?:-windows(?:[0-9]+(?:[.][0-9]+)*)?)?$') {
            throw "Unexpected production target after Framework retirement: $($record.project)."
        }
        $graphs = @($record.targets | ForEach-Object { $_.target })
        if ($graphs.Count -lt 1 -or $tfm -cnotin $graphs -or
            @($graphs | Where-Object { ($_ -split '/', 2)[0] -cne $tfm }).Count -ne 0) {
            throw "Unexpected production restore graph after Framework retirement: $($record.project)."
        }
        [ordered]@{ project=$record.project; tfm=$tfm; outputType=$properties.OutputType; graphs=$graphs }
    })
    if ($productionTargets.Count -ne 17 -or
        @($productionTargets | Where-Object { $_['outputType'] -cin @('Exe','WinExe') }).Count -ne 10 -or
        @($productionTargets | Where-Object { $_['outputType'] -ceq 'Library' }).Count -ne 7 -or
        @($productionTargets | Where-Object { $_['tfm'] -cnotmatch '^net11[.]0(?:-windows(?:[0-9]+(?:[.][0-9]+)*)?)?$' }).Count -ne 0) {
        throw 'Unexpected production target convergence inventory.'
    }
    [ordered]@{
        schemaVersion=1; productionProjects=$productionTargets; frameworkTargetCount=0
        modernProjectCount=17; transitionalNetStandardCount=0; releaseApproved=$false
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $LogDirectory 'shared-target-convergence.json') -Encoding utf8
    Write-Host 'Verified all 17 production projects and restore graphs use .NET 11; no transitional targets remain.'
    & (Join-Path $PSScriptRoot 'Test-InstallerIsolation.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Test-StorePackagingGuard.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Test-NuGetLockInputs.ps1')
    Invoke-TestCommand -Arguments @('restore', $project, '-p:RestorePackagesWithLockFile=true', '-p:RestoreLockedMode=true', '-p:NuGetAudit=true', '-p:NuGetAuditMode=all', '-p:NuGetAuditLevel=low') -LogName 'contract-restore.txt'
    & (Join-Path $PSScriptRoot 'Collect-DependencySecurity.ps1') -LogDirectory $LogDirectory -RequireCleanAdvisoryEvidence
    & (Join-Path $PSScriptRoot 'Test-CentralPackageConvergence.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Collect-NuGetLocks.ps1') -LogDirectory $LogDirectory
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
    Invoke-TestCommand -Arguments @('run', '--project', $project, '--no-build', '--no-restore', '--configuration', 'Release', '--', '--minimum-expected-tests', '421', '--report-trx', '--results-directory', $results) -LogName 'contract-test.txt'
    $reports = @(Get-ChildItem -LiteralPath $results -Filter '*.trx' -File)
    if ($reports.Count -ne 1) { throw "Expected one TRX report; found $($reports.Count)." }
    [xml]$trx = Get-Content -Raw -LiteralPath $reports[0].FullName
    $counters = $trx.SelectSingleNode("//*[local-name()='ResultSummary']/*[local-name()='Counters']")
    if ($null -eq $counters) { throw 'TRX counters missing.' }
    $total = [int]$counters.GetAttribute('total')
    $passed = [int]$counters.GetAttribute('passed')
    $failed = [int]$counters.GetAttribute('failed')
    Write-Host "Contract test evidence: total=$total passed=$passed failed=$failed"
    if ($total -lt 421 -or $passed -ne $total -or $failed -ne 0) {
        throw 'Contract suite did not execute and pass all expected tests.'
    }
    & (Join-Path $PSScriptRoot 'Test-B3Isolation.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Test-AssetAcquisition.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Collect-NativeOutputEvidence.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Test-ManagedGrpcConvergence.ps1') -LogDirectory $LogDirectory
    $utilityNative = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'native-output-evidence.json') | ConvertFrom-Json
    foreach ($utility in @(
        @{ project='Lively.Utility.Watchdog'; assembly='AEnigmatrices.Lively.Watchdog' },
        @{ project='Lively.Utility.Screensaver'; assembly='AEnigmatrices.Lively.Screensaver' }
    )) {
        $utilityFiles = @($utilityNative.files | Where-Object { $_.project -ceq $utility.project })
        $expectedUtilityFiles = @("$($utility.assembly).exe", "$($utility.assembly).dll")
        if ($utilityFiles.Count -ne 2 -or
            @($expectedUtilityFiles | Where-Object { $_ -cnotin $utilityFiles.path }).Count -ne 0 -or
            @($utilityFiles | Where-Object { $_.machine -cne '0x8664' -or $_.distributionApproved -ne $false -or $_.architectureDisposition -cne 'x64-header-review-required' }).Count -ne 0) {
            throw "Unexpected utility native output architecture or payload: $($utility.project)."
        }
        Write-Host "Verified $($utility.project) x64 apphost and managed assembly; distribution denied."
    }
    $wmfFiles = @($utilityNative.files | Where-Object { $_.project -ceq 'Lively.Player.Wmf' })
    foreach ($required in @('AEnigmatrices.Lively.Player.Wmf.exe','AEnigmatrices.Lively.Player.Wmf.dll')) {
        $entry = @($wmfFiles | Where-Object { $_.path -ceq $required })
        if ($entry.Count -ne 1 -or $entry[0].machine -cne '0x8664' -or $entry[0].architectureDisposition -cne 'x64-header-review-required' -or $entry[0].distributionApproved -ne $false) {
            throw "Unexpected WMF executable or managed assembly architecture: $required."
        }
    }
    $wmfRootBlocked = @($wmfFiles | Where-Object { $_.path -notmatch '/' -and $_.architectureDisposition -match '^(block-|exclude-)' })
    $wmfProjection = @($wmfFiles | Where-Object { [IO.Path]::GetFileName($_.path) -in @('Microsoft.Windows.SDK.NET.dll','WinRT.Runtime.dll') })
    if ($wmfRootBlocked.Count -ne 0 -or $wmfProjection.Count -ne 0) { throw 'Unexpected WMF root architecture or implicit Windows SDK projection.' }
    Write-Host 'Verified WMF x64 apphost and managed assembly, no root blocked architecture or implicit WinRT projections; distribution denied.'
    $webViewFiles = @($utilityNative.files | Where-Object { $_.project -ceq 'Lively.Player.WebView2' })
    foreach ($required in @('AEnigmatrices.Lively.Player.WebView2.exe','AEnigmatrices.Lively.Player.WebView2.dll')) {
        $entry = @($webViewFiles | Where-Object { $_.path -ceq $required })
        if ($entry.Count -ne 1 -or $entry[0].machine -cne '0x8664' -or $entry[0].architectureDisposition -cne 'x64-header-review-required' -or $entry[0].distributionApproved -ne $false) {
            throw "Unexpected WebView2 executable or managed assembly architecture: $required."
        }
    }
    $webViewRootBlocked = @($webViewFiles | Where-Object { $_.path -notmatch '/' -and $_.architectureDisposition -match '^(block-|exclude-)' })
    $webViewProjection = @($webViewFiles | Where-Object { [IO.Path]::GetFileName($_.path) -in @('Microsoft.Windows.SDK.NET.dll','WinRT.Runtime.dll') })
    $loaders = @($webViewFiles | Where-Object { [IO.Path]::GetFileName($_.path) -ceq 'WebView2Loader.dll' -and $_.architectureDisposition -eq 'x64-header-review-required' -and $_.machine -eq '0x8664' -and -not $_.hasClrDirectory })
    if ($webViewRootBlocked.Count -ne 0 -or $webViewProjection.Count -ne 0 -or $loaders.Count -lt 1) {
        throw 'Unexpected WebView2 root architecture, missing x64 native loader or implicit Windows SDK projection.'
    }
    $modernServices = @($libraryEvidence | Where-Object { $_['project'] -ceq 'Lively.Common.Services' -and $_['tfm'] -ceq 'net11.0' })
    $copiedServices = @($webViewFiles | Where-Object { $_.path -ceq 'Lively.Common.Services.dll' })
    if ($modernServices.Count -ne 1 -or $copiedServices.Count -ne 1 -or $modernServices[0]['sha256'] -cne $copiedServices[0].sha256) {
        throw 'WebView2 Common.Services DLL does not match the compiled modern target.'
    }
    $webViewInventory = @($libraryInventory.projects | Where-Object { $_.project -ceq 'Lively.Player.WebView2' })
    if ($webViewInventory.Count -ne 1 -or @($webViewInventory[0].targets).Count -lt 1) { throw 'Missing WebView2 restore graphs.' }
    foreach ($graph in $webViewInventory[0].targets) {
        $browserSdk = @($graph.packages | ForEach-Object { $_.package } | Where-Object { $_ -match '^Microsoft[.]Web[.]WebView2/' })
        if ($browserSdk.Count -ne 1 -or $browserSdk[0] -cne 'Microsoft.Web.WebView2/1.0.3595.46') {
            throw "Unexpected WebView2 SDK resolution in $($graph.target)."
        }
    }
    # B7.4b1: resolve the WindowsBase conflict by removing the unused WPF wrapper,
    # not by suppressing the build diagnostic or changing the browser SDK.
    $assemblyConflicts = @(Get-Content -LiteralPath (Join-Path $LogDirectory 'build.txt') | Where-Object { $_ -match '\bMSB3277:' })
    $unusedWebViewWpf = @($webViewFiles | Where-Object { [IO.Path]::GetFileName($_.path) -ieq 'Microsoft.Web.WebView2.Wpf.dll' })
    $requiredWrappers = @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll')
    $retainedWrappers = @($webViewFiles | Where-Object { $_.path -cin $requiredWrappers -and $_.hasClrDirectory -and -not $_.distributionApproved })
    $wrapperChecks = [ordered]@{
        assemblyConflictsAbsent=($assemblyConflicts.Count -eq 0)
        unusedWpfWrapperAbsent=($unusedWebViewWpf.Count -eq 0)
        requiredWrappersPresent=($retainedWrappers.Count -eq 2 -and @($requiredWrappers | Where-Object { $_ -cnotin $retainedWrappers.path }).Count -eq 0)
    }
    [ordered]@{
        checks=$wrapperChecks; sdk='1.0.3595.46'; msb3277Count=$assemblyConflicts.Count
        msb3277Warnings=$assemblyConflicts; unusedWpfWrapper=$unusedWebViewWpf; retainedWrappers=$retainedWrappers
        x64Loaders=$loaders; actualRenderingVerified=$false; releaseApproved=$false
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $LogDirectory 'webview2-wrapper-convergence.json') -Encoding utf8
    if (@($wrapperChecks.Values | Where-Object { -not $_ }).Count -ne 0) { throw 'WebView2 wrapper or assembly conflict gate failed.' }
    Write-Host 'Verified unused WebView2 WPF wrapper absent and zero MSB3277 warning lines.'
    Write-Host 'Verified WebView2 x64 apphost/assembly/loader, modern Common.Services byte match, unchanged browser SDK and no implicit WinRT projections; distribution denied.'
    $vlcFiles = @($utilityNative.files | Where-Object { $_.project -ceq 'Lively.Player.Vlc' })
    foreach ($required in @('AEnigmatrices.Lively.Player.Vlc.exe','AEnigmatrices.Lively.Player.Vlc.dll','libvlc/win-x64/libvlc.dll','libvlc/win-x64/libvlccore.dll')) {
        $entry = @($vlcFiles | Where-Object { $_.path -ceq $required })
        if ($entry.Count -ne 1 -or $entry[0].machine -cne '0x8664' -or $entry[0].architectureDisposition -cne 'x64-header-review-required' -or $entry[0].distributionApproved -ne $false) {
            throw "Unexpected VLC executable or native engine architecture: $required."
        }
        if ($required -like 'libvlc/*' -and $entry[0].hasClrDirectory) { throw "Expected native VLC engine: $required." }
    }
    $vlcBlocked = @($vlcFiles | Where-Object { $_.architectureDisposition -match '^block-' -or $_.distributionApproved -ne $false })
    $vlcProjection = @($vlcFiles | Where-Object { [IO.Path]::GetFileName($_.path) -in @('Microsoft.Windows.SDK.NET.dll','WinRT.Runtime.dll') })
    $vlcPlugins = @($vlcFiles | Where-Object { $_.path -like 'libvlc/win-x64/plugins/*' })
    if ($vlcBlocked.Count -ne 0 -or $vlcProjection.Count -ne 0 -or $vlcPlugins.Count -eq 0 -or
        @($vlcPlugins | Where-Object { $_.machine -cne '0x8664' -or $_.hasClrDirectory -or $_.architectureDisposition -cne 'x64-header-review-required' }).Count -ne 0) {
        throw 'Unexpected VLC native payload or implicit Windows SDK projection.'
    }
    $vlcInventory = @($libraryInventory.projects | Where-Object { $_.project -ceq 'Lively.Player.Vlc' })
    if ($vlcInventory.Count -ne 1) { throw 'Missing VLC project inventory.' }
    $vlcProperties = $vlcInventory[0].properties
    if ($vlcProperties.TargetFramework -cne 'net11.0-windows' -or $vlcProperties.Platform -cne 'x64' -or
        $vlcProperties.PlatformTarget -cne 'x64' -or $vlcProperties.RuntimeIdentifier -cne 'win-x64' -or
        $vlcProperties.Prefer32Bit -cne 'false' -or $vlcProperties.SelfContained -cne 'false' -or
        @($vlcInventory[0].targets).Count -ne 2) { throw 'Unexpected evaluated VLC architecture or target.' }
    $expectedVlcPackages = @('LibVLCSharp/3.9.4','LibVLCSharp.WinForms/3.9.4','VideoLAN.LibVLC.Windows/3.0.21')
    foreach ($graph in $vlcInventory[0].targets) {
        $vlcPackages = @($graph.packages | ForEach-Object { $_.package } | Where-Object { $_ -match '^(LibVLCSharp(?:[.]|/)|VideoLAN[.]LibVLC[.])' })
        if ($vlcPackages.Count -ne $expectedVlcPackages.Count -or @($expectedVlcPackages | Where-Object { $_ -cnotin $vlcPackages }).Count -ne 0) {
            throw "Unexpected VLC SDK/native package resolution in $($graph.target)."
        }
    }
    Write-Host "Verified VLC x64 apphost/assembly/native engine and $($vlcPlugins.Count) x64 plugins; alternate runtime files remain excluded; distribution denied."
    $cefFiles = @($utilityNative.files | Where-Object { $_.project -ceq 'Lively.Player.CefSharp' })
    $cefOutput = Join-Path $root 'src/Lively/Lively.Player.CefSharp/bin/x64/Release/net11.0-windows'
    $subprocessConfig = Join-Path $cefOutput 'CefSharp.BrowserSubprocess.runtimeconfig.json'
    if (-not (Test-Path -LiteralPath $subprocessConfig -PathType Leaf)) { throw 'Missing CefSharp browser subprocess runtime configuration.' }
    $subprocessRuntime = Get-Content -Raw -LiteralPath $subprocessConfig | ConvertFrom-Json -AsHashtable
    $subprocessRuntime | ConvertTo-Json -Depth 15 | Set-Content -LiteralPath (Join-Path $LogDirectory 'runtime-cef-subprocess.json') -Encoding utf8
    foreach ($required in @('AEnigmatrices.Lively.Player.CefSharp.exe','AEnigmatrices.Lively.Player.CefSharp.dll',
        'libcef.dll','chrome_elf.dll','CefSharp.BrowserSubprocess.exe','Ijwhost.dll')) {
        $entry = @($cefFiles | Where-Object { $_.path -ceq $required })
        if ($entry.Count -ne 1 -or $entry[0].machine -cne '0x8664' -or $entry[0].architectureDisposition -cne 'x64-header-review-required' -or $entry[0].distributionApproved -ne $false) {
            throw "Unexpected CefSharp executable or native engine architecture: $required."
        }
        if ($required -in @('libcef.dll','chrome_elf.dll','CefSharp.BrowserSubprocess.exe','Ijwhost.dll') -and $entry[0].hasClrDirectory) {
            throw "Expected native CefSharp binary or apphost: $required."
        }
    }
    foreach ($required in @('CefSharp.BrowserSubprocess.dll','CefSharp.BrowserSubprocess.Core.dll','CefSharp.Core.dll',
        'CefSharp.dll','CefSharp.WinForms.dll','CefSharp.Core.Runtime.dll','CefSharp.BrowserSubprocess.runtimeconfig.json')) {
        $file = Join-Path $cefOutput $required
        if (-not (Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -le 0) {
            throw "Missing modern CefSharp output: $required."
        }
    }
    # The vendor omits a standalone subprocess deps.json. Verify the actual
    # restored archive instead of manufacturing a dependency manifest.
    $cefAssets = Get-Content -Raw -LiteralPath (Join-Path $root 'src/Lively/Lively.Player.CefSharp/obj/project.assets.json') | ConvertFrom-Json -AsHashtable
    $cefPackageKey = 'CefSharp.Common.NETCore/158.0.70'
    $cefLibrary = $cefAssets.libraries[$cefPackageKey]
    if ($null -eq $cefLibrary -or $cefLibrary['type'] -cne 'package') { throw 'Missing restored modern CefSharp package.' }
    $cefLocations = @($cefAssets.packageFolders.Keys | ForEach-Object { Join-Path $_ ([string]$cefLibrary['path']) } | Where-Object { Test-Path -LiteralPath $_ -PathType Container })
    if ($cefLocations.Count -ne 1) { throw 'Missing or ambiguous CefSharp package cache.' }
    $cefArchives = @(Get-ChildItem -LiteralPath $cefLocations[0] -Filter '*.nupkg' -File)
    $cefPackageEvidence = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'native-package-evidence.json') | ConvertFrom-Json
    $cefPrior = @($cefPackageEvidence.packages | Where-Object { $_.package -ceq $cefPackageKey })
    if ($cefArchives.Count -ne 1 -or $cefPrior.Count -ne 1) { throw 'Missing or ambiguous CefSharp archive evidence.' }
    $cefArchiveHash = (Get-FileHash -LiteralPath $cefArchives[0].FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($cefArchiveHash -cne $cefPrior[0].archiveSha256 -or -not $cefPrior[0].rawArchiveMatchesSidecar -or
        -not $cefPrior[0].computedContentMatchesRestore -or -not $cefPrior[0].metadataContentMatchesRestore) {
        throw 'CefSharp archive integrity mismatch.'
    }
    $cefArchive = [IO.Compression.ZipFile]::OpenRead($cefArchives[0].FullName)
    try {
        if ($cefArchive.Entries.Count -gt 10000) { throw 'CefSharp archive entry budget exceeded.' }
        $subDepsEntries = @($cefArchive.Entries | Where-Object { [IO.Path]::GetFileName($_.FullName) -ieq 'CefSharp.BrowserSubprocess.deps.json' })
        $subConfigs = @($cefArchive.Entries | Where-Object { $_.FullName -ieq 'runtimes/win-x64/native/CefSharp.BrowserSubprocess.runtimeconfig.json' })
        if ($subConfigs.Count -ne 1 -or $subConfigs[0].Length -gt 64KB) { throw 'Unexpected x64 subprocess runtimeconfig archive layout.' }
        $subStream = $subConfigs[0].Open()
        try { $subArchiveHash = (Get-FileHash -InputStream $subStream -Algorithm SHA256).Hash.ToLowerInvariant() }
        finally { $subStream.Dispose() }
        $subConfigEntry = $subConfigs[0].FullName
        $vendorReader = [IO.StreamReader]::new($subConfigs[0].Open())
        try { $vendorRuntime = $vendorReader.ReadToEnd() | ConvertFrom-Json -AsHashtable }
        finally { $vendorReader.Dispose() }
    }
    finally { $cefArchive.Dispose() }
    $subOutputHash = (Get-FileHash -LiteralPath $subprocessConfig -Algorithm SHA256).Hash.ToLowerInvariant()
    $subDepsPresent = Test-Path -LiteralPath (Join-Path $cefOutput 'CefSharp.BrowserSubprocess.deps.json')
    $mainDeps = Join-Path $cefOutput 'AEnigmatrices.Lively.Player.CefSharp.deps.json'
    $mainDepsHash = (Get-FileHash -LiteralPath $mainDeps -Algorithm SHA256).Hash.ToLowerInvariant()
    $policyPath = Join-Path $root 'src/Lively/Lively.Player.CefSharp/BrowserSubprocess.runtimepolicy.json'
    $policyHash = (Get-FileHash -LiteralPath $policyPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $vendorOptions = $vendorRuntime['runtimeOptions']
    $actualOptions = $subprocessRuntime['runtimeOptions']
    # Require the reviewed original vendor shape and exactly two semantic changes.
    $validVendor = $vendorRuntime.Count -eq 1 -and $vendorOptions.Count -eq 4 -and
        $vendorOptions['tfm'] -ceq 'net6.0' -and $vendorOptions['rollForward'] -ceq 'Major' -and
        $vendorOptions['framework'].Count -eq 2 -and $vendorOptions['framework']['name'] -ceq 'Microsoft.NETCore.App' -and
        $vendorOptions['framework']['version'] -ceq '6.0.0' -and $vendorOptions['configProperties'].Count -eq 1 -and
        $vendorOptions['configProperties']['System.Reflection.Metadata.MetadataUpdater.IsSupported'] -is [bool] -and
        -not $vendorOptions['configProperties']['System.Reflection.Metadata.MetadataUpdater.IsSupported']
    $validPolicy = $subprocessRuntime.Count -eq 1 -and $actualOptions.Count -eq 4 -and
        $actualOptions['tfm'] -ceq $vendorOptions['tfm'] -and $actualOptions['rollForward'] -ceq 'LatestPatch' -and
        $actualOptions['framework'].Count -eq 2 -and $actualOptions['framework']['name'] -ceq $vendorOptions['framework']['name'] -and
        $actualOptions['framework']['version'] -ceq '11.0.0' -and $actualOptions['configProperties'].Count -eq 1 -and
        $actualOptions['configProperties']['System.Reflection.Metadata.MetadataUpdater.IsSupported'] -is [bool] -and
        -not $actualOptions['configProperties']['System.Reflection.Metadata.MetadataUpdater.IsSupported']
    $subReport = [ordered]@{
        package=$cefPackageKey; archiveSha256=$cefArchiveHash
        standaloneDepsArchiveEntryCount=$subDepsEntries.Count; standaloneDepsOutputPresent=$subDepsPresent
        configArchiveEntry=$subConfigEntry; configArchiveSha256=$subArchiveHash; configOutputSha256=$subOutputHash
        configMatchesVendor=($subArchiveHash -ceq $subOutputHash); mainDepsSha256=$mainDepsHash
        policySourceSha256=$policyHash; configMatchesPolicy=($subOutputHash -ceq $policyHash)
        vendorConfigVerified=$validVendor; policySemanticsVerified=$validPolicy
        vendorRuntimeOptions=$vendorOptions; runtimeOptions=$actualOptions
        runtimeSelectionVerified=$false; releaseApproved=$false
    }
    $subReport | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $LogDirectory 'cef-subprocess-package-evidence.json') -Encoding utf8
    if ($subDepsEntries.Count -ne 0 -or $subDepsPresent -or $subArchiveHash -cne 'ec90df72c69bb4788924ac4569085efbfab3bec675ba756e7c8b9ee62fcaf4da' -or
        -not $validVendor -or -not $validPolicy -or $subOutputHash -cne $policyHash -or $subArchiveHash -ceq $subOutputHash) {
        throw 'Unexpected CefSharp subprocess package layout or runtime policy.'
    }
    Write-Host 'Verified vendor subprocess configuration, intentional absence of standalone deps manifest and fork .NET 11 LatestPatch policy; actual runtime selection remains unverified.'
    $cefBlocked = @($cefFiles | Where-Object { $_.architectureDisposition -match '^block-' -or $_.distributionApproved -ne $false })
    $cefProjection = @($cefFiles | Where-Object { [IO.Path]::GetFileName($_.path) -in @('Microsoft.Windows.SDK.NET.dll','WinRT.Runtime.dll') })
    if ($cefBlocked.Count -ne 0 -or $cefProjection.Count -ne 0) { throw 'Unexpected CefSharp blocked architecture or implicit WinRT projection.' }
    $cefServices = @($cefFiles | Where-Object { $_.path -ceq 'Lively.Common.Services.dll' })
    if ($modernServices.Count -ne 1 -or $cefServices.Count -ne 1 -or $cefServices[0].sha256 -cne $modernServices[0]['sha256']) {
        throw 'CefSharp Common.Services DLL does not match the compiled modern target.'
    }
    $cefInventory = @($libraryInventory.projects | Where-Object { $_.project -ceq 'Lively.Player.CefSharp' })
    if ($cefInventory.Count -ne 1) { throw 'Missing CefSharp project inventory.' }
    $cefProperties = $cefInventory[0].properties
    if ($cefProperties.TargetFramework -cne 'net11.0-windows' -or $cefProperties.Platform -cne 'x64' -or
        $cefProperties.PlatformTarget -cne 'x64' -or $cefProperties.RuntimeIdentifier -cne 'win-x64' -or
        $cefProperties.Prefer32Bit -cne 'false' -or $cefProperties.SelfContained -cne 'false' -or
        @($cefInventory[0].targets).Count -ne 2) { throw 'Unexpected evaluated CefSharp architecture or target.' }
    Write-Host 'Verified CefSharp modern x64 player and subprocess payload, modern Common.Services byte match; subprocess runtime configuration retained for review; distribution denied.'
    & (Join-Path $PSScriptRoot 'Collect-WinUIWorkloadsAttribution.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Test-B4Security.ps1') -LogDirectory $LogDirectory
    & (Join-Path $PSScriptRoot 'Test-NuGetLockInputs.ps1')
}
finally { Pop-Location }
