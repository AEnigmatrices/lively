# Verify the actual Release x64 compilation outputs, not merely csproj text.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$LogDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$contract = Get-Content -Raw (Join-Path $root 'docs/architecture/installation-identity.json') | ConvertFrom-Json
$projects = @(
    @{ key='core'; project='Lively'; directory='bin/x64/Release/net11.0-windows10.0.18362.0'; modern=$true; expectedTfm='net11.0'; desktop=$true },
    @{ key='ui'; project='Lively.UI.WinUI'; directory='bin/x64/Release/net11.0-windows10.0.22621.0'; modern=$true; expectedTfm='net11.0'; winui=$true },
    @{ key='watchdog'; project='Lively.Utility.Watchdog'; directory='bin/x64/Release/net11.0'; modern=$true; expectedTfm='net11.0'; guiHost=$true },
    @{ key='screensaver'; project='Lively.Utility.Screensaver'; directory='bin/x64/Release/net11.0-windows'; modern=$true; expectedTfm='net11.0'; guiHost=$true },
    @{ key='commandline'; project='Lively.Utility.Commandline'; directory='bin/x64/Release/net11.0'; modern=$true; expectedTfm='net11.0' },
    @{ key='consoleDemo'; project='Lively.Utility.ConsoleDemo'; directory='bin/x64/Release/net11.0'; modern=$true; expectedTfm='net11.0' },
    @{ key='cef'; project='Lively.Player.CefSharp'; directory='bin/x64/Release/net11.0-windows'; modern=$true; expectedTfm='net11.0'; desktop=$true; guiHost=$true },
    @{ key='webview2'; project='Lively.Player.WebView2'; directory='bin/x64/Release/net11.0-windows'; modern=$true; expectedTfm='net11.0'; desktop=$true; guiHost=$true },
    @{ key='wmf'; project='Lively.Player.Wmf'; directory='bin/x64/Release/net11.0-windows'; modern=$true; expectedTfm='net11.0'; desktop=$true; guiHost=$true },
    @{ key='libvlc'; project='Lively.Player.Vlc'; directory='bin/x64/Release/net11.0-windows'; modern=$true; expectedTfm='net11.0'; desktop=$true; guiHost=$true }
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
    if ($entry.ContainsKey('guiHost') -and $entry.guiHost) {
        $assemblyVersion = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $directory $assembly)).Version.ToString()
        if ($assemblyVersion -cne '1.0.0.0') { throw "Assembly version changed: $name." }
        $stream = [IO.File]::OpenRead((Join-Path $directory $name))
        try {
            $reader = [System.Reflection.PortableExecutable.PEReader]::new($stream, [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
            try {
                $headers = $reader.PEHeaders
                if ([int]$headers.CoffHeader.Machine -ne 0x8664 -or $null -eq $headers.PEHeader -or
                    [int]$headers.PEHeader.Subsystem -ne 2 -or $null -ne $headers.CorHeader) {
                    throw "Expected a native x64 Windows GUI apphost: $name."
                }
                $record['appHostMachine'] = '0x8664'
                $record['appHostSubsystem'] = 'WindowsGui'
                $record['assemblyVersion'] = $assemblyVersion
            }
            finally { $reader.Dispose() }
        }
        finally { $stream.Dispose() }
        foreach ($legacyConfig in @("$name.config", "$base.dll.config")) {
            if (Test-Path -LiteralPath (Join-Path $directory $legacyConfig)) { throw "Obsolete Framework configuration remains: $name." }
        }
    }
    if ($entry.ContainsKey('expectedTfm')) {
        $runtimeConfig = Get-Content -Raw -LiteralPath (Join-Path $directory "$base.runtimeconfig.json") | ConvertFrom-Json -AsHashtable
        # Retain configuration diagnostics even if a subsequent assertion fails.
        $runtimeConfig | ConvertTo-Json -Depth 15 | Set-Content -LiteralPath (Join-Path $LogDirectory ("runtime-" + $entry.key + ".json")) -Encoding utf8
        $options = $runtimeConfig['runtimeOptions']
        if ($null -eq $options -or $options['tfm'] -cne $entry.expectedTfm) {
            throw "Runtime configuration TFM mismatch: $name (expected $($entry.expectedTfm))."
        }
        if ($entry.ContainsKey('desktop') -and $entry.desktop) {
            $frameworks = @($options['frameworks'])
            if ($frameworks.Count -ne 2 -or $options.ContainsKey('framework') -or
                $options.ContainsKey('includedFrameworks')) {
                throw "Expected two framework-dependent desktop runtime references: $name."
            }
            foreach ($frameworkName in @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')) {
                $matched = @($frameworks | Where-Object { $_['name'] -ceq $frameworkName })
                if ($matched.Count -ne 1 -or $matched[0]['version'] -notmatch '^11[.]\d+[.]\d+$') {
                    throw "Expected .NET 11 desktop runtime reference $frameworkName for $name."
                }
            }
            $record['runtimeFrameworks'] = $frameworks
        }
        elseif ($entry.ContainsKey('winui') -and $entry.winui) {
            # Framework-dependent .NET can represent one or multiple shared frameworks.
            # Windows App SDK self-containment is separate. Never accept an included runtime.
            $single = $options.ContainsKey('framework')
            $multiple = $options.ContainsKey('frameworks')
            if ($single -eq $multiple -or $options.ContainsKey('includedFrameworks')) {
                throw "Expected framework-dependent WinUI runtime configuration: $name."
            }
            $frameworks = if ($single) { @($options['framework']) } else { @($options['frameworks']) }
            $frameworks = @($frameworks)
            $allowed = @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')
            $names = @($frameworks | ForEach-Object { $_['name'] })
            if ($frameworks.Count -lt 1 -or $frameworks.Count -gt 2 -or
                @($names | Where-Object { $_ -ceq 'Microsoft.NETCore.App' }).Count -ne 1 -or
                @($names | Where-Object { $_ -cnotin $allowed }).Count -ne 0 -or
                @($names | Sort-Object -Unique).Count -ne $names.Count -or
                @($frameworks | Where-Object { $_['version'] -notmatch '^11[.]\d+[.]\d+$' }).Count -ne 0) {
                throw "Unexpected WinUI shared framework references: $name. See runtime-ui.json."
            }
            $record['runtimeFrameworks'] = $frameworks
        }
        else {
            $framework = $options['framework']
            if ($null -eq $framework -or $framework['name'] -cne 'Microsoft.NETCore.App' -or
                $framework['version'] -notmatch '^11[.]\d+[.]\d+$' -or $options.ContainsKey('includedFrameworks')) {
                throw "Expected framework-dependent .NET 11 runtime configuration: $name."
            }
            $record['runtimeFramework'] = $framework['name']
            $record['runtimeFrameworkVersion'] = $framework['version']
        }
        $record['runtimeTfm'] = $options['tfm']
    }
    $record
    Write-Host "Verified executable identity: $name"
}
@($evidence) | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $LogDirectory 'executable-identities.json') -Encoding utf8
