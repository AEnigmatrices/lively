# Read-only tracked-source inventory. Emits matched tokens, not entire source lines.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
New-Item -ItemType Directory -Force -Path $LogDirectory | Out-Null
$logs = (Resolve-Path -LiteralPath $LogDirectory).Path
$scope = @('src', 'assets', 'resources', 'schemas')
$patterns = [ordered]@{
    'upstream-identity' = 'Lively Wallpaper|LIVELY:DESKTOPWALLPAPERSYSTEM|12030rocksdanister[.]LivelyWallpaper|97hta09mmv6hy|E3E43E1B-DEC8-44BF-84A6-243DBA3F2CB1|D80CB9E2-21E6-4D9B-8533-660C768F3C5B|livelywpf|lively_setup|lively_installer'
    'fork-identity' = 'AEnigmatrices[.]Lively|85D402CC-822C-5AE3-8720-743496EC35FD'
    'storage-and-cache' = 'LocalApplicationData|ApplicationData|GetTempPath|AppDataDir|CommonPaths|WallpaperDir|TempCefDir|CefRootCacheDir|TempWebView2Dir|ThemeCacheDir|TokensPath|UserDataFolder|CachePath|RootCachePath|Settings[.]json|Tokens[.]dat|specialfolder|EncryptUtil|ProtectedData|DataProtectionScope|additionalEntropy'
    'ipc-and-session' = 'UniqueAppName|PipeServerName|NamedPipeServer|NamedPipeChannel|NamedPipeClientStream|NamedPipeServerStream|PipeSecurity|PipeAccessRule|PipeOptions|TryOpenExisting|AcquireMutex|ReleaseMutex|new[[:space:]]+Mutex|Environment[.]UserName|WindowsIdentity|SessionId|IsAppMutexRunning|IsNamedPipeExists'
    'executables-and-resources' = 'Lively([.][A-Za-z0-9_]+)*[.]exe|Lively[.]Watchdog|Lively[.]PlayerWmf|Lively[.]Utility[.]Screensaver|mpv[.]exe|vlc[.]exe|[.]scr([^A-Za-z0-9_]|$)|AssemblyName|RootNamespace|AssemblyVersion|FileVersion|AssemblyProduct|AssemblyTitle|pack://application|ms-appx:|;component/|AppUserModelId|SetCurrentProcessExplicitAppUserModelID|PackageFamilyName|WindowsPackageType|IsMsixRelease|IsRunningAsPackaged'
    'process-ownership' = 'Process[.]GetProcessesByName|Process[.]GetProcesses|Process[.]GetProcessById|Process[.]Start|ProcessStartInfo|[.]Kill[(]|taskkill|TerminateProcess|DuplicateHandle|SafeProcessHandle|WaitForSingleObject|OwnedProcessHandles|OpenProcess|CloseApplications|AppMutex|RegisterProcess|AddWatchdog|WatchdogProcess|IWatchdogService|IsProcessRunning'
    'registry-and-installer' = 'CurrentVersion\\+Run|CurrentVersion\\+Uninstall|Registry[.]CurrentUser|Registry[.]LocalMachine|RegistryHive|RegistryView|StartupTask|AppStartup|SCRNSAVE[.]EXE|TryGetInnoInstalledAppPath|Inno Setup: App Path|AppId=|DefaultDirName|OutputBaseFilename|UninstallString|UnInstallOldVersion|DelTree|RegQueryStringValue|uninsdeletevalue|windowsstartup|AutoLaunch|PrivilegesRequired|CheckForMutexes|ApplicationActivationManager'
    'upstream-services' = 'api[.]livelywallpaper[.]net|livelywallpaper[.]net|rocksdanister/lively|rocksdanister|lively-beta|GithubUpdaterService|IAppUpdaterService|IAppUpdaterClient|AppUpdateServer|GetLatestRelease|CheckUpdate|StartUpdate|SwitchReleaseChannel|DownloadUpdate|InstallUpdate|GalleryClient|GalleryInit|InitializeAsync|ITokenStore|JsonTokenStore|OAuth|GoogleToken|google-token|RefreshToken|GetMe[(]|Watson'
    'deletion-and-migration' = 'Directory[.]Delete|File[.]Delete|EmptyDirectory|DirectoryCopy|MoveDirectory|Directory[.]Move|File[.]Move|DelTree|FileUtil[.]Delete|UninstallDelete|ConvertAbsoluteToRelativePathAsync'
}
function Invoke-GitInventory([string[]]$Arguments, [bool]$AllowNoMatches = $false) {
    $output = @(& git -c core.quotepath=false @Arguments 2>&1)
    $code = $LASTEXITCODE
    if ($code -ne 0 -and -not ($AllowNoMatches -and $code -eq 1)) {
        throw "git inventory command failed ($code): $($output -join ' ')"
    }
    $output | ForEach-Object { [string]$_ }
}

Push-Location $root
try {
    $commit = (Invoke-GitInventory @('rev-parse', 'HEAD') | Select-Object -First 1)
    $tracked = @(Invoke-GitInventory (@('ls-files', '--') + $scope))
    if ($tracked.Count -eq 0) { throw 'No tracked files in source scope.' }
    $searchable = @(Invoke-GitInventory (@('grep', '-I', '-l', '-e', '.', '--') + $scope) $true)
    $allPaths = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $allLines = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $records = [System.Collections.Generic.List[object]]::new()
    $summaries = [System.Collections.Generic.List[object]]::new()

    foreach ($category in $patterns.Keys) {
        $hits = @(Invoke-GitInventory (@('grep', '-n', '-I', '-i', '-o', '-E', '-e', $patterns[$category], '--') + $scope) $true)
        $paths = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $lines = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($hit in $hits) {
            if ($hit -notmatch '^(?<path>[^:]+):(?<line>[0-9]+):(?<token>.*)$') {
                throw "Unexpected git grep record in $category"
            }
            $path = $Matches.path
            $line = [int]$Matches.line
            $token = $Matches.token
            $null = $paths.Add($path)
            $null = $allPaths.Add($path)
            $null = $lines.Add("$($path):$line")
            $null = $allLines.Add("$($path):$line")
            $records.Add([ordered]@{ category = $category; path = $path; line = $line; token = $token })
        }
        $summaries.Add([ordered]@{
            category = $category; matches = $hits.Count; lines = $lines.Count;
            files = $paths.Count; paths = @($paths | Sort-Object)
        })
        Write-Host "Identity scan: $category | matches=$($hits.Count) lines=$($lines.Count) files=$($paths.Count)"
    }

    # Positive controls for the current tracked-source inventory, not release assertions.
    # Retain the watchdog entrypoint and cover the extracted termination/transfer code.
    $controls = @(
        'src/Lively/Lively.Common/Constants.cs',
        'src/Lively/Lively.Models/SettingsModel.cs',
        'src/Lively/Lively/Nlog.config',
        'src/Lively/Lively.UI.WinUI/Nlog.config',
        'src/Lively/Lively.Utility.Watchdog/Program.cs',
        'src/Lively/Lively.Utility.Watchdog/OwnedProcessHandles.cs',
        'src/Lively/Lively/Core/Watchdog/WatchdogHandleTransfer.cs',
        'src/installer/Script_x64.iss'
    )
    $missing = @($controls | Where-Object { -not $allPaths.Contains($_) })
    if ($missing.Count -gt 0) { throw "Identity scan positive controls missing: $($missing -join ', ')" }

    $report = [ordered]@{
        schemaVersion = 1; commit = $commit; scope = $scope
        trackedFiles = $tracked.Count; searchableNonemptyTextFiles = $searchable.Count
        matchedFiles = $allPaths.Count; distinctMatchedLines = $allLines.Count
        matchRecords = $records.Count; positiveControls = $controls
        categories = $summaries.ToArray(); records = $records.ToArray()
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $logs 'identity-references.json') -Encoding utf8
    $records | ForEach-Object { @($_.category, "$($_.path):$($_.line)", $_.token) -join [char]9 } |
        Set-Content -LiteralPath (Join-Path $logs 'identity-references.tsv') -Encoding utf8
    Write-Host "Identity scan complete: tracked=$($tracked.Count) searchable=$($searchable.Count) files=$($allPaths.Count) lines=$($allLines.Count) matches=$($records.Count)"
}
finally { Pop-Location }
