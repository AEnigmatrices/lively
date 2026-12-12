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
    @{ key='commandline'; project='Lively.Utility.Commandline'; directory='bin/x64/Release/net8.0'; modern=$true },
    @{ key='consoleDemo'; project='Lively.Utility.ConsoleDemo'; directory='bin/x64/Release/net8.0'; modern=$true },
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
    [ordered]@{ project=$entry.project; executable=$name; assembly=$actual; outputDirectory=$entry.directory; files=$required }
    Write-Host "Verified executable identity: $name"
}
@($evidence) | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $LogDirectory 'executable-identities.json') -Encoding utf8
