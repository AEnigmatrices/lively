# B3 source/contract checkpoint. Does not run the desktop application or installer.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
function Read-Source([string]$Path) {
    Get-Content -Raw -LiteralPath (Join-Path $root $Path)
}
function Invoke-Git([string[]]$Arguments, [bool]$AllowNoMatches = $false) {
    $output = @(& git -c core.quotepath=false @Arguments 2>&1)
    $code = $LASTEXITCODE
    if ($code -ne 0 -and -not ($AllowNoMatches -and $code -eq 1)) {
        throw "git check failed ($code): $($output -join ' ')"
    }
    $output | ForEach-Object { [string]$_ }
}

Push-Location $root
try {
    # Exact tracked blobs of the historical wire/content schemas. No full history
    # fetch is needed. A future intentional schema change must update this gate.
    $schemaBaseline = [ordered]@{
        'schemas/livelyPropertiesSchema.json' = 'c7539d81b0d0395dbf24a326267b25077428cc48'
        'src/Lively/Lively.Grpc.Common/Proto/commands.proto' = '9bc225a4f0faf5e1385d330388466df3e8d2acdc'
        'src/Lively/Lively.Grpc.Common/Proto/display.proto' = 'd2f62917a01551f38b4792a8273070d127435ab0'
        'src/Lively/Lively.Grpc.Common/Proto/settings.proto' = 'a77de12e0c357eadcdcdd3c037251e76cd980c9e'
        'src/Lively/Lively.Grpc.Common/Proto/update.proto' = '171e396090fa356025454e75b0074136ad50227a'
        'src/Lively/Lively.Grpc.Common/Proto/wallpaper.proto' = '265b41bfc044575bd74ffc306769a57b09a6f982'
    }
    $schemaResults = foreach ($path in $schemaBaseline.Keys) {
        $actual = (Invoke-Git @('rev-parse', "HEAD:$path") | Select-Object -First 1)
        [ordered]@{ path=$path; expected=$schemaBaseline[$path]; actual=$actual; unchanged=($actual -ceq $schemaBaseline[$path]) }
    }
    $schemaPaths = @(Invoke-Git @('ls-files', '--', 'schemas', 'src/Lively/Lively.Grpc.Common/Proto/*.proto'))
    $unexpectedSchemas = @($schemaPaths | Where-Object { -not $schemaBaseline.Contains($_) })
    $identity = Read-Source 'docs/architecture/installation-identity.json' | ConvertFrom-Json
    $core = Read-Source 'src/Lively/Lively/App.xaml.cs'
    $ui = Read-Source 'src/Lively/Lively.UI.WinUI/App.xaml.cs'
    $startup = Read-Source 'src/Lively/Lively/Helpers/WindowsStartup.cs'
    $screensaver = Read-Source 'src/Lively/Lively.Utility.Screensaver/Program.cs'
    $watchdog = Read-Source 'src/Lively/Lively.Utility.Watchdog/Program.cs'
    $runner = Read-Source 'src/Lively/Lively/Services/RunnerService.cs'
    $updater = Read-Source 'src/Lively/Lively.Common.Services/GithubUpdaterService.cs'
    $rpc = Read-Source 'src/Lively/Lively/RPC/AppUpdateServer.cs'
    $client = Read-Source 'src/Lively/Lively.Grpc.Client/AppUpdaterClient.cs'
    $gallery = Read-Source 'src/Lively/Lively.Gallery.Client/GalleryClient.cs'
    $tokens = Read-Source 'src/Lively/Lively.Gallery.Client/JsonTokenStore.cs'
    $updatePage = Read-Source 'src/Lively/Lively.UI.WinUI/Views/Pages/AppUpdateView.xaml'
    $galleryPage = Read-Source 'src/Lively/Lively.UI.WinUI/Views/Pages/Gallery/GalleryView.xaml'
    $oldIdentityPaths = @(Invoke-Git @('grep', '-I', '-l', '-i', '-E', '-e',
        'LIVELY:DESKTOPWALLPAPERSYSTEM|E3E43E1B-DEC8-44BF-84A6-243DBA3F2CB1|12030rocksdanister[.]LivelyWallpaper|D80CB9E2-21E6-4D9B-8533-660C768F3C5B', '--', 'src') $true)
    $allowedHistoricalPaths = @('src/installer/Script.iss', 'src/Lively/Lively.UI.WinUI/Package.appxmanifest')
    $unexpectedOldIdentity = @($oldIdentityPaths | Where-Object { $_ -notin $allowedHistoricalPaths })
    $oldGalleryEndpoints = @(Invoke-Git @('grep', '-I', '-l', '-i', '-E', '-e',
        'api[.]livelywallpaper[.]net|signin-oidc(-github)?|oauthchooseaccount', '--', 'src') $true)
    $inventory = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'resolved-inventory.json') | ConvertFrom-Json
    $packages = @($inventory.projects | ForEach-Object { $_.targets } | ForEach-Object { $_.packages } | ForEach-Object { $_.package } | Sort-Object -Unique)
    $retiredPackages = @($packages | Where-Object { $_ -match '^(Watson|CSharp[.]OperationResult|IpMatcher|RegexMatcher|Timestamps|UrlMatcher)/' })
    $outputs = @(Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'executable-identities.json') | ConvertFrom-Json)
    $installer = Get-Content -Raw -LiteralPath (Join-Path $LogDirectory 'installer-isolation.json') | ConvertFrom-Json
    $installerChecks = @($installer.PSObject.Properties)
    $guardLogs = @('legacy-msix', 'package-type', 'appx-on-build', 'preview-tooling')
    $guardResults = foreach ($name in $guardLogs) {
        (Get-Content -Raw -LiteralPath (Join-Path $LogDirectory "store-guard-$name.txt")) -match 'Store/MSIX packaging is unsupported by this fork[.]'
    }
    $trxFiles = @(Get-ChildItem -LiteralPath (Join-Path $LogDirectory 'contract-results') -Filter '*.trx' -File)
    if ($trxFiles.Count -ne 1) { throw 'Expected exactly one contract TRX.' }
    [xml]$trx = Get-Content -Raw -LiteralPath $trxFiles[0].FullName
    $results = @($trx.SelectNodes("//*[local-name()='UnitTestResult']"))
    $notPassed = @($results | Where-Object { $_.GetAttribute('outcome') -cne 'Passed' })
    $requiredCases = @('SharedIdentityAgreesWithRecordedContract','RuntimePathsUseForkRoots',
        'GlobalWriterRejectsAnotherSessionNameAndReleasesProvisionalHandle','ReparseAncestorIsRejected',
        'CleanupTerminatesOnlyRegisteredChild','ReplayUsesRetainedHandleAfterFirstRegistrationIsDisposed',
        'FailedRegistrationStopsOnlyLaunchedChild','ManagedExecutableNamesMatchContract',
        'RpcActionsRejectWithUnimplemented','InitializationIsInertWithoutTransportOrTokenAccess',
        'DownloadDoesNotCreateOrOverwriteFiles','HistoricalTokenStoreRejectsWritesAndClears')
    $testNames = @($results | ForEach-Object { $_.GetAttribute('testName') })
    $missingCases = @($requiredCases | Where-Object { $_ -notin $testNames })
    $checks = [ordered]@{
        historicalSchemaBytes = @($schemaResults | Where-Object { -not $_.unchanged }).Count -eq 0 -and $unexpectedSchemas.Count -eq 0 -and $schemaPaths.Count -eq 6
        disabledPolicy = -not $identity.startupDefault -and -not $identity.upstreamUpdaterEnabled -and -not $identity.galleryEnabled -and -not $identity.storePackagingEnabled -and $null -eq $identity.releaseVersion
        historicalIdentityAllowlist = $unexpectedOldIdentity.Count -eq 0
        noOldGalleryEndpoints = $oldGalleryEndpoints.Count -eq 0
        sessionPipe = $core.Contains('CoreInstanceLease.TryAcquire(') -and $core.Contains('new NamedPipeServer(Constants.SingleInstance.GrpcPipeServerName,') -and $core.Contains('CurrentUserOnly = true')
        startupScope = $startup.Contains('ForkIdentity.TryGetStartupCommand(') -and $startup.Contains('DeleteValue(ForkIdentity.StartupRegistryValue') -and $startup -notmatch 'Registry[.]LocalMachine|StartupTask[.]GetAsync'
        screensaverScope = $screensaver.Contains('ForkIdentity.UserInstallationRoot') -and $screensaver.Contains('RegistryHive.CurrentUser, ForkIdentity.InstallerRegistryPath') -and $screensaver -notmatch 'RegistryHive[.]LocalMachine|ApplicationActivationManager'
        watchdogScope = $watchdog.Contains('OwnedProcessHandles.WaitForParent(parent)') -and $watchdog.Contains('owned.TerminateRemaining()') -and ($watchdog + $runner) -notmatch 'Process[.]GetProcessesByName|Process[.]GetProcessById'
        updaterComposition = $core.Contains('.AddSingleton<IAppUpdaterService, GithubUpdaterService>()') -and $core -notmatch 'appUpdater[.]Start[(]|appUpdater[.]CheckUpdate[(]' -and $updater -notmatch 'GithubUtil[.]|Timer[.]|Process[.]Start|DownloadFile'
        updaterBoundary = $rpc.Contains('StatusCode.Unimplemented') -and $rpc -notmatch 'Process[.]Start|App[.]QuitApp|IDownloadService|File[.]Exists' -and $client -notmatch 'ForkPipeChannel[.]Create|NamedPipeChannel|Task[.]Run'
        galleryComposition = $ui.Contains('.AddSingleton<GalleryClient>(_ => new GalleryClient())') -and $ui -notmatch 'Add(Singleton|Transient)<(GalleryViewModel|GallerySubscriptionViewModel|GalleryLoginViewModel|ManageAccountViewModel|RestoreWallpaperViewModel|ICacheService)[>,]'
        galleryBoundary = $gallery.Contains('public bool IsLoggedIn => false;') -and $gallery.Contains('Task.FromException') -and $gallery -notmatch 'WatsonWebserver|HttpRequestMessage|[.]CreateClient[(]|[.]SendAsync[(]|Process[.]Start|File[.]Open'
        tokenBoundary = $tokens.Contains('public TokensModel Get() => new();') -and $tokens -notmatch 'EncryptUtil|File[.]|Directory[.]|CommonPaths'
        localDisabledPages = $updatePage -notmatch 'WebView2|NavigateUri|DownloadUpdateCommand|InstallUpdateCommand' -and $galleryPage -notmatch 'NavigationView|<Frame|NavigateUri|AuthGoogleCommand|AuthGithubCommand'
        retiredDependencies = $retiredPackages.Count -eq 0
        productionOutputs = $inventory.projectCount -eq 17 -and $outputs.Count -eq 10
        installerChecks = $installerChecks.Count -ge 20 -and @($installerChecks | Where-Object { $_.Value -ne $true }).Count -eq 0
        storeRejection = $guardResults.Count -eq 4 -and @($guardResults | Where-Object { -not $_ }).Count -eq 0
        contractOutcomes = $results.Count -ge 143 -and $notPassed.Count -eq 0 -and $missingCases.Count -eq 0
    }
    $report = [ordered]@{
        schemaVersion=1; commit=(Invoke-Git @('rev-parse','HEAD') | Select-Object -First 1)
        historicalSchemaBaseline='bbffe033a85e5b4b6f65e127bd01efef72ffa703'
        checks=$checks; schemaBlobs=@($schemaResults); unexpectedSchemas=$unexpectedSchemas
        historicalIdentityPaths=$oldIdentityPaths; unexpectedOldIdentityPaths=$unexpectedOldIdentity
        oldGalleryEndpointPaths=$oldGalleryEndpoints; retiredPackageMatches=$retiredPackages
        projectCount=$inventory.projectCount; distinctPackageVersions=$packages.Count
        contractResults=$results.Count; nonPassingContractResults=$notPassed.Count; missingRequiredCases=$missingCases
        scope='Source/contract checkpoint only; no installer, desktop, actual cross-session or runtime egress acceptance.'
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $LogDirectory 'b3-isolation-checkpoint.json') -Encoding utf8
    $failed = @($checks.Keys | Where-Object { -not $checks[$_] })
    if ($failed.Count -ne 0) { throw "B3 isolation checkpoint failed: $($failed -join ', ')" }
    Write-Host "B3 isolation: $($checks.Count) checks passed; $($results.Count) individual contract outcomes passed."
}
finally { Pop-Location }
