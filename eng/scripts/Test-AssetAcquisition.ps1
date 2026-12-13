# Static acquisition boundary and candidate manifest. No network or execution.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
function Read-Source([string]$Path) { Get-Content -Raw -LiteralPath (Join-Path $root $Path) }
Push-Location $root
try {
    $manifest = Read-Source 'eng/asset-trust-manifest.json' | ConvertFrom-Json
    $ids = @($manifest.candidates | ForEach-Object { $_.id })
    $requiredIds = @('midas-model','depth-template','wallpaper-bundle','theme-bundle','mpv','webview2-runtime','cefsharp','libvlc','windows-desktop-runtime','vc-runtime','netcorecheck','windows-app-runtime')
    $requiredFields = @('id','version','architecture','sourceUri','expectedLength','sha256','license','provenanceEvidence','reviewedRevision')
    $files = @(& git -c core.quotepath=false ls-files -- src eng .github/workflows)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot enumerate tracked acquisition paths.' }
    $sourceFiles = @($files | Where-Object { $_ -match '^src/' -and $_ -match '\.(cs|xaml|js|html|csproj|props|targets|iss|ps1|cmd|bat)$' })
    $patterns = [ordered]@{
        httpTransport = '\b(HttpClient|HttpClientHandler|HttpWebRequest|WebClient|HttpRequestMessage|WebRequest)\b|\.(GetAsync|SendAsync|GetStringAsync|GetStreamAsync|DownloadFileAsync)\s*\('
        releaseLookup = '\b(GitHubClient|GetLatestRelease|GetAssetUrl|BrowserDownloadUrl)\b|Repository\.Release'
        assetAcquisition = '\b(VerifiedAssetDownloader|IDownloadService|DownloadFile|ExtractAssetBundle|ZipExtractFile)\b'
        networkNavigation = '\b(NavigateUri|NavigateToString|Navigate|OpenUrl|LaunchUriAsync|fetch|XMLHttpRequest|WebSocket)\b|https?://'
        buildAcquisition = 'Invoke-WebRequest|Invoke-RestMethod|curl(\.exe)?\s|wget\s|DownloadFile\s*\(|DownloadFileAsync\s*\(|<Exec\b|#include'
    }
    $references = [System.Collections.Generic.List[object]]::new()
    $unexpected = [System.Collections.Generic.List[object]]::new()
    foreach ($path in $sourceFiles) {
        $lines = @(Get-Content -LiteralPath (Join-Path $root $path))
        for ($i = 0; $i -lt $lines.Count; $i++) {
            $line = $lines[$i]
            foreach ($category in $patterns.Keys) {
                if ($line -match $patterns[$category]) {
                    $references.Add([ordered]@{ category=$category; path=$path; line=$i+1 })
                }
            }
            # Positive targeted callsite gate, not a proof of network reachability.
            if ($path -match '\.cs$' -and $line -match '\b(GithubUtil\s*\.\s*(GetLatestRelease|GetAssetUrl)|ZipExtract\s*\.\s*ExtractAssetBundle|VerifiedAssetDownloader\s*\.\s*Download(?:Core)?Async)\s*\(') {
                $unexpected.Add([ordered]@{ path=$path; line=$i+1 })
            }
        }
    }
    $ui = Read-Source 'src/Lively/Lively.UI.WinUI/App.xaml.cs'
    $dialog = Read-Source 'src/Lively/Lively.UI.WinUI/Services/DialogService.cs'
    $depth = Read-Source 'src/Lively/Lively.UI.Shared/ViewModels/DepthEstimateWallpaperViewModel.cs'
    $categoryVm = Read-Source 'src/Lively/Lively.UI.Shared/ViewModels/AddWallpaperCreateViewModel.cs'
    $download = Read-Source 'src/Lively/Lively.Common.Services/HttpDownloadService.cs'
    $release = Read-Source 'src/Lively/Lively.Common/Helpers/GithubUtil.cs'
    $bundle = Read-Source 'src/Lively/Lively.Common/Helpers/Archive/ZipExtract.cs'
    $initializer = Read-Source 'src/Lively/Lively/AppInitializer.cs'
    $verified = Read-Source 'src/Lively/Lively.Common/Helpers/Archive/VerifiedAssetDownloader.cs'
    $webView = Read-Source 'src/Lively/Lively.UI.Shared/Helpers/WebViewUtil.cs'
    $diskCache = Read-Source 'src/Lively/Lively.UI.WinUI/Services/DiskCacheService.cs'
    $installer = Read-Source 'src/installer/Script_x64.iss'
    $legacyInstaller = Read-Source 'src/installer/Script.iss'
    # A case-insensitive substring match on LoadModel also matches
    # DownloadModel. Match complete identifiers, and exercise both sides of
    # the lexical rule so a future adjustment cannot silently bypass it.
    $modelForbidden = '\b(LoadModel|GetModelUrl|DirectoryCopy)\s*\(|\bZipExtract\b|\.DownloadFile\s*\('
    $modelPatternControls = ('private Task DownloadModel() => Task.FromException(new NotSupportedException());' -notmatch $modelForbidden) -and
        ('depthEstimate.LoadModel(path);' -match $modelForbidden) -and
        ('GetModelUrl();' -match $modelForbidden) -and
        ('ZipExtract.ZipExtractFile(path, root, false);' -match $modelForbidden) -and
        ('downloader.DownloadFile(uri, path);' -match $modelForbidden) -and
        ('FileUtil.DirectoryCopy(source, target, true);' -match $modelForbidden)
    $checks = [ordered]@{
        manifestDenied = $manifest.schemaVersion -eq 1 -and $manifest.status -ceq 'deny-all-until-reviewed' -and $manifest.runtimeAcquisitionEnabled -eq $false -and @($manifest.approvedAssets).Count -eq 0
        candidateCoverage = $ids.Count -eq $requiredIds.Count -and @($ids | Sort-Object -Unique).Count -eq $ids.Count -and @($requiredIds | Where-Object { $_ -cnotin $ids }).Count -eq 0
        candidateNotApproved = @($manifest.candidates | Where-Object { $_.status -cnotin @('blocked','unreviewed') -or [string]::IsNullOrWhiteSpace($_.reason) }).Count -eq 0
        approvalFields = @($manifest.requiredApprovalFields).Count -eq $requiredFields.Count -and @($requiredFields | Where-Object { $_ -cnotin $manifest.requiredApprovalFields }).Count -eq 0
        modelComposition = $ui -notmatch 'Add(Singleton|Transient|Scoped)<(IDepthEstimate|MiDaS|DepthEstimateWallpaperViewModel)[>,]' -and $categoryVm -notmatch 'WallpaperCreateType\.depthmap' -and $dialog.Contains('Depth wallpaper generation is disabled until model and template assets are verified.')
        modelBoundary = $modelPatternControls -and $depth.Contains('private bool CanAcquireOrRun() => false;') -and $depth.Contains('public bool IsModelExists => false;') -and $depth.Contains('private Task Run() => Task.FromException(new NotSupportedException(ErrorText));') -and $depth.Contains('private Task DownloadModel() => Task.FromException(new NotSupportedException(ErrorText));') -and $depth -notmatch $modelForbidden
        legacyDownloader = $download.Contains('Unverified asset downloads are disabled') -and $download -notmatch '\.CreateClient\s*\(|\.GetAsync\s*\(|\.SendAsync\s*\(|File\.|Directory\.'
        releaseDiscovery = $release.Contains('Mutable release discovery is disabled') -and $release -notmatch 'new\s+GitHubClient|Repository\.Release' -and $release.Contains('StringComparison.Ordinal)')
        bundleBoundary = $bundle.Contains('Automatic bundles require a reviewed asset manifest') -and $initializer -notmatch 'ExtractAssetBundle\s*\(|ZipExtractFile\s*\('
        verifiedPrimitiveInternal = $verified.Contains('internal static class VerifiedAssetDownloader') -and $verified.Contains('AllowAutoRedirect = false') -and $verified.Contains('AutomaticDecompression = DecompressionMethods.None')
        webViewBootstrapperBoundary = $webView.Contains('Task.FromResult(false);') -and $webView -notmatch 'Process\.Start\s*\(|\.DownloadFile\s*\(|File\.|Directory\.'
        diskCacheBoundary = $diskCache.Contains('Gallery disk cache is disabled in this fork.') -and $diskCache.Contains('public void RemoveExpired() { }') -and $diskCache -notmatch '\.CreateClient\s*\(|\.GetByteArrayAsync\s*\(|File\.|Directory\.|DirectoryInfo'
        noKnownAcquisitionCallers = $unexpected.Count -eq 0
        installersBlocked = $installer -match '(?m)^#error ' -and $legacyInstaller -match '(?m)^#error '
        inventoryPositiveControls = $sourceFiles.Count -gt 100 -and @($references | Where-Object { $_.path -eq 'src/Lively/Lively.Common/Helpers/Archive/VerifiedAssetDownloader.cs' -and $_.category -eq 'httpTransport' }).Count -gt 0 -and @($references | Where-Object { $_.path -eq 'src/installer/Script_x64.iss' -and $_.category -eq 'buildAcquisition' }).Count -gt 0
    }
    $commit = (& git rev-parse HEAD | Select-Object -First 1)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve current commit.' }
    $report = [ordered]@{
        schemaVersion=1; commit=$commit; checks=$checks; approvedAssetCount=@($manifest.approvedAssets).Count
        candidates=@($manifest.candidates); scannedFileCount=$sourceFiles.Count
        categoryCounts=@($patterns.Keys | ForEach-Object { $category=$_; [ordered]@{ category=$category; count=@($references | Where-Object { $_.category -eq $category }).Count } })
        unexpectedKnownCallers=@($unexpected.ToArray()); references=@($references.ToArray())
        scope='Static lexical inventory including declarations/comments/links, not dataflow, binary analysis, actual network traffic or approval of native assets.'
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $LogDirectory 'asset-acquisition-checkpoint.json') -Encoding utf8
    $failed = @($checks.Keys | Where-Object { -not $checks[$_] })
    if ($failed.Count -ne 0) { throw "Asset acquisition checkpoint failed: $($failed -join ', ')" }
    Write-Host "Asset acquisition: $($checks.Count) checks passed; $($references.Count) lexical references; no approved assets."
}
finally { Pop-Location }
