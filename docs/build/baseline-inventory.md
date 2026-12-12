# Verified historical baseline inventory — 2026-12-12

Source commit f345a52e8f4e872a948dc9cea61aa5ad8ca2fcf6, [run 48961218259](https://github.com/AEnigmatrices/lively/actions/runs/48961218259), job 150590627769. Restore, build, evaluated inventory and artifact upload succeeded. Original application files unchanged. This is a historical inventory, not a supported release or locked package graph.

## Evidence integrity

Downloaded [artifact 16611820567](https://github.com/AEnigmatrices/lively/actions/runs/48961218259/artifacts/16611820567), 1,648,334 bytes; independently calculated SHA-256 matches GitHub metadata: 9c50742195299a927c5f8639c4f25f55b80315e45c12bdb884a245fc72918def. Inspected ZIP file list and parsed resolved-inventory.json (487,914 bytes, SHA-256 677bd71bd21941a03077bb67b56b3576c6ce6c6ea74cc7c05c67753fd178d48f). Artifact expires 2026-12-19 10:09:10 UTC. Full JSON graph remains in artifact, not committed; reusable collector can regenerate a current graph but restore without locks can vary. Durable package union in [baseline-package-versions.txt](baseline-package-versions.txt). Binary logs not semantically parsed.

17 project records, 15 assets files, 35 restore target graphs, 157 case-insensitive package IDs / 180 distinct ID-version pairs. Watchdog and Screensaver have no PackageReference, ProjectReference or packages.config references in baseline project files, explaining absence of their assets files. No native executable inventory or complete security scan implied.

## Evaluated project properties

All configurations Release. Platform column is solution mapping; PlatformTarget blank means no explicitly evaluated target in this query, not proof of actual machine type. Prefer32Bit is evaluated property, not a PE inspection. Counts represent restored graph entries, not deployed assemblies.

| Project | Platform | PlatformTarget | Prefer32Bit | Restore graphs | Package entries per graph |
| --- | --- | --- | --- | ---: | --- |
| Core | x64 | x64 | false | 1 | 90 |
| Common | AnyCPU | blank | false | 1 | 64 |
| Watchdog | x64 | x64 | true | 0 | — |
| Models | AnyCPU | blank | false | 1 | 15 |
| WMF | x64 | x64 | true | 5 | 30 each |
| Grpc.Common | AnyCPU | blank | false | 1 | 11 |
| ConsoleDemo | x64 | x64 | false | 1 | 74 |
| Grpc.Client | AnyCPU | blank | false | 1 | 69 |
| WinUI | x64 | x64 | false | 4 | 116 base, 134 each RID |
| Commandline | x64 | x64 | false | 1 | 75 |
| Gallery.Client | AnyCPU | blank | false | 1 | 74 |
| Common.Services | AnyCPU | blank | false | 2 | 42 net472, 74 net9 |
| ML | AnyCPU | blank | false | 1 | 6 |
| Screensaver | x64 | x64 | true | 0 | — |
| CefSharp | x64 | x64 | true | 5 | 46 each |
| WebView2 | x64 | x64 | true | 5 | 43 each |
| VLC | AnyCPU | AnyCPU | true | 5 | 47 base, 49 win, 47 arm64, 49 x64, 49 x86 |

Nine x64 and eight AnyCPU solution mappings. VLC builds to bin/Release under AnyCPU, disproving anticipated x64 configuration compile failure (corrects earlier static assumption). Its actual PE architecture and native loading remain unverified. Five explicitly x64 legacy projects also evaluate Prefer32Bit=true; do not infer actual PE flags from this alone.

## Dependencies and implications

Direct declarations from A5: 59 across 52 identities. Resolved union includes 157 identities (180 pairs), across all restored TFMs/RIDs; not all deploy together. Confirmed Grpc 2.46.6 and Grpc.Core 2.46.6 alongside Core.Api 2.71.0, Tools 2.76.0, GrpcDotNetNamedPipes 3.1.0; candidate removal remains subject to tests. NLog 6.0.3/6.0.6 and Newtonsoft.Json 13.0.3/13.0.4 both resolve. WebView2 1.0.2903.40 and 1.0.3595.46 both resolve. Includes CefSharp/Chromium x64 and x86 native packages and multiple WinUI RID graphs. Transitive older System.* packages remain. Presence of package does not prove reachable vulnerable API or deployed binary. See B1 warning evidence and A5 for remediation priorities.

B1 historical G0–G2 passed twice. No package locks, tests, publish, installation, runtime behavior or PE inspection verified. B2 characterization tests next.
