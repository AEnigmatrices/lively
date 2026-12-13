# Capture evaluated properties and resolved NuGet package graphs without copying binaries or raw assets files.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$MSBuild,
    [Parameter(Mandatory)][string]$Solution,
    [Parameter(Mandatory)][string]$LogDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
# Use NuGet's own signed-package content hash implementation from the
# pinned SDK, not a raw ZIP hash or a hand-written signature-stripper.
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$sdkVersion = (Get-Content -Raw -LiteralPath (Join-Path $repoRoot 'global.json') | ConvertFrom-Json).sdk.version
$dotnet = (Get-Command dotnet -CommandType Application -ErrorAction Stop).Source
$sdkRoot = Join-Path (Split-Path -Parent $dotnet) "sdk/$sdkVersion"
foreach ($assemblyName in @('NuGet.Common','NuGet.Versioning','NuGet.Frameworks','NuGet.Configuration','NuGet.Packaging')) {
    $assemblyPath = (Resolve-Path -LiteralPath (Join-Path $sdkRoot "$assemblyName.dll")).Path
    $assembly = [Reflection.Assembly]::LoadFrom($assemblyPath)
    if ($assembly.Location -ne $assemblyPath) { throw "Unexpected SDK assembly location: $assemblyName" }
}
$solutionRoot = Split-Path -Parent $Solution
$solutionText = Get-Content -Raw -LiteralPath $Solution
$projectPattern = '(?m)^Project\("[^"]+"\)\s*=\s*"([^"]+)",\s*"([^"]+\.csproj)",\s*"(\{[^}]+\})"'
$results = @()
$nativePackages = [System.Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
$packageKeys = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($match in [regex]::Matches($solutionText, $projectPattern)) {
    $name = $match.Groups[1].Value
    $relativePath = $match.Groups[2].Value
    $guid = [regex]::Escape($match.Groups[3].Value)
    $mapping = [regex]::Match($solutionText, "(?m)^\s*$guid\.Release\|x64\.ActiveCfg\s*=\s*([^|\r\n]+)\|([^\r\n]+)")
    if (-not $mapping.Success) { throw "No Release x64 mapping for $name" }
    $configuration = $mapping.Groups[1].Value.Trim()
    $platform = $mapping.Groups[2].Value.Trim()
    if ($platform -eq 'Any CPU') { $platform = 'AnyCPU' }
    $project = Join-Path $solutionRoot $relativePath
    $raw = & $MSBuild $project /nologo /nr:false "/p:Configuration=$configuration" "/p:Platform=$platform" '-getProperty:TargetFramework,TargetFrameworks,TargetFrameworkVersion,Platform,PlatformTarget,Prefer32Bit,OutputType,AssemblyName,OutputPath,RuntimeIdentifier,RuntimeIdentifiers,SelfContained,WindowsAppSDKSelfContained,ManagePackageVersionsCentrally,CentralPackageTransitivePinningEnabled,CentralPackageVersionOverrideEnabled,ProjectAssetsFile,MSBuildProjectExtensionsPath' 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Property evaluation failed for $name : $($raw -join ' ')" }
    $properties = ($raw -join [Environment]::NewLine | ConvertFrom-Json -AsHashtable).Properties
    $assetsPath = $properties.ProjectAssetsFile
    if ([string]::IsNullOrWhiteSpace($assetsPath)) {
        $extensions = $properties.MSBuildProjectExtensionsPath
        if ([string]::IsNullOrWhiteSpace($extensions)) { $extensions = 'obj' }
        $assetsPath = Join-Path $extensions 'project.assets.json'
    }
    if (-not [IO.Path]::IsPathRooted($assetsPath)) {
        $assetsPath = Join-Path (Split-Path -Parent $project) $assetsPath
    }
    $targets = @()
    if (Test-Path -LiteralPath $assetsPath -PathType Leaf) {
        $assets = Get-Content -Raw -LiteralPath $assetsPath | ConvertFrom-Json -AsHashtable
        foreach ($library in $assets.libraries.GetEnumerator()) {
            if ($library.Value['type'] -ne 'package' -or $library.Key -notmatch '^(Magick\.NET|CefSharp\.|chromiumembeddedframework\.|VideoLAN\.LibVLC|LibVLCSharp|Microsoft\.ML\.OnnxRuntime|Microsoft\.Web\.WebView2|Microsoft\.WindowsAppSDK|Microsoft\.Windows\.SDK\.BuildTools|Microsoft\.Graphics\.Win2D|Grpc\.Core/|Grpc\.Tools/)') { continue }
            $key = $library.Key
            $expected = [string]$library.Value['sha512']
            if ($nativePackages.ContainsKey($key)) {
                if ($nativePackages[$key].restoreSha512 -cne $expected) { throw "Conflicting restore hash for $key" }
                continue
            }
            $locations = @($assets.packageFolders.Keys | ForEach-Object { Join-Path $_ ([string]$library.Value['path']) } | Where-Object { Test-Path -LiteralPath $_ -PathType Container })
            if ($locations.Count -eq 0) { throw "Restored native package missing: $key" }
            $folder = $locations[0]
            $archives = @(Get-ChildItem -LiteralPath $folder -Filter '*.nupkg' -File)
            $archiveSha256 = $null; $actual = $null; $archiveBytes = $null
            $contentHash = $null; $sidecarHash = $null; $metadataContentHash = $null
            $archiveError = $null
            if ($archives.Count -eq 1) {
                $archiveSha256 = (Get-FileHash -LiteralPath $archives[0].FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                $archiveBytes = $archives[0].Length
                $sha = (Get-FileHash -LiteralPath $archives[0].FullName -Algorithm SHA512).Hash
                $actual = [Convert]::ToBase64String([Convert]::FromHexString($sha))
                $sidecar = $archives[0].FullName + '.sha512'
                if (Test-Path -LiteralPath $sidecar -PathType Leaf) {
                    $sidecarHash = (Get-Content -Raw -LiteralPath $sidecar).Trim()
                }
                try {
                    $reader = [NuGet.Packaging.PackageArchiveReader]::new($archives[0].FullName)
                    try {
                        $contentHash = $reader.GetContentHash([Threading.CancellationToken]::None, $null)
                    }
                    finally { $reader.Dispose() }
                }
                catch {
                    $archiveError = $_.Exception.GetType().FullName
                    Write-Warning "Cannot compute NuGet content hash for $key ($archiveError)."
                }
            }
            $nuspec = @(Get-ChildItem -LiteralPath $folder -Filter '*.nuspec' -File)
            $licenseType = $null; $licenseValue = $null
            if ($nuspec.Count -eq 1) {
                [xml]$spec = Get-Content -Raw -LiteralPath $nuspec[0].FullName
                $license = $spec.SelectSingleNode("//*[local-name()='metadata']/*[local-name()='license']")
                if ($null -ne $license) { $licenseType = $license.GetAttribute('type'); $licenseValue = $license.InnerText }
            }
            $sourceClass = 'unrecorded'
            $metadata = Join-Path $folder '.nupkg.metadata'
            if (Test-Path -LiteralPath $metadata -PathType Leaf) {
                $meta = Get-Content -Raw -LiteralPath $metadata | ConvertFrom-Json -AsHashtable
                $metadataContentHash = [string]$meta['contentHash']
                $source = [string]$meta['source']
                if ($source -ceq 'https://api.nuget.org/v3/index.json') { $sourceClass = 'nuget.org' }
                elseif (-not [string]::IsNullOrWhiteSpace($source)) { $sourceClass = 'other-redacted' }
            }
            $nativePackages[$key] = [ordered]@{
                package=$key; restoreSha512=$expected; archiveSha512=$actual; archiveSha256=$archiveSha256
                archiveBytes=$archiveBytes; archiveSidecarSha512=$sidecarHash
                computedContentSha512=$contentHash; metadataContentSha512=$metadataContentHash
                rawArchiveMatchesSidecar=($null -ne $actual -and $actual -ceq $sidecarHash)
                computedContentMatchesRestore=(-not [string]::IsNullOrWhiteSpace($expected) -and $expected -ceq $contentHash)
                metadataContentMatchesRestore=(-not [string]::IsNullOrWhiteSpace($expected) -and $expected -ceq $metadataContentHash)
                archiveReadError=$archiveError
                cacheLocationCount=$locations.Count; recordedSource=$sourceClass
                licenseType=$licenseType; licenseValue=$licenseValue
                licenseFiles=@($library.Value['files'] | Where-Object { $_ -match '(?i)(^|/)(license|licence|notice|thirdpartynotices|copying)[^/]*$' })
            }
        }
        foreach ($target in $assets.targets.GetEnumerator()) {
            $packages = @()
            foreach ($library in $target.Value.GetEnumerator()) {
                if ($library.Value['type'] -ne 'package') { continue }
                $null = $packageKeys.Add($library.Key)
                $deps = $library.Value['dependencies']
                if ($null -eq $deps) { $deps = @{} }
                $packages += [ordered]@{ package = $library.Key; dependencies = $deps }
            }
            $targets += [ordered]@{ target = $target.Key; packages = @($packages | Sort-Object { $_.package }) }
        }
    }
    # Exclude absolute paths and source URLs from the public inventory.
    $null = $properties.Remove('ProjectAssetsFile')
    $null = $properties.Remove('MSBuildProjectExtensionsPath')
    $results += [ordered]@{ project = $name; path = $relativePath; configuration = $configuration; properties = $properties; assetsPresent = (Test-Path -LiteralPath $assetsPath -PathType Leaf); targets = $targets }
    Write-Host "Inventory: $name | $configuration/$platform | TFM=$($properties.TargetFramework)$($properties.TargetFrameworks)$($properties.TargetFrameworkVersion) | PlatformTarget=$($properties.PlatformTarget) | targets=$($targets.Count)"
}
if ($results.Count -eq 0) { throw 'No C# projects found in solution.' }
$report = [ordered]@{ configuration = 'Release'; solutionPlatform = 'x64'; projectCount = $results.Count; distinctPackageVersions = $packageKeys.Count; projects = $results }
$report | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath (Join-Path $LogDirectory 'resolved-inventory.json') -Encoding utf8
Write-Host "Inventory complete: $($results.Count) projects, $($packageKeys.Count) distinct resolved package/version pairs."

$nativeEvidence = [ordered]@{
    schemaVersion=2; sdkVersion=$sdkVersion; packages=@($nativePackages.Values | Sort-Object { $_.package })
    scope='Selected native-bearing and build-tool packages. Raw archive SHA-512 compared with .nupkg.sha512; NuGet content SHA-512 recomputed with pinned SDK PackageArchiveReader and compared with restore and metadata hashes. Consistency, not independent provenance or signature-chain verification. License metadata is not a redistribution audit.'
}
$nativeEvidence | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $LogDirectory 'native-package-evidence.json') -Encoding utf8
Write-Host "Selected native package records: $($nativePackages.Count)"
