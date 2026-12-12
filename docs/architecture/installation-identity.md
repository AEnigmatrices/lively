# B3.1 — Installation identity specification

Reviewed source at [a82e314](https://github.com/AEnigmatrices/lively/tree/a82e31402fbf1652b1e1ff954a164661b6bd8da5) on 2026-12-12. Original production files still match Stage A. This is a proposed implementation specification, not an implemented or tested isolation mechanism. [Machine-readable identifier contract](installation-identity.json). Stable internal prefix is derived from the public repository owner/name; temporary display label is not final branding. GUID is UUIDv5 (URL namespace, exact UTF-8 name https://github.com/AEnigmatrices/lively#installer-identity-v1): 85d402cc-822c-5ae3-8720-743496ec35fd. Not copied from upstream. Retain once implemented; no regeneration per build. No release version assigned.

## Identity matrix

| Boundary | Historical application | Proposed fork |
| --- | --- | --- |
| Internal prefix | Lively | AEnigmatrices.Lively |
| Data root | %LOCALAPPDATA%\Lively Wallpaper | %LOCALAPPDATA%\AEnigmatrices.Lively |
| Default library | original root\Library | fork root\Library |
| Temporary caches | %TEMP%\Lively Wallpaper | %TEMP%\AEnigmatrices.Lively |
| Install root leaf | Lively Wallpaper | AEnigmatrices.Lively |
| Startup value (HKCU Run) | Lively | AEnigmatrices.Lively |
| Core mutex | LIVELY:DESKTOPWALLPAPERSYSTEM | Local\AEnigmatrices.Lively.Core |
| gRPC endpoint | Grpc_LIVELY:DESKTOPWALLPAPERSYSTEM + username | AEnigmatrices.Lively.Grpc.<SID>.<session ID> |
| Shared-data Core guard | none | Global\\AEnigmatrices.Lively.DataWriter.<SID> |
| Installer AppId | {E3E43E1B-DEC8-44BF-84A6-243DBA3F2CB1} | {85D402CC-822C-5AE3-8720-743496EC35FD} |
| DPAPI entropy | UTF-8 original mutex name | UTF-8 AEnigmatrices.Lively.TokenStore.v1 |
| Startup | default true, installer sets Run | default false, explicit opt-in only |
| Updater | upstream stable/beta releases | disabled |
| Gallery | upstream HTTP backend | disabled at service boundary |
| Store activation | original package family | excluded, no fallback |

Actual historical pipe literal: `Grpc_` + `LIVELY:DESKTOPWALLPAPERSYSTEM` + Environment.UserName. Names are not authentication. Validate named pipe security and same-user/session access with actual Windows behavior. Use SID and session consistently from server/client; no fallback to upstream names. Keep a separate per-user cross-session writer exclusion for shared data (mechanism/ACL to be tested); session mutex alone cannot guarantee data safety. If safe simultaneous ownership cannot be established, refuse concurrent fork instances sharing one data root. Do not launch two wallpaper engines against same desktop; if checking official mutex, observe only, never send commands or terminate upstream.

## Source-consumer map (targeted verified reads)

Paths below relative to src/Lively unless marked installer. Line numbers at review commit only; inspect latest source before edits.

| Path | Observed consumer | Required change |
| --- | --- | --- |
| Lively.Common/Constants.cs:12–29,65–81 | root, cache, ML, tokens, mutex, pipe and display label coupled | central stable identity, derive all paths |
| Lively.Models/SettingsModel.cs:158,195 | startup true, hardcoded library | startup false; Models cannot reference Common (cycle) |
| Lively/Nlog.config:11; Lively.UI.WinUI/Nlog.config:11 | explicit original log directories | configure from fork root before first logger write; test no old-root fallback |
| Lively/AppInitializer.cs:42–62,74 | clears temp/theme/Cef/screenshot and creates directories, fallback Library | verify every path belongs to fork, protect cleanup; no automatic import |
| Lively.Common/Helpers/LogUtil.cs:74–100 | diagnostic zip reads logs/settings/layout/Cef; Program.AppDataDir reference | trace all paths incl Program.AppDataDir; isolate and redact later |
| Lively/App.xaml.cs:67–80,188,216,233,275,357 | mutex, duplicate-instance client, startup, updater, server | use central identity; disable updater service and calls |
| Lively.UI.WinUI/App.xaml.cs:58–62,141,148–156 | mutex, Core message, Gallery HTTP, cache | same identity; safe unavailable Gallery; isolated cache |
| Lively.Common/Helpers/AppLifeCycleUtil.cs:14–37 | mutex/pipe existence, process-name query | verify all callers; no upstream fallback |
| Lively.Grpc.Client/{AppUpdaterClient,CommandsClient,DisplayManagerClient,UserSettingsClient,WinDesktopCoreClient}.cs | five NamedPipeChannel constructors | use exact same fork endpoint |
| Lively.Utility.Commandline/Program.cs:27 | mutex check | fork check, no official commands |
| Lively.Utility.ConsoleDemo/Program.cs | shared client use, old path example | fork client; development-only |
| Lively/Helpers/WindowsStartup.cs:35–45,58 | assembly name as Run value; assembly location; Store StartupTask | explicit startup name, actual executable path; remove Store branch from supported distribution |
| Lively.Common/Helpers/EncryptUtil.cs:12–16; Lively.Gallery.Client/JsonTokenStore.cs:25,36,56 | mutex-derived DPAPI entropy; TokensPath | fixed fork-specific entropy, never migrate upstream tokens |
| Lively/Services/RunnerService.cs:35–42,66–68,168–170,292 | UI launch path, tracked process, Store fallback | fork executable/path; ownership-based shutdown |
| Lively/Core/Watchdog/WatchdogProcess.cs:27–42 | launches Plugins/Watchdog/Lively.Watchdog (project output differs) | exact fork filename, pass parent identity |
| Lively.Utility.Watchdog/Program.cs:46,61–70 | PID-only list; global GetProcessesByName UI kill | remove global scan; retained owned process handle or PID+creation identity, reject stale registration; no name-only termination |
| Lively.Common/Helpers/ScreensaverUtil.cs:12 | reads system SCRNSAVE.EXE | no implicit system setting changes; distinguish fork launcher |
| Lively.Utility.Screensaver/Program.cs:24–27,44–56,110–121 | original mutex/GUID/Core exe/Store AUMID, extra brace in key | fork only, exact AppId + _is1, validate launch location, no Store fallback |
| Lively.UI.WinUI/Package.appxmanifest:11–20,36,54–55 | original Store identity, executable and startup task | exclude from fork distribution, do not register upstream package |
| Lively/Services/Systray.cs:72 | original display name | provisional fork label distinct from upstream |
| Lively.Common.Services/GithubUpdaterService.cs:61–74,111–127 | timer, check, stable/beta upstream assets | replace with disabled implementation; no timer or requests |
| Lively/RPC/AppUpdateServer.cs:30–108 | RPC checks, downloads, starts installer, channel switch | fail closed for every entry, maintain descriptor contract |
| Lively.UI.Shared/ViewModels/AppUpdateViewModel.cs:53,110–165 | auto/manual check, download/install commands | safe disabled state, no upstream actions |
| Lively.UI.Shared/ViewModels/MainViewModel.cs:80–93,516–563 | Gallery events/init/login/logout | remove automatic network path, all Gallery operations fail closed |
| Lively.Gallery.Client/GalleryClient.cs | upstream OAuth and HTTP operations | trace all callers, use disabled service/guard, no live requests |
| ../installer/Script_x64.iss:4–43,90,105–109,165,172–260 | original AppId, name, Run key, launch, delete old data, prior uninstall and taskkill | unique identity, default no autostart/launch, no automatic previous uninstall, no global taskkill; preserve data by default |
| ../installer/Script.iss | original x86 AppId/Run/delete/uninstall | historical reference only, explicitly excluded from build/package |

17 csproj inspected for target, assembly and version properties. Core assembly version 2.2.1.5, x64 installer 2.2.1.4 and x86 2.0.7.2; independent version policy later. SDK projects inherit output name from project if unspecified; classic executables have explicit AssemblyName. Preserve RootNamespace and resource/XAML namespaces when changing assembly names. Verify WinUI resource lookup, pack URIs, reflection strings, apphost/deps/runtimeconfig and companion DLLs; do not assume assembly rename alone is safe.

## Proposed executable mapping

See JSON contract. Core and UI get distinct fork names. Utilities and managed players likewise; native mpv/vlc filenames stay unchanged and are launched by verified absolute installation path, not name. Standard directories remain root, plugins/UI, plugins/Watchdog, plugins/webview2, plugins/mpv. Optional plugins retain cef, wmf, libvlc, vlc. Align Wmf and Watchdog actual output vs launcher name, preserve references, do not simply rename copied apphost binaries. Screensaver .scr distribution optional later, same unique base name and validated launch location. ConsoleDemo development-only.

## Implementation and validation

Use a dependency-light shared identity source in Models (or linked source compiled into independent utilities) so SettingsModel never creates a Common reference cycle. Separate pure deterministic identifiers/path functions from Windows SID/session lookup. Source/installer constants must be validated against the recorded contract in CI; prefer shared build props/generated include only after verifying classic MSBuild and nested WinUI Directory.Build.props. NLog must use configured fork paths, not hardcoded old label. No changing all C# namespaces. Test root derivation, temp paths, user/session endpoint, startup false, GUID/registry path, entropy, executable path agreement, disabled services, and scoped process lifecycle. Verify every existing 81 tests.

Do not perform recursive deletion based on mutable registry/untrusted arbitrary library paths, or run any historical uninstall executable. Default retain data; any later optional deletion only verified owned root with explicit confirmation and reparse/path checks. Installer must refuse unsafe active-fork states rather than kill by name; no silent auto-launch initially. Preserve original registry, files, caches, process and tokens. Cross-session/multiple-user behavior, ACLs and interactive installation require separate evidence.

## Coverage limit

Targeted file reads and project inventory, not exhaustive all-file text scan. Connector code search returned zero for known literals, so its negative results are not evidence of absence. A broad multi-file fetch hit tool call limit; no complete scan claimed. Before B3.2 edits, use checked-out GitHub CI source scan (git grep across tracked source/config/resources, filter comments and attribution separately) to enumerate remaining hardcoded paths, identities, executable/resource strings, process cleanup and network entry points. Archive safe diagnostic results, review actual references before claiming isolation. Existing upstream attribution and compatibility names (LivelyInfo, LivelyScreen, protocol namespace) intentionally remain. No build or runtime tests run by this documentation step.

## Repeatable source inventory (B3.1 follow-up)

Verified independently that UUIDv5 in the URL namespace for the exact name above produces 85d402cc-822c-5ae3-8720-743496ec35fd (Python standard-library uuid.uuid5). Added [Collect-IdentityReferences.ps1](../../eng/scripts/Collect-IdentityReferences.ps1) to the Windows workflow before SDK setup. Read-only git grep over all tracked src/assets/resources/schemas; nine categories covering upstream/fork identity, paths, IPC, executable/resources, process ownership, registry/installer, services and deletion/migration. Records matched tokens with repository-relative path and line, not complete lines or environment values. Positive controls catch a silent empty scan. Reports JSON and TSV in existing diagnostic archive. Count of nonempty searchable text excludes binary/empty files; no claim of coverage inside binary or generated resources, dynamic expressions, unrecognized identifiers or semantic call graphs. Comments/attribution are deliberately retained for manual classification; do not blindly replace every match. Scan execution and reference review completed: [verified inventory evidence](../implementation/B03-identity-inventory-evidence.md). Additional operational paths confirmed in CEF Program.cs/Form1.cs and WinUI Gallery cache initialization. No production changes.

## B3.2 IPC implementation decision

The proposed session-local mutex and SID/session pipe names now have centralized definitions; the per-user global mutex is a second lifetime guard for Core. No thread ownership or early release at QUERYENDSESSION: handles survive until process teardown. If a name exists or access is denied, the second Core refuses startup. Same-session duplicates only contact their own fork endpoint; no legacy pipe fallback. Server requests CurrentUserOnly on the modern target; shared netstandard2.0 clients use identification-level impersonation, not CurrentUserOnly (not exposed by that target). Actual ACL enforcement, server authentication for shared clients, deliberately targeted same-user cross-session requests, and multi-session/desktop behavior remain verification items. Synthetic named-object tests exercise exclusion without launching Core. Standalone screensaver remains B3.3 and must not be run in intermediate builds.
