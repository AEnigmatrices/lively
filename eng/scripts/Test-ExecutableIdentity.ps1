# Verify the actual Release x64 compilation outputs, not merely csproj text.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$contract = Get-Content -Raw (Join-Path $root 'docs/architecture/installation-identity.json') | ConvertFrom-Json
$projects = @(
    @{ key='core'; project='Lively'; directory='bin/x64/Release/net9.0-windows10.0.18362.0'; modern=$true },
    @{ key='ui'; project='Lively.UI.WinUI'; directory='bin/x64/Release/net9.0-windows10.0.22621.0'; modern=$true },
    @{ key='watchdog'; project='Lively.Utility.Watchdog'; directory='bin/x64/Release'; modern=$false },
    @{ key='screensaver'; project='Lively.Utility.Screensaver'; directory='bin/x64/Release'; modern=$false },
    @{ key='commandline'; project='Lively.Utility.Commandline'; directory='bin/x64/Release/net11.0'; modern=$true; expectedTfm='net11.0' },
    @{ key='consoleDemo'; project='Lively.Utility.ConsoleDemo'; directory='bin/x64/Release/net11.0'; modern=$true; expectedTfm='net11.0' },
    @{ key='cef'; project='Lively.Player.CefSharp'; directory='bin/x64/Release'; modern=$false },
    @{ key='webview2'; project='Lively.Player.WebView2'; directory='bin/x64/Release'; modern=$false },
    @{ key='wmf'; project='Lively.Player.Wmf'; directory='bin/x64/Release'; modern=$false },
    @{ key='libvlc'; project='Lively.Player.Vlc'; directory='bin/Release'; modern=$false }
)
$evidence = foreach ($entry in $projects) {
    $name = $contract.executables.($entry.key)
    $directory = Join-Path $root "src/Lively/$($entry.project)/$($entry.directory)"
    $base = [IO.Path]::GetFileNameWithoutExtension($name)
    $required = @($name)
    if ($entry.modern) {
        $required += @("$base.dll", "$base.deps.json", "$base.runtimeconfig.json")
    }
    foreach ($file in $required) {
        $path = Join-Path $directory $file
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing expected compilation output: $path" }
        if ((Get-Item -LiteralPath $path).Length -eq 0) { throw "Empty compilation output: $path" }
    }
    $assembly = if ($entry.modern) { "$base.dll" } else { $name }
    $actual = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $directory $assembly)).Name
    if ($actual -cne $base) { throw "Managed assembly identity mismatch: $actual != $base" }
    $record = [ordered]@{ project=$entry.project; executable=$name; assembly=$actual; outputDirectory=$entry.directory; files=$required }
    if ($entry.ContainsKey('expectedTfm')) {
        $runtimeConfig = Get-Content -Raw -LiteralPath (Join-Path $directory "$base.runtimeconfig.json") | ConvertFrom-Json -AsHashtable
        $options = $runtimeConfig['runtimeOptions']
        if ($null -eq $options -or $options['tfm'] -cne $entry.expectedTfm) {
            throw "Runtime configuration TFM mismatch: $name (expected $($entry.expectedTfm))."
        }
        $framework = $options['framework']
        if ($null -eq $framework -or $framework['name'] -cne 'Microsoft.NETCore.App' -or
            $framework['version'] -notmatch '^11[.]\d+[.]\d+
    Write-Host "Verified executable identity: $name"
}
@($evidence) | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $LogDirectory 'executable-identities.json') -Encoding utf8
 -or $options.ContainsKey('includedFrameworks')) {
            throw "Expected framework-dependent .NET 11 runtime configuration: $name."
        }
        $record['runtimeTfm'] = $options['tfm']
        $record['runtimeFramework'] = $framework['name']
        $record['runtimeFrameworkVersion'] = $framework['version']
    }
    $record
    Write-Host "Verified executable identity: $name"
}
@($evidence) | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $LogDirectory 'executable-identities.json') -Encoding utf8
