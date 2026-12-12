# Static source gate only: do not compile or execute an installer.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$identity = Get-Content -Raw (Join-Path $root 'docs/architecture/installation-identity.json') | ConvertFrom-Json
$x64 = Get-Content -Raw (Join-Path $root 'src/installer/Script_x64.iss')
$x86 = Get-Content -Raw (Join-Path $root 'src/installer/Script.iss')
[xml]$ui = Get-Content -Raw (Join-Path $root 'src/Lively/Lively.UI.WinUI/Lively.UI.WinUI.csproj')
$active = ($x64 -split '\r?\n' | Where-Object { $_ -notmatch '^\s*;' }) -join "`n"
$checks = [ordered]@{
    x64Blocked = $active -match '(?m)^#error Fork packaging blocked'
    x86Blocked = $x86 -match '(?m)^#error Historical x86 installer'
    forkPrefix = $active.Contains('#define ForkIdentity "' + $identity.identity + '"')
    forkAppId = $active.Contains('#define ForkAppId "' + $identity.installerAppId.Trim('{}') + '"') -and $active.Contains('AppId={{{#ForkAppId}}')
    forkCore = $active.Contains('#define ForkCoreExe "' + $identity.executables.core + '"')
    outputName = $active.Contains('OutputBaseFilename=' + $identity.installerFilenamePrefix)
    fixedRoot = $active.Contains('DefaultDirName={localappdata}\Programs\{#ForkIdentity}') -and $active.Contains('DisableDirPage=yes') -and $active.Contains('UsePreviousAppDir=no') -and $active.Contains('CompareText(ExpandConstant(''{app}''), ExpectedRoot)')
    perUserX64 = $active.Contains('PrivilegesRequired=lowest') -and $active.Contains('ArchitecturesAllowed=x64os') -and $active.Contains('ArchitecturesInstallIn64BitMode=x64os') -and $active -notmatch 'PrivilegesRequiredOverridesAllowed'
    freshInstall = $active.Contains('not HasSafeFreshDestination(ExpectedRoot)') -and $active.Contains('RegKeyExists(HKCU64, ''{#ForkUninstallKey}'')') -and $active.Contains('RegKeyExists(HKLM64, ''{#ForkUninstallKey}'')')
    startupRemovalOnly = $active.Contains('ValueType: none; ValueName: "{#ForkIdentity}"; Flags: uninsdeletevalue') -and $active -notmatch 'ValueData:|uninsdeletekey|deletekey|Permissions:'
    forkMutex = $active.Contains('AppMutex=' + $identity.coreMutex)
    noAutoClose = $active.Contains('CloseApplications=no') -and $active.Contains('RestartApplications=no')
    noRunOrDelete = $active -notmatch '(?im)^\s*\[(Run|UninstallRun|InstallDelete|UninstallDelete)\]\s*$'
    noCustomExecution = $active -notmatch '(?i)\b(Exec|ShellExec|DelTree|RegDeleteKeyIncludingSubkeys|taskkill|UnInstallOldVersion)\b'
    noUpstreamTargets = $active -notmatch '(?i)E3E43E1B|LIVELY:DESKTOPWALLPAPERSYSTEM|rocksdanister/lively|ValueName:\s*"Lively"|\\Lively\.exe'
    noWildcardPayload = $active -notmatch '(?im)^\s*Source:.*\*' -and $active.Contains('#include "verified-fork-payload.iss"')
    ancestorChecks = $active.Contains('function IsPlainDirectoryChain') -and $active.Contains('AttributeReparsePoint = $400') -and $active.Contains('IsPlainDirectoryChain(LocalRoot)') -and $active.Contains('IsPlainDirectoryChain(Parent)')
    missingLeafFailClosed = $active.Contains('DLLGetLastError = 2') -and $active.Contains('Result := IsMissingLeaf(Path)')
    uninstallRootGuard = $active.Contains('function InitializeUninstall: Boolean') -and $active.Contains('IsPlainDirectoryChain(ExpectedRoot)') -and $active.Contains('RegQueryStringValue(HKCU64,') -and $active.Contains('CompareText(RegisteredRoot, ExpectedRoot)') -and $active.Contains("CheckForMutexes('Local\AEnigmatrices.Lively.Core')")
    storeBlocked = ($null -ne $ui.SelectSingleNode('/Project/Target[@Name="RejectForkStorePackaging"]/Error')) -and $ui.DocumentElement.InitialTargets -eq 'RejectForkStorePackaging' -and $null -eq $ui.SelectSingleNode('/Project/PropertyGroup/GenerateTemporaryStoreCertificate')
}
$failed = @($checks.Keys | Where-Object { -not $checks[$_] })
$checks | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $LogDirectory 'installer-isolation.json') -Encoding utf8
if ($failed.Count -ne 0) { throw "Installer isolation static checks failed: $($failed -join ', ')" }
Write-Host "Installer isolation: $($checks.Count) static checks passed; installer not compiled or executed."
