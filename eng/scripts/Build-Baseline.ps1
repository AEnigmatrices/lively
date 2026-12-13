# Historical baseline only: do not execute or distribute the resulting application.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$LogDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
New-Item -ItemType Directory -Force -Path $LogDirectory | Out-Null
$logs = (Resolve-Path -LiteralPath $LogDirectory).Path
$inventory = Join-Path $logs 'toolchain.txt'

function Write-Inventory([string]$Line) {
    $Line | Tee-Object -FilePath $inventory -Append | Write-Host
}

function Invoke-LoggedNative {
    param(
        [Parameter(Mandatory)][string]$Executable,
        [Parameter(Mandatory)][string[]]$Arguments,
        [Parameter(Mandatory)][string]$LogFile
    )
    & $Executable @Arguments 2>&1 | Tee-Object -FilePath $LogFile | Out-Host
    $code = $LASTEXITCODE
    "Exit code: $code" | Tee-Object -FilePath $LogFile -Append | Write-Host
    if ($code -ne 0) {
        throw "Native command failed (exit $code). See $LogFile."
    }
}

Push-Location $root
try {
    Write-Inventory "UTC: $([DateTime]::UtcNow.ToString('o'))"
    Write-Inventory "OS: $([Environment]::OSVersion.VersionString)"
    Write-Inventory "64-bit process: $([Environment]::Is64BitProcess)"
    Write-Inventory "PowerShell: $($PSVersionTable.PSVersion)"
    Write-Inventory "Git commit: $(& git rev-parse HEAD)"
    $dotnet = (Get-Command dotnet -CommandType Application -ErrorAction Stop).Source
    Invoke-LoggedNative -Executable $dotnet -Arguments @('--info') -LogFile (Join-Path $logs 'dotnet-info.txt')
    Invoke-LoggedNative -Executable $dotnet -Arguments @('--list-sdks') -LogFile (Join-Path $logs 'dotnet-sdks.txt')
    Invoke-LoggedNative -Executable $dotnet -Arguments @('--list-runtimes') -LogFile (Join-Path $logs 'dotnet-runtimes.txt')
    $expected = (Get-Content -Raw -LiteralPath (Join-Path $root 'global.json') | ConvertFrom-Json).sdk.version
    $selected = (& $dotnet --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $selected -ne $expected) {
        throw "Selected SDK '$selected' differs from pinned SDK '$expected'."
    }
    Write-Inventory "Selected SDK: $selected"

    $programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
    $vswhere = Join-Path $programFilesX86 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path -LiteralPath $vswhere)) { throw 'vswhere.exe not found.' }

    Invoke-LoggedNative -Executable $vswhere -Arguments @('-all','-products','*','-format','json') -LogFile (Join-Path $logs 'visual-studio.json.txt')
    $msbuild = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\amd64\MSBuild.exe' | Select-Object -First 1
    if ($LASTEXITCODE -ne 0 -or -not $msbuild -or -not (Test-Path -LiteralPath $msbuild)) {
        throw '64-bit Visual Studio MSBuild not found.'
    }
    Write-Inventory "MSBuild path: $msbuild"
    Invoke-LoggedNative -Executable $msbuild -Arguments @('/version','/nologo') -LogFile (Join-Path $logs 'msbuild-version.txt')

    $framework = Join-Path $programFilesX86 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2'
    Write-Inventory "Framework 4.7.2 mscorlib exists: $(Test-Path -LiteralPath (Join-Path $framework 'mscorlib.dll'))"
    $sdkInclude = Join-Path $programFilesX86 'Windows Kits\10\Include'
    if (Test-Path -LiteralPath $sdkInclude) {
        Get-ChildItem -LiteralPath $sdkInclude -Directory | ForEach-Object { Write-Inventory "Windows SDK include: $($_.Name)" }
    }
    $vsRoot = Split-Path (Split-Path (Split-Path (Split-Path $msbuild -Parent) -Parent) -Parent) -Parent
    $sharing = Join-Path $vsRoot 'Microsoft\VisualStudio'
    if (Test-Path -LiteralPath $sharing) {
        Get-ChildItem -LiteralPath $sharing -Filter 'Microsoft.CodeSharing.Common.props' -Recurse -File -ErrorAction SilentlyContinue |
            ForEach-Object { Write-Inventory "Shared project target: $($_.FullName)" }
    }
    Get-PSDrive -PSProvider FileSystem | ForEach-Object {
        Write-Inventory "Drive $($_.Name): free bytes $($_.Free)"
    }

    $solution = Join-Path $root 'src/Lively/Lively.sln'
    if (-not (Test-Path -LiteralPath $solution)) { throw "Solution missing: $solution" }
    $common = @($solution, '/nologo', '/m', '/nr:false', '/p:Configuration=Release', '/p:Platform=x64', '/v:minimal')
    & (Join-Path $PSScriptRoot 'Test-NuGetLockInputs.ps1')
    # Keep imports out of binary logs; do not pass secrets or signing credentials.
    Invoke-LoggedNative -Executable $msbuild -Arguments ($common + @('/t:Restore', '/p:RestorePackagesWithLockFile=true', '/p:RestoreLockedMode=true', '/p:NuGetAudit=true', '/p:NuGetAuditMode=all', '/p:NuGetAuditLevel=low', "/bl:$logs/restore.binlog;ProjectImports=None")) -LogFile (Join-Path $logs 'restore.txt')
    Invoke-LoggedNative -Executable $msbuild -Arguments ($common + @('/t:Build', "/bl:$logs/build.binlog;ProjectImports=None")) -LogFile (Join-Path $logs 'build.txt')
    Write-Inventory 'Restore and compilation completed successfully. Not a release or runtime verification.'
    & (Join-Path $PSScriptRoot 'Collect-BaselineInventory.ps1') -MSBuild $msbuild -Solution $solution -LogDirectory $logs
    & (Join-Path $PSScriptRoot 'Collect-NuGetLocks.ps1') -LogDirectory $logs -ProductionOnly
}
finally {
    Pop-Location
}
