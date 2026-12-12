# B3.1 — Verified tracked identity inventory

2026-12-12. Reviewed [commit 19e7e51](https://github.com/AEnigmatrices/lively/commit/19e7e51fdce79ebcb3d39c6cb06d89092b7f2c50), [run 48975241859](https://github.com/AEnigmatrices/lively/actions/runs/48975241859), job 150635093297, artifact 16616729661. Workflow/job and collector step succeeded. Downloaded ZIP (1,684,810 bytes), SHA-256 `da6059879076fcd9c63a54bc29b5eaf96dc8fb33f6a596405003898082067bdf`. The run.txt and JSON commit agree; all 2,123 TSV rows exactly match the ordered JSON records. Six positive controls present: Constants.cs, SettingsModel.cs, Core/UI NLog configs, Watchdog Program.cs, x64 installer. Individual TRX outcomes: 81 Passed, zero failed/skipped.

## Counts

786 tracked files; 654 nonempty searchable text files; 261 matching files; 1,871 distinct path/line pairs; 2,123 records. Categories overlap.

| Category | Records | Lines | Files |
| --- | ---: | ---: | ---: |
| Upstream identity | 203 | 202 | 109 |
| Fork identity | 0 | 0 | 0 |
| Storage/cache | 644 | 578 | 142 |
| IPC/session | 49 | 34 | 16 |
| Executables/resources | 169 | 143 | 65 |
| Process ownership | 114 | 105 | 42 |
| Registry/installer | 250 | 217 | 26 |
| Upstream services | 657 | 600 | 157 |
| Deletion/migration | 37 | 37 | 15 |

## Classification and implementation routing

Paths relative to src/Lively unless specified. Review of matched tokens and paths, cross-referenced to targeted source reads in the [identity specification](../architecture/installation-identity.md); not a semantic call-graph proof.

| Route | Operational sites and action |
| --- | --- |
| B3.2 paths | Common/Constants.cs, Models/SettingsModel.cs, Core/UI NLog.config, AppInitializer.cs, LogUtil.cs, PackageUtil.cs, WebView2UserDataFactory.cs, Gallery JsonTokenStore.cs, EncryptUtil.cs; derive fork paths independently of branding. |
| B3.2 additional verified | Lively.Player.CefSharp/Program.cs:18–19 deletes original CEF log; Form1.cs:352,362–363 creates original temp root/log. Must isolate even if optional player is not distributed. UI.WinUI/App.xaml.cs:156 directly constructs original Gallery temp cache. PackageUtil.cs:45–47 derives packaged cache using runtime package identity; unsupported packaging must not become fallback. |
| B3.2 IPC/startup | Constants.SingleInstance, Core/UI App.xaml.cs, AppLifeCycleUtil (legacy v1 detection included), all five gRPC clients, CLI and ConsoleDemo. Unique fork registry value in WindowsStartup.cs and default false; scope endpoint by SID/session and implement/verify cross-session shared-data writer exclusion. Screensaver literals handled in B3.3 before any runtime distribution. |
| B3.3 processes | RunnerService, WatchdogProcess, Watchdog Program.cs, Screensaver Program.cs, player launch paths; map actual executable names and scope termination to owned processes, no global name-only kill. TranslucentTBService name/mutex checks are external integration, not fork identity; inspect separately before changing. Ordinary player Process.Start/Kill and diagnostic process enumeration are not automatically identity defects. |
| B3.4 installation | src/installer/Script_x64.iss and Script.iss, Store manifest, Screensaver uninstall lookup; new GUID/path/value, no upstream uninstall/delete/taskkill, exclude x86/Store. Installer translations are not operational identity. |
| B3.5 external services | GithubUpdaterService, AppUpdateServer, gRPC update clients, AppUpdateViewModel, UI App.xaml.cs, GalleryClient/JsonTokenStore and Gallery viewmodels, MainViewModel, Library/Share/RestoreWallpaper; fail closed at service boundaries. DepthEstimateWallpaperViewModel release download is a distinct external dependency path for security review; documentation/about/help links and attribution need not be deleted. Default demo URL is a separate content decision, not an updater endpoint. |
| B4/B8/B9 follow-up | FileUtil and archive extraction, WallpaperLibraryFactory, AppInitializer, settings/library migration, cache and HTTP downloads: inspect actual containment, ownership and destructive operations; do not infer safety from the scan. |

Preserve schema titles, historical wallpaper metadata/JSON keys, Protobuf service names, WPF/WinUI resource namespace strings, copyright/attribution, external help references, and localized display text unless a targeted display-label change is required. Zero fork-literal hits is consistent with unchanged production baseline, not proof of exhaustive coverage. Broad tokens such as InitializeAsync, RegistryView, Process.Start and assembly version are leads, not vulnerabilities. Binary/empty/generated files and dynamic expressions are not covered. No application changes or runtime isolation claims.

## Next pass (B3.2)

Introduce dependency-light shared identity definitions compatible with Models and legacy linked-source consumers; update direct paths and defaults together with tests. Keep historical deserialization fixtures unchanged. Audit NLog initialization and independent CEF/UI cache paths; preserve old application files untouched. Review all IPC consumers, legacy fallback, Windows SID/session resolution and cross-session writer exclusion before claiming B3.2 complete. No installer, no launching the application, no upstream data mutation. Run the historical 81 tests plus new isolation checks in Windows CI.
