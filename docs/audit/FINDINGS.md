# Stage A findings register

264 historical observations, positive designs, risks, proposed improvements and verification requirements, condensed from the conversation audit. IDs retained; wording is a summary rather than a verbatim transcript. "Recorded" means captured from Stage A, not confirmed by runtime tests or implemented. Revalidate specific findings before promoting to Confirmed, Planned, In progress, Resolved (with evidence), Accepted or Deferred. Milestone mapping is preliminary at pass level; prioritize according to [roadmap](../ROADMAP.md).

| ID | Pass | Observation / requirement | Candidate milestone | Status |
| --- | --- | --- | --- | --- |
| F001 | A1 | Core/UI modern runtime targets require support review | B1 | Recorded |
| F002 | A1 | Six traditional Framework 4.7.2 projects | B1 | Recorded |
| F003 | A1 | No tracked CI workflow | B1 | Recorded |
| F004 | A1 | Distribution inputs not tracked | B1 | Recorded |
| F005 | A1 | No pinned SDK | B1 | Recorded |
| F006 | A1 | No central package management | B1 | Recorded |
| F007 | A1 | Two direct package-version inconsistencies (NLog and Newtonsoft.Json) | B1 | Recorded |
| F008 | A1 | UI shared source project | B1 | Recorded |
| F009 | A1 | No dedicated tests | B1 | Recorded |
| F010 | A1 | Installer/runtime configuration discrepancies | B1 | Recorded |
| F011 | A1 | Application and installer version mismatch | B1 | Recorded |
| F012 | A1 | Multiple architecture configurations | B1 | Recorded |
| F013 | A1 | Media assets dominate repository size | B1 | Recorded |
| F014 | A1 | Fork matches upstream baseline at review | B1 | Recorded |
| F015 | A1 | Most projects already SDK-style | B1 | Recorded |
| F016 | A1 | No submodules | B1 | Recorded |
| F017 | A2 | Eight solution configurations with differing mappings | B1/B5/B6 | Recorded |
| F018 | A2 | VLC lacks explicit x64 property group; build failure unverified | B1/B5/B6 | Recorded |
| F019 | A2 | Any CPU configuration does not build WinUI | B1/B5/B6 | Recorded |
| F020 | A2 | Mixed compiler settings and nested Directory.Build.props | B1/B5/B6 | Recorded |
| F021 | A2 | Legacy startup/DPI/assembly/settings configuration needs preservation | B1/B5/B6 | Recorded |
| F022 | A2 | Stale WinUI XAML item path | B1/B5/B6 | Recorded |
| F023 | A2 | Shared project and publishing infrastructure require verification | B1/B5/B6 | Recorded |
| F024 | A2 | Runtime executable names differ from project outputs | B1/B5/B6 | Recorded |
| F025 | A3 | No project-reference cycles | B5–B7 | Recorded |
| F026 | A3 | Four dependency layers | B5–B7 | Recorded |
| F027 | A3 | Models high reverse dependency impact | B5–B7 | Recorded |
| F028 | A3 | Common high reverse dependency impact | B5–B7 | Recorded |
| F029 | A3 | Watchdog and screensaver independent | B5–B7 | Recorded |
| F030 | A3 | Only two legacy players consume Common.Services | B5–B7 | Recorded |
| F031 | A3 | No legacy gRPC consumers | B5–B7 | Recorded |
| F032 | A3 | Windows TFM propagation requires coordination | B5–B7 | Recorded |
| F033 | A3 | Overlapping direct references may be legitimate | B5–B7 | Recorded |
| F034 | A3 | Compile graph differs from deployment graph | B5–B7 | Recorded |
| F035 | A4 | No major Framework-exclusive APIs detected in reviewed legacy scope | B6 | Recorded |
| F036 | A4 | System.Deployment references appear unused | B6 | Recorded |
| F037 | A4 | Four generated settings classes appear unused | B6 | Recorded |
| F038 | A4 | Watchdog selective Native AOT candidate | B6 | Recorded |
| F039 | A4 | Screensaver COM complicates AOT | B6 | Recorded |
| F040 | A4 | Desktop-only screensaver may retire Store activation | B6 | Recorded |
| F041 | A4 | WMF uses conventional WPF MediaElement | B6 | Recorded |
| F042 | A4 | LibVLCSharp modern assets available | B6 | Recorded |
| F043 | A4 | CefSharp has modern .NET package counterpart | B6 | Recorded |
| F044 | A4 | Common.Services dual target needed during migration | B6 | Recorded |
| F045 | A4 | Process launch defaults differ across runtimes | B6 | Recorded |
| F046 | A4 | HWND model already uses long | B6 | Recorded |
| F047 | A5 | 52 package identities inventoried | B4–B7 | Recorded |
| F048 | A5 | Magick.NET baseline version has reported vulnerabilities; recheck advisories | B4–B7 | Recorded |
| F049 | A5 | WindowsAppSDK 1.7 support concern | B4–B7 | Recorded |
| F050 | A5 | CefSharp 141 Chromium support concern | B4–B7 | Recorded |
| F051 | A5 | Grpc.Core in maintenance mode | B4–B7 | Recorded |
| F052 | A5 | Named-pipe transport does not inherently need full native Grpc.Core | B4–B7 | Recorded |
| F053 | A5 | NAudio 3 modern targeting requires sequencing | B4–B7 | Recorded |
| F054 | A5 | Five compatibility package removal candidates | B4–B7 | Recorded |
| F055 | A5 | Retain Newtonsoft.Json contracts | B4–B7 | Recorded |
| F056 | A5 | Evaluate official Windows media-session API instead of NPSMLib | B4–B7 | Recorded |
| F057 | A5 | Evaluate x64-specific Magick.NET package | B4–B7 | Recorded |
| F058 | A5 | Coordinate WinUI package upgrades | B4–B7 | Recorded |
| F059 | A5 | Native dependency security not covered by NuGet alone | B4–B7 | Recorded |
| F060 | A5 | Automated dependency audits needed | B4–B7 | Recorded |
| F061 | A6 | Distribution assembly is manual | B4/B11 | Recorded |
| F062 | A6 | Four standard plugin directories | B4/B11 | Recorded |
| F063 | A6 | mpv is default media engine | B4/B11 | Recorded |
| F064 | A6 | mpv launch options and IPC compatibility | B4/B11 | Recorded |
| F065 | A6 | WebView2 Evergreen runtime dependency | B4/B11 | Recorded |
| F066 | A6 | CefSharp and LibVLC optional packages | B4/B11 | Recorded |
| F067 | A6 | Native assets arrive through NuGet | B4/B11 | Recorded |
| F068 | A6 | Original wallpaper/theme archive provenance unresolved | B4/B11 | Recorded |
| F069 | A6 | Missing bundle directories tolerated in extraction path | B4/B11 | Recorded |
| F070 | A6 | Lexicographic bundle ordering can skip numeric versions | B4/B11 | Recorded |
| F071 | A6 | MiDaS downloaded on demand | B4/B11 | Recorded |
| F072 | A6 | Model archive digest unpinned | B4/B11 | Recorded |
| F073 | A6 | Three external installer prerequisites | B4/B11 | Recorded |
| F074 | A6 | External integrity and license inventory required | B4/B11 | Recorded |
| F075 | A6 | Separate compilation and assembly | B4/B11 | Recorded |
| F076 | A7 | Large central native interoperability file | B10 | Recorded |
| F077 | A7 | Multiple native signatures differ from Windows API contracts | B10 | Recorded |
| F078 | A7 | 32-bit HWND conversions not inherently x64 defects | B10 | Recorded |
| F079 | A7 | Preserve layered desktop feature detection | B10 | Recorded |
| F080 | A7 | Explorer hosting depends on undocumented behavior | B10 | Recorded |
| F081 | A7 | SetWindowLongPtr zero return handling incomplete | B10 | Recorded |
| F082 | A7 | Child enumeration may not represent immediate sibling Z-order | B10 | Recorded |
| F083 | A7 | Cross-process DPI compatibility test required | B10 | Recorded |
| F084 | A7 | Windows 7 compatibility remnants | B10 | Recorded |
| F085 | A7 | Windows CE imports remain | B10 | Recorded |
| F086 | A7 | IDesktopWallpaper interface has signature discrepancies | B10 | Recorded |
| F087 | A7 | Store activation COM signatures require correction or retirement | B10 | Recorded |
| F088 | A7 | Screen capture coordinate-space mismatch candidate | B10 | Recorded |
| F089 | A7 | Native acquisition and cleanup inconsistent | B10 | Recorded |
| F090 | A7 | DWM thumbnail HRESULT handling incomplete | B10 | Recorded |
| F091 | A7 | Low-level process APIs need lifecycle analysis | B10 | Recorded |
| F092 | A7 | Selective source-generated interop viable | B10 | Recorded |
| F093 | A7 | Real desktop tests necessary | B10 | Recorded |
| F094 | A8 | Five services expose 37 RPC methods | B2/B7/B8 | Recorded |
| F095 | A8 | Native gRPC transport instantiation not detected in examined code | B2/B7/B8 | Recorded |
| F096 | A8 | Settings full-snapshot updates and 74-field contract | B2/B7/B8 | Recorded |
| F097 | A8 | 20 implicit managed message IDs | B2/B7/B8 | Recorded |
| F098 | A8 | Inconsistent managed IPC encoding | B2/B7/B8 | Recorded |
| F099 | A8 | Unknown message handling differs | B2/B7/B8 | Recorded |
| F100 | A8 | Async commands may overlap | B2/B7/B8 | Recorded |
| F101 | A8 | Screenshot response correlation uses filenames | B2/B7/B8 | Recorded |
| F102 | A8 | mpv short-lived outgoing-only connections | B2/B7/B8 | Recorded |
| F103 | A8 | mpv communication failures may be suppressed | B2/B7/B8 | Recorded |
| F104 | A8 | Watchdog parser failure can terminate listener | B2/B7/B8 | Recorded |
| F105 | A8 | Five principal wallpaper JavaScript callbacks | B2/B7/B8 | Recorded |
| F106 | A8 | Nine runtime wallpaper controls | B2/B7/B8 | Recorded |
| F107 | A8 | Explicit JSON type mapping positive | B2/B7/B8 | Recorded |
| F108 | A8 | Subscription event-loss windows possible | B2/B7/B8 | Recorded |
| F109 | A8 | Client subscription reconnection not explicit | B2/B7/B8 | Recorded |
| F110 | A8 | Named-pipe security defaults unverified | B2/B7/B8 | Recorded |
| F111 | A8 | IPC/serialization highly testable | B2/B7/B8 | Recorded |
| F112 | A9 | Wallpaper mutation semaphore coverage incomplete | B3/B8 | Recorded |
| F113 | A9 | Failed desktop attachment may still register wallpaper active | B3/B8 | Recorded |
| F114 | A9 | Duplicate initialization lacks explicit rollback | B3/B8 | Recorded |
| F115 | A9 | Managed player readiness awaits lack timeout | B3/B8 | Recorded |
| F116 | A9 | Close then Dispose may bypass graceful exit | B3/B8 | Recorded |
| F117 | A9 | Watchdog collection unsynchronized | B3/B8 | Recorded |
| F118 | A9 | PID-only ownership reuse concern | B3/B8 | Recorded |
| F119 | A9 | Watchdog terminates UI by executable name | B3/B8 | Recorded |
| F120 | A9 | Failed Watchdog startup may prevent retry | B3/B8 | Recorded |
| F121 | A9 | Watchdog running state not reliably maintained | B3/B8 | Recorded |
| F122 | A9 | Registration after initialization leaves recovery gap | B3/B8 | Recorded |
| F123 | A9 | Evaluate Windows Job Objects selectively | B3/B8 | Recorded |
| F124 | A9 | Preserve four playback algorithms | B3/B8 | Recorded |
| F125 | A9 | Repeated playback commands may cause excess IPC | B3/B8 | Recorded |
| F126 | A9 | Browser suspension native results discarded | B3/B8 | Recorded |
| F127 | A9 | Repeated debugger attachment attempts possible | B3/B8 | Recorded |
| F128 | A9 | Preserve arrangement-dependent browser sharing initially | B3/B8 | Recorded |
| F129 | A9 | ResetWallpaperAsync does not await restoration | B3/B8 | Recorded |
| F130 | A9 | UI process reference lifecycle race candidate | B3/B8 | Recorded |
| F131 | A9 | Screensaver transition guards not atomic | B3/B8 | Recorded |
| F132 | A9 | Screensaver start failure lacks state rollback | B3/B8 | Recorded |
| F133 | A9 | Common process supervision refactor candidate | B3/B8 | Recorded |
| F134 | A9 | Simulated process host enables lifecycle tests | B3/B8 | Recorded |
| F135 | A10 | Installer AppId matches upstream | B3/B4 | Recorded |
| F136 | A10 | Installer executes previous matching uninstaller | B3/B4 | Recorded |
| F137 | A10 | Uninstaller can delete upstream data | B3/B4 | Recorded |
| F138 | A10 | Shared startup registry entry | B3/B4 | Recorded |
| F139 | A10 | Shared mutex and IPC names | B3/B4 | Recorded |
| F140 | A10 | Hardcoded upstream temp cache paths | B3/B4 | Recorded |
| F141 | A10 | NLog paths target upstream data | B3/B4 | Recorded |
| F142 | A10 | Screensaver hardcodes upstream and Store identities | B3/B4 | Recorded |
| F143 | A10 | Screensaver registry path extra-brace candidate | B3/B4 | Recorded |
| F144 | A10 | MSIX manifest original Store identity | B3/B4 | Recorded |
| F145 | A10 | Updater targets upstream repositories | B3/B4 | Recorded |
| F146 | A10 | Release discovery assumes first release | B3/B4 | Recorded |
| F147 | A10 | Substring installer asset selection | B3/B4 | Recorded |
| F148 | A10 | No explicit updater artifact integrity verification in examined path | B3/B4 | Recorded |
| F149 | A10 | Downloader lacks explicit HTTP success validation | B3/B4 | Recorded |
| F150 | A10 | Download cancellation can be swallowed | B3/B4 | Recorded |
| F151 | A10 | Inconsistent version declarations | B3/B4 | Recorded |
| F152 | A10 | Centralized identity configuration proposal | B3/B4 | Recorded |
| F153 | A10 | Side-by-side install not simultaneous desktop control | B3/B4 | Recorded |
| F154 | A10 | Identity isolation mandatory before installation | B3/B4 | Recorded |
| F155 | A11 | JSON and directories appropriate | B4/B9 | Recorded |
| F156 | A11 | Recovery may overwrite damaged originals | B4/B9 | Recorded |
| F157 | A11 | Direct non-atomic JSON writes | B4/B9 | Recorded |
| F158 | A11 | Settings mutation outside persistence lock | B4/B9 | Recorded |
| F159 | A11 | No independent schema migration framework identified | B4/B9 | Recorded |
| F160 | A11 | Separate content and customization positive | B4/B9 | Recorded |
| F161 | A11 | Portable and external references supported | B4/B9 | Recorded |
| F162 | A11 | Monitor customization uses numerical indices | B4/B9 | Recorded |
| F163 | A11 | Duplicated customization path logic | B4/B9 | Recorded |
| F164 | A11 | Archive extraction containment validation missing in examined helper | B4/B9 | Recorded |
| F165 | A11 | Archive resource limits not detected | B4/B9 | Recorded |
| F166 | A11 | Portable metadata containment not explicit | B4/B9 | Recorded |
| F167 | A11 | Installation not fully staged | B4/B9 | Recorded |
| F168 | A11 | Existing relocation deletes original managed directories | B4/B9 | Recorded |
| F169 | A11 | Saved layouts require path rebasing | B4/B9 | Recorded |
| F170 | A11 | Gallery credentials use DPAPI | B4/B9 | Recorded |
| F171 | A11 | Credential entropy tied to mutex identity | B4/B9 | Recorded |
| F172 | A11 | Credential storage failures suppressed | B4/B9 | Recorded |
| F173 | A11 | Gallery cache custom hash/direct writes | B4/B9 | Recorded |
| F174 | A11 | Non-destructive import feasible | B4/B9 | Recorded |
| F175 | A11 | Storage broadly automatable | B4/B9 | Recorded |
| F176 | A12 | Core unobserved task logging disabled | B8/B12 | Recorded |
| F177 | A12 | Exception source context discarded | B8/B12 | Recorded |
| F178 | A12 | Hardware counter failure can bypass sample delay | B8/B12 | Recorded |
| F179 | A12 | Monitoring background loop unawaitable | B8/B12 | Recorded |
| F180 | A12 | Disposed cancellation source may remain referenced | B8/B12 | Recorded |
| F181 | A12 | Repeated GPU counter enumeration/acquisition | B8/B12 | Recorded |
| F182 | A12 | Unselected GPU counters not explicitly disposed | B8/B12 | Recorded |
| F183 | A12 | Audio capture may retain disposed instance | B8/B12 | Recorded |
| F184 | A12 | Audio endpoint callback may restart stopped capture | B8/B12 | Recorded |
| F185 | A12 | Audio device enumerator lacks explicit disposal | B8/B12 | Recorded |
| F186 | A12 | Repeated audio buffer allocations | B8/B12 | Recorded |
| F187 | A12 | Previous media subscriptions not explicitly removed | B8/B12 | Recorded |
| F188 | A12 | Media events raised under lock | B8/B12 | Recorded |
| F189 | A12 | MiDaS per-pixel pixel collection acquisition | B8/B12 | Recorded |
| F190 | A12 | Constant inference output normalization division by zero | B8/B12 | Recorded |
| F191 | A12 | Failed model replacement may invalidate previous state | B8/B12 | Recorded |
| F192 | A12 | Model download retry command restoration commented out | B8/B12 | Recorded |
| F193 | A12 | Background service completion guarantees weak | B8/B12 | Recorded |
| F194 | A12 | Services disposed before IPC server | B8/B12 | Recorded |
| F195 | A12 | Taskbar timer/static event cleanup incomplete | B8/B12 | Recorded |
| F196 | A12 | Updater single-flight coordination absent | B8/B12 | Recorded |
| F197 | A12 | Cross-session log retention unverified | B8/B12 | Recorded |
| F198 | A12 | Diagnostic export includes unsanitized configuration | B8/B12 | Recorded |
| F199 | A12 | Gallery HTTP base address requires review | B8/B12 | Recorded |
| F200 | A12 | Many failure scenarios automatable | B8/B12 | Recorded |
| F201 | A13 | Public repository standard Windows runners available | B1/B11 | Recorded |
| F202 | A13 | Visual Studio runner label consolidation; recheck current inventory | B1/B11 | Recorded |
| F203 | A13 | Full MSBuild preferred for mixed solution | B1/B11 | Recorded |
| F204 | A13 | Inventory actual runner environment | B1/B11 | Recorded |
| F205 | A13 | Baseline commit and tree confirmed | B1/B11 | Recorded |
| F206 | A13 | Push/admin permissions reported | B1/B11 | Recorded |
| F207 | A13 | Workflow-write authorization unverified | B1/B11 | Recorded |
| F208 | A13 | Actions enablement unverified | B1/B11 | Recorded |
| F209 | A13 | Workflow diagnostics retrieval tools available | B1/B11 | Recorded |
| F210 | A13 | Separate historical and modern toolchains | B1/B11 | Recorded |
| F211 | A13 | Preserve original source on first compile attempt | B1/B11 | Recorded |
| F212 | A13 | Separate build scripts from workflows | B1/B11 | Recorded |
| F213 | A13 | Separate compilation and publishing gates | B1/B11 | Recorded |
| F214 | A13 | Explicit distribution assembly preferred | B1/B11 | Recorded |
| F215 | A13 | Inno Setup remains suitable | B1/B11 | Recorded |
| F216 | A13 | Identity/security gates before install | B1/B11 | Recorded |
| F217 | A13 | Pin workflow dependencies and external inputs | B1/B11 | Recorded |
| F218 | A13 | Record build provenance | B1/B11 | Recorded |
| F219 | A13 | Disciplined direct-commit policy | B1/B11 | Recorded |
| F220 | A13 | Hosted CI cannot prove real desktop behavior | B1/B11 | Recorded |
| F221 | A14 | Local wallpaper functionality does not inherently need backend | B3/B4/B10 | Recorded |
| F222 | A14 | Gallery authenticated requests configured to use HTTP | B3/B4/B10 | Recorded |
| F223 | A14 | Remote token exchange/refresh use same insecure base | B3/B4/B10 | Recorded |
| F224 | A14 | Externally owned OAuth registrations | B3/B4/B10 | Recorded |
| F225 | A14 | Static Google state and missing callback state validation in examined code | B3/B4/B10 | Recorded |
| F226 | A14 | PKCE not detected | B3/B4/B10 | Recorded |
| F227 | A14 | Loopback callback design positive | B3/B4/B10 | Recorded |
| F228 | A14 | Authentication wait lacks timeout/cancellation | B3/B4/B10 | Recorded |
| F229 | A14 | MainViewModel auto-initializes Gallery | B3/B4/B10 | Recorded |
| F230 | A14 | Token refresh and HTTP ownership need improvement | B3/B4/B10 | Recorded |
| F231 | A14 | Gallery download errors inconsistently propagated | B3/B4/B10 | Recorded |
| F232 | A14 | WebView2 local mapping permissive cross-origin access | B3/B4/B10 | Recorded |
| F233 | A14 | Navigation and external URI scheme policy incomplete | B3/B4/B10 | Recorded |
| F234 | A14 | Explicit browser permission handler not detected | B3/B4/B10 | Recorded |
| F235 | A14 | Wallpaper JS can receive potentially sensitive local data | B3/B4/B10 | Recorded |
| F236 | A14 | WebView2 private reflection scaling workaround | B3/B4/B10 | Recorded |
| F237 | A14 | Streaming platforms externally dependent | B3/B4/B10 | Recorded |
| F238 | A14 | Strengthen Shadertoy hostname validation | B3/B4/B10 | Recorded |
| F239 | A14 | Depth inference local | B3/B4/B10 | Recorded |
| F240 | A14 | Privacy policy predates online features | B3/B4/B10 | Recorded |
| F241 | A14 | Gallery optional subsystem opportunity | B3/B4/B10 | Recorded |
| F242 | A14 | Local-first feasible without backend | B3/B4/B10 | Recorded |
| F243 | A14 | Gallery live service/TLS behavior unverified | B3/B4/B10 | Recorded |
| F244 | A15 | No dedicated automated test infrastructure | B2/B11 | Recorded |
| F245 | A15 | Existing interfaces provide test seams | B2/B11 | Recorded |
| F246 | A15 | Core direct native calls/concrete message windows | B2/B11 | Recorded |
| F247 | A15 | Settings hardcoded paths and constructor file operations | B2/B11 | Recorded |
| F248 | A15 | Schema supports fewer controls than runtime | B2/B11 | Recorded |
| F249 | A15 | Bundled mpv properties inconsistent with schema | B2/B11 | Recorded |
| F250 | A15 | Slider schema/runtime defaults differ | B2/B11 | Recorded |
| F251 | A15 | DisplayMonitor equality null handling defect | B2/B11 | Recorded |
| F252 | A15 | DisplayMonitor equality/hash consistency concern | B2/B11 | Recorded |
| F253 | A15 | MSTest/MTP proposed | B2/B11 | Recorded |
| F254 | A15 | Characterization tests protect compatibility | B2/B11 | Recorded |
| F255 | A15 | Synthetic player executable supports lifecycle tests | B2/B11 | Recorded |
| F256 | A15 | HTTP client factory enables controlled tests | B2/B11 | Recorded |
| F257 | A15 | Named-pipe integration tests feasible | B2/B11 | Recorded |
| F258 | A15 | Native declaration validation partially automatable | B2/B11 | Recorded |
| F259 | A15 | Localization resource checks automatable | B2/B11 | Recorded |
| F260 | A15 | Measure performance claims | B2/B11 | Recorded |
| F261 | A15 | Long-running soak tests needed | B2/B11 | Recorded |
| F262 | A15 | Risk-based coverage policy | B2/B11 | Recorded |
| F263 | A15 | Interactive desktop acceptance required | B2/B11 | Recorded |
| F264 | A15 | Diagnostic export can reduce troubleshooting | B2/B11 | Recorded |

## B5 superseding evidence (2026-12-13)

See [B5 closure](../implementation/B05-modern-runtime.md): F022 stale ControlPanel project path corrected; F049/F058 Windows App SDK 2.7.2 and default resources verified at compilation, with no PRI263 warnings. Interactive resources remain B11. F059/F060 ongoing security/native review: Workloads ARM64 companion attributed to the x64 package payload, still blocked pending actual dependency closure and distribution review. F020, F023, F025–F046 and shared/package convergence remain applicable where not explicitly resolved. Historical records above remain unchanged.

## B6 superseding evidence (2026-12-13)

See [B6 closure](../implementation/B06-legacy-executables.md): F018 VLC x64 mapping and native output corrected and verified; F043 coordinated modern CefSharp packages verified, subprocess .NET 11 runtime policy verified at build output only; F044 last legacy executable consumer migrated, Common.Services net472 retirement pending B7.1. F021 legacy startup/DPI/assembly/settings handling migrated with original source/metadata preserved except explicit DPI and delegate corrections; actual UI/runtime behavior remains acceptance work. F035/F036 legacy compilation and obsolete System.Deployment references addressed in migrated projects. F045 runtime launch semantics, F065/F066 external prerequisites and optional renderer selection remain open. Historical records above remain unchanged.

## B7.1 superseding evidence (2026-12-13)

F044 resolved at project/restore/build level; Common.Services net472 retired, no maintained Framework targets remain. F027/F028/F031/F032: verified current project references require Grpc.Client first, then Common, then Models to avoid a .NET Standard consumer depending on a .NET 11 library. See [B7](../implementation/B07-shared-convergence.md). Native gRPC removal and runtime acceptance remain open.

B7.3b superseding evidence: F051/F052/F095 legacy native gRPC package and output removal verified across all production and contract graphs/outputs; retained managed API, named-pipe implementation and five schema contracts. Actual IPC remains B8/B11 acceptance. F054 four NU1510-identified framework-provided package references now candidate for removal; security pins remain pending separate review. See [B7](../implementation/B07-shared-convergence.md).

B7.4a superseding evidence: F054 four framework-provided references removed, no corresponding production or contract package identities or NU1510 warnings. Remaining exact security pins preserved pending separate restore experiment. B7.4b1 addresses the confirmed WebView2/WindowsBase assembly conflict without warning suppression; verification pending. See [B7](../implementation/B07-shared-convergence.md).

B7.4b1 superseding evidence: WebView2 unused WPF wrapper removed and WindowsBase MSB3277 conflict eliminated without suppression; actual rendering remains B11. F054/F060: two historical security pins candidate for retirement only under a stricter full absence gate and continued advisory audit; see [B7](../implementation/B07-shared-convergence.md). Verification pending.

B7.4b2 first candidate failed the intended absence gate because WinUI still explicitly referenced System.Private.Uri [4.3.2]; no vulnerable resolution observed, no contract execution. Corrected missed declaration; gate retained. See [B7](../implementation/B07-shared-convergence.md) for exact evidence and pending verification.

B7.4b2 superseding evidence: F054/F060 both historical security-pin identities absent in all verified restore graphs and full tests/security gates passed. Central production package management candidate preserves exact pre-refactor version expressions and requires graph fingerprint equality. See [B7](../implementation/B07-shared-convergence.md).

B7.5a/b1 superseding evidence: central production package versions verified without changes to 27 restore graphs; all 18 original NuGet-generated locks verified, exact-byte transfer succeeded. B7.5b2 commits original blobs and requires locked restores; CI pending. See [B7](../implementation/B07-shared-convergence.md).

## B7 consolidated superseding evidence

F025–F034, F051/F052/F054/F055/F060/F095: all 17 production projects now .NET 11, native gRPC transport eliminated, six retired package identities absent, central production package versions and 18 authentic tracked lock files verified under locked restores, 247 contracts passed. See [B7 closure](../implementation/B07-shared-convergence.md). No blanket closure of remaining package upgrade, provenance, deployment graph or runtime findings. F094–F134 and F176–F200 revalidate selectively in [B8](../implementation/B08-process-reliability.md), including prior B3 owned-handle fixes; no assertion all historical defects still exist.


B8.1a superseding evidence for F115: WMF window readiness now bounded, eleven linked readiness tests passed (258 total) at f132553, run 49105046522. VLC migration candidate follows; CefSharp/WebView2 and runtime behavior remain open. See [B8](../implementation/B08-process-reliability.md).

B8.1b superseding evidence for F115: VLC bounded readiness candidate verified with 258 contracts at 03b7f6d, run 49105702397. CefSharp paired-handle candidate follows; WebView2 and actual runtime behavior remain open.

B8.1c superseding evidence for F115: CefSharp bounded paired-handle readiness verified with 262 contracts at 489d5ac, run 49106695572. WebView2 migration candidate follows; actual renderer and desktop behavior remain open.

B8.1d superseding evidence for F115: all four managed player readiness migrations verified at source/build/contract level, 262 contracts at 5c79b1d, run 49107222690. B8.1e addresses separate native/external window-wait issue; actual runtime acceptance remains open.

B8.1e superseding evidence for F115: all four managed startup migrations and the separate native/external window-wait helper verified at source/build/contract level (271 contracts at 0b22b19, run 49107855600). B8.2a addresses F116/F133/F134 with a retained-handle shutdown foundation; production call-site integration and runtime acceptance remain open.

B8.2a superseding evidence for F116/F133/F134: retained-handle shutdown foundation verified at c6ab869, run 49108963554 (279 contracts); LibVLC candidate integrates first graceful path. Other players, Core async removal and actual runtime remain open.

B8.2b superseding evidence for F116/F133/F134: LibVLC retained-handle shutdown and bounded close-delivery primitive verified at source/build/contract scope at 36060ea, run 49109689932 (283 contracts). WebView2 candidate follows; native renderer behavior and Core async removal remain open.

B8.2c superseding evidence for F116/F133/F134: WebView2 retained-handle shutdown integration compiled and 283 contracts passed at 64cbe20, run 49110324762. WMF candidate follows; renderer shutdown and Core async removal remain open.

B8.2d superseding evidence for F116/F133/F134: WMF retained-handle shutdown integration compiled and 283 contracts passed at fad5c94, run 49110907456. CefSharp immediate-stop migration candidate follows; historical CEF multi-instance shutdown behavior and native acceptance remain open.

B8.2e superseding evidence for F116/F133/F134: CefSharp immediate retained-handle shutdown integration compiled and 283 contracts passed at 929dc05, run 49111664590; mpv candidate follows. CEF historical native behavior, remaining player and Core lifecycle acceptance stay open.

B8.2f superseding evidence for F116/F133/F134: mpv retained-handle shutdown integration and bounded quit-pipe contracts verified at source/build/contract scope at 97bddcc, run 49112249021 (286 contracts). Standalone VLC candidate follows; actual renderer shutdown, ordinary IPC and Core lifecycle remain open.

B8.2g superseding evidence for F116/F133/F134: standalone VLC retained-handle shutdown integration compiled and all 286 contracts passed at 20a07fe, run 49116096290. ExtPrograms candidate follows; Core asynchronous removal, lifecycle consolidation and native acceptance remain open.

B8.2h superseding evidence for F116/F133/F134: all seven process-backed shutdown migrations compiled and 286 contracts passed at a98e286, run 49117924412. B8.2i candidate addresses shared launch/cleanup boundary; Core async removal and actual native acceptance remain open.

B8.2i superseding evidence for F116/F133/F134: cross-player launch and failed-start protection verified at e017097, run 49118814909 (293 contracts). B8.2j candidate addresses pending output subscription cleanup and bounded screenshot response waits; explicit resource and native acceptance remain open.

B8.2j superseding evidence for F116/F133/F134: bounded screenshot/output request contracts verified at 04fb372, run 49128009443 (300 contracts). B8.2k candidate addresses confirmed exit observation and native startup cancellation resources; actual renderer and Core asynchronous acceptance remain open.

B8.2k superseding evidence for F116/F133/F134: confirmed exit observation and native startup cancellation contracts verified at fe10776, run 49128798931 (305 contracts). B8.2l candidate explicitly owns redirected stdin; blocked write cancellation, native acceptance and Core async removal remain open.

B8.2 closure superseding evidence for F116/F133/F134: all seven retained-handle shutdown migrations and shared lifecycle contracts verified through 20efd5e, run 49130791715 (311 contracts); remaining Core removal/IPC/native acceptance deferred to B8.3/B8.4/B11. B8.3a candidate addresses F129 by awaiting reset restoration inside existing gate; F112/F113/F114 and native acceptance remain open.

B8.3a superseding evidence for F129: awaited reset under existing mutation gate verified at 5b8e3e1, run 49131777403 (316 contracts). B8.3b candidate addresses F113/F114 by staging attached candidates and rollback; broader mutation serialization F112, event ordering and native acceptance remain open.

B8.3b verification follow-up: initial 8df7ca1 has no associated Actions runs/checks; three extra characterization contracts require 326 total, no production changes. F113/F114 remain unverified; do not progress to activation callback changes without successful cumulative CI.

B8.3b superseding evidence for F113/F114: staged attachment and rollback compiled and ten linked contracts passed (326 total) at 4829ba4, manual run 49214278027. B8.3c candidate gates successful Loaded on committed attachment; F112, removal serialization and real desktop acceptance remain open.

B8.3c superseding evidence for F113/F114: commit-gated activation compiled and seven linked tests passed at 2d5b572, run 49215132849 (333 contracts). B8.3d.1 candidate begins awaited process-backed rollback; F112 and active removal, IPC and native acceptance remain open.

B8.3d.1 superseding evidence: awaited staged rollback and worker bridge verified at 71e9550, run 49216278597 (338 contracts). B8.3d.2 candidate addresses F112/F116 by migrating active removal and awaited callers; display-change, shutdown boundaries and native acceptance remain open.

B8.3d.2 superseding evidence for F112/F116: awaited active removal compiled and five linked contracts passed at e54829c, run 49217382096 (343 contracts). B8.3d.3 candidate extends gate coverage to display cleanup and reconnect/startup restoration, preserves failed restore intents. Direct collection readers, shutdown, settings/callback ordering and native acceptance remain open.

B8.3d.3 initial candidate 3470ad0 failed test compilation (CS1061, named tuple inference) at run 49218439854; production build succeeded. Test-only correction pending cumulative verification, 348 contracts still required. F112 and native acceptance remain open.

B8.3d.3 superseding evidence: awaited display cleanup and restore intent handling verified at 3c07424, run 49219239006 (348 contracts). B8.3e.1 candidate replaces live collection exposure with stable snapshots; individual object lifetime and native mutation/shutdown ordering remain open.

B8.3e.1 verified membership snapshot evidence at 1684c9e, run 49220122443 (353 contracts). B8.3e.2 candidate serializes WorkerW/Explorer/session recovery, without native acceptance or hook rebinding claim. F112/F129 remaining lifecycle and B10/B11 native gates open.

B8.3e.2 shell recovery verified at 427f674, run 49222667141 (357 contracts). B8.3e.3 candidate serializes final activation side effects against ordinary desktop mutations; process-exit refresh, shutdown coordination and native acceptance remain open.

B8.3e.3 final activation verification at d626cb0, run 49223664046 (361 contracts). B8.3e.4 candidate serializes natural exit refresh and guards shutdown admission; application-level drain, native acceptance and individual IPC lifetime remain open.

B8.3e.4 verified exit/admission at c3ec0d9, run 49225454510 (366 contracts). B8.3e.5 candidate introduces asynchronous desktop drain and dispatcher-owned application quit, retaining watchdog fallback and no native acceptance claim.

B8.3e.5 asynchronous application shutdown verified at afdca74, run 49226887101 (372 contracts); B8.3 source/contract checkpoint complete. B8.4a candidate adds finite command RPC caller waits, no automatic retries or claim of actual server-side cancellation; remaining IPC, background lifecycle and native acceptance open.

B8.4a bounded command wait verified at 7b8cfac, run 49228289751 (377 contracts). B8.4b candidate applies the shared typed wait to settings RPCs without changes to settings mappings or interfaces; actual named-pipe transport, server cancellation, subscriptions and native acceptance remain open.

B8.4b typed settings waits verified at f3de983, run 49229567839 (380 contracts). B8.4c candidate bounds display reads and stages coherent client-side membership snapshots; subscription lifecycle, desktop RPC and native transport acceptance remain open.

B8.4c bounded display reads and staged snapshots verified at 4fe605c, run 49230353007 (384 contracts). B8.4d.1 candidate bounds nine non-interactive desktop unary RPCs; interactive edit/create, finite wallpaper enumeration, subscriptions and native transport remain open.

B8.4d.1 non-interactive desktop unary RPCs verified at 28eec0e, run 49231418800 (387 contracts). B8.4d.2 candidate bounds finite enumeration, preserves stable client membership on failure and returns explicit server stream failure rather than silent partial success. Subscription, interactive lifecycle and actual transport remain open.

B8.4d.2 finite wallpaper enumeration and snapshots verified at 4fcc23a, run 49232264752 (393 contracts). B8.4e.1 candidate introduces sequential display subscription reconnection after EOF or failure, with resync and cancellation-aware delay; bounded disposal, desktop subscriptions, server event lifetime and actual transport remain open.

B8.4e.1 display reconnection verified at 0dcf2a3, run 49233147182 (398 contracts). B8.4e.2 candidate removes synchronous display worker join, defers resource disposal and cancels in-flight refresh waits; actual transport and admitted callback completion remain open.

B8.4e.2 display cancellation and non-joining stop verified at c7ccde5, run 49234051725 (404 contracts). B8.4e.3 candidate migrates wallpaper change/error streams to independent reconnect attempts and shared non-joining lifetime, with cancellation of finite refresh waits. Server delivery, interactive ownership and actual transport remain open.

B8.4e.3 wallpaper reconnect and cancellation verified at 4995b0f, run 49235348289 (410 contracts). B8.4f.1 candidate removes per-write handler registration gaps for server display/wallpaper invalidations with a bounded coalescing queue and post-registration initial signal. Error delivery, global server admission/drain and actual transport remain open.

B8.4f.1 server change stream ownership verified at ee8f5dd, run 49236348408 (415 contracts). B8.4f.2 candidate replaces per-write error handler gaps with bounded FIFO and explicit overflow failure; no guaranteed replay or actual transport acceptance. Global admission/drain and interactive ownership remain open.

B8.4f.2 server error stream verified at a8588d3, run 49237249796 (421 contracts). B8.4g.1 candidate serializes interactive create/edit ownership, checks cancellation between preparation stages and isolates cleanup failures. Active dialog cancellation, native player exit proof, global RPC admission/drain and actual transport remain open.

B8.4g.1 exclusive interactive session verified at e9a5507, run 49238316941 (427 contracts). B8.4g.2 candidate posts request cancellation to preview dispatcher and preserves admitted save/commit. Client lifetime, global admission/drain and native transport/UI acceptance remain open.

B8.4g.2 preview cancellation policy verified at 3323209, run 49239494765 (434 contracts). B8.4g.3 candidate owns interactive client calls through response/disposal and cancels waits during client stop without an arbitrary deadline or retry. Actual transport, global server admission/drain and native acceptance remain open.

B8.4g.3 interactive client lifetime verified at b22d5f0, run 49240598297 (440 contracts). B8.4h.1 candidate gates all generated RPC handlers and drains admitted calls before desktop cleanup, with cooperative shutdown cancellation and existing bounded application fallback. Detached work and actual transport/native acceptance remain open.

B8.4h.1 server-wide RPC admission/drain verified at 117bf12, run 49252444650 (447 contracts). B8.4i.1 candidate adds actual Windows same-user named-pipe roundtrip, cancellation, streaming and status contracts with exact test-only transport package pin. Cross-process restart, ACL/session boundaries and native acceptance remain open.

B8.4i.1 run 49254085089 at 3002a3e failed (451/452); four transport contracts passed, cancellation notification observation timed out. Locked restore/graph checks passed, B4 final gate not reached. B8.4i.1a candidate eliminates potential observation-registration disposal race while requiring actual server token cancellation and drain. Transport cancellation is still unverified.

B8.4i.1a verified at 5dad17c, run 49255610567 (452 contracts), including actual server request cancellation with revised observation. B8.4i.2 adds controlled same-endpoint replacement, idle client subscription cancellation and interactive client stop over real pipe; abrupt process loss, ACL/session and native acceptance remain open.

B8.4i.2 verified at 10e9c24, run 49256962874 (455 contracts). B8.4i.3 candidate adds absent endpoint and owned synthetic cross-process abrupt termination, explicit failure and same-channel recovery. Installed Core, ACL/session boundaries and native acceptance remain open.

B8.4i.3 verified at 80a48e0, run 49258540928 (457 contracts; all ten actual named-pipe tests). B8.4 closed at planned source/build/contract scope; real same-user cross-process abrupt termination and same-channel recovery verified for synthetic fixture. F108/F109 addressed at tested policy/transport scope; F110 cross-user/session acceptance remains open. B8.5 entry findings: screensaver transition flags are not atomic across dispatch, nested async dispatcher completion is not explicit, stop during start is discarded, partial window/input ownership cleanup needs review. B8.6 detached work/native I/O cleanup, B10/B11 installed and native acceptance remain mandatory. No release approval.

B8.5a.1 candidate replaces screensaver cross-thread transition flags with synchronized shared async completion, stop-during-start coordination and conservative failure state. Explicit dispatcher task unwrapping, fade input detachment and failure boundaries added. Window/player rollback and native UI/shutdown acceptance remain open.

B8.5a.1 verified at 096cdfd, run 49260859982 (465 contracts). B8.5b.1 candidate tracks regular screensaver windows before initialization, releases on Closed only, isolates cleanup failures and attempts automatic startup rollback. Fade ownership, preview player lifecycle, native acceptance and shutdown integration remain open.

B8.5b.1 independently verified at e2f33f2cf2c04ff369570bf624fc4fbc4ab81f8d, [run #133](https://github.com/AEnigmatrices/lively/actions/runs/49262243929), job 151558886485, artifact 16739815588 (2,183,370 bytes; SHA-256 `fb4de27e0fed9fc5b8f2d4a883ce8078f690e968c4f0001c789dd628eb5feab4`). Recomputed archive digest, all ten embedded evidence hashes and all 18 lock hashes/lengths; all locks byte-identical to verified #132. All 471 individual TRX outcomes Passed; four tracked-input/locked-restore flags, four convergence and eleven B4 checks true; unchanged graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12`, zero observed advisories, all 832 native records distribution denied. No native acceptance.

B8.5b.2 candidate: track the fade window before Show in the dispatcher-owned registry; external Closed aborts the fade wait and removes ownership. Explicit owner-controlled fade-out awaits animation completion or actual Closed, with a fade-duration-plus-five-second guard; on successful completion, Close must be confirmed by Closed. The original two-argument BlankWindow constructor retains its existing behavior for other callers. Failed startup attempts direct closure without animation, and simultaneous startup/cleanup failures preserve both exceptions. Normal fade failure propagates into coordinator rollback, which attempts direct closure of all still-owned windows; failed rollback retains cleanup admission for explicit stop. Actual animation/dispatcher/native behavior is not established by synthetic tests. Five new contract tests require 476 total; no package, lock, interface, schema or workflow changes. Next verify full CI and diagnostic artifact; then review preview player cleanup stages and shutdown integration. Release remains blocked.

B8.5b.2 independently verified at c56ba10361df1b79cb3dfd8b5f3d277c5b4556b0, [run #134](https://github.com/AEnigmatrices/lively/actions/runs/49266073683), job 151572023006, artifact 16740154782 (2,170,427 bytes; SHA-256 `6881dcada8cc96cd04fd09d3bacda27324717c836e5af70ef98ea5d95c3b8a8e`). Recomputed archive digest, ten embedded evidence hashes and all 18 lock hashes/lengths; lock bytes unchanged from #133. Four tracked-input/locked-restore flags, four convergence and eleven B4 checks true; all 476 individual TRX outcomes Passed including the five new fade closure contracts. Graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories, all 832 native records distribution denied. No native acceptance.

B8.5b.3 candidate: dispatcher-owned PreviewPlayerLifetime publishes one load task before invoking initialization, shares success/failure across duplicate calls, owns the created player before ShowAsync, and prevents load after cleanup. Ordinary preview logs/swallow errors while strict screensaver entry observes shared failure. Closing during admitted load remains refused. Cleanup attempts detach and graceful Close independently and always attempts Dispose (all reviewed player implementations use Dispose as final termination); earlier exceptions remain logged, successful disposal permits closure, failed disposal retains player and cancels closure. Retry only Dispose, not potentially stale native detach/close stages after a partial disposal; no automatic retry or proof of actual native exit. Volume/resize avoid cleanup state, resize after attachment. Seven new linked synthetic contracts require 483 tests. No dependency, lock, public interface, schema or workflow changes. Actual WPF behavior and native detachment correctness, unbounded dispatcher/native cleanup and screensaver shutdown integration remain open. Verify CI/artifact before next slice.


B8.5b.3 initial [run #135](https://github.com/AEnigmatrices/lively/actions/runs/49267636652) at 3bcd51ee218435502bda79435933ac073c4db282, job 151577409300, failed in contract-project compilation: CS1503 at PreviewPlayerLifetimeTests.cs(130,112), argument 4 cannot convert from out object to out IReadOnlyList<Exception>. The outer single-parameter lambda `_` is an ordinary named parameter and shadows the inner out discard. Production Release x64 compilation succeeded; contracts did not execute, and subsequent gates did not run. Downloaded diagnostic artifact 16739699680 (2,021,042 bytes; SHA-256 `4e2b9becbc1cfa55054b04830523a64a06801f11af1a32cd9924d48451cec592`) matched published digest. Correction renames the outer parameter and explicitly asserts the same retained player; all prior assertions, minimum 483, production code, packages, locks, workflows and release blocks remain unchanged. Replacement CI and independent artifact verification pending.


B8.5b.3 independently verified at 9f20660b76b9967cab64867c7dae1d46a83a08e4, [run #136](https://github.com/AEnigmatrices/lively/actions/runs/49268513364), job 151580397663, artifact 16742066045 (2,180,233 bytes; SHA-256 `cf9184cf568d9a5f43d8463d2e1288a3aa706152fc804335225c52015c9976f1`). Recomputed archive digest, ten embedded hashes and 18 lock hashes/lengths; all locks identical to #134. All 483 individual TRX outcomes Passed including seven new preview lifetime tests; 4 lock/restore and 4 central convergence flags, 11 B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 output files distribution denied. No native acceptance.

B8.5b.4 candidate: seal screensaver start admission immediately on application quit, signal any admitted fade, preserve wait for actual admitted initialization/rollback, reject new settings-preview admission, detach display/input subscriptions on dispatcher shutdown and join the existing stop operation. Do not initiate a new workstation lock or emit a Stopped notification when sealed; an already entered native/lock wait remains bounded only by its existing contract. Screensaver drain starts before RPC/desktop drain waits and participates in existing 30-second combined application shutdown budget; disposal requires all three operations to succeed. Timeout/failure skips service disposal and proceeds to existing application shutdown/watchdog fallback. No new public interface, package, lock, schema or workflow changes. Six new synthetic contracts require 489 total. Settings-preview native child window lifetime, synchronous native calls, interactive WPF/shutdown acceptance and B8.5c UI process lifecycle remain open. Verify CI and artifact before proceeding.


B8.5b.4 initial [run #137](https://github.com/AEnigmatrices/lively/actions/runs/49269761549) at a82d963307587abd3609ec4d6c4becfc4a0055f3, job 151584689271: production and contract compilation succeeded; 488/489 individual TRX outcomes Passed, one Failed, zero skipped. Downloaded artifact 16741627735 (2,126,058 bytes; SHA-256 `dbc0bee48c6bed88bc5bc4143837306e98124dc47dffb3a74af464397498e252`) matched published digest. Failing contract FailedScreensaverDrainDoesNotSkipDesktopOrDisposeServices at line 189 reported CollectionAssert.AreEqual different element count. Source review found pre-existing duplicate reporting: the catch reported the combined fault, then ObserveAsync immediately re-reported that same completed fault. Correction reports an already observed combined fault once, aggregates multiple underlying faults rather than dropping them, and observes late failures after timeout (including completion races). Original failed assertion unchanged; two new contracts require 491 tests covering simultaneous faults and late fault observation. No changes to admission, drain order, budget, disposal eligibility, watchdog fallback, packages, locks, schemas or workflows. Subsequent gates did not execute on failed run; replacement CI and independent verification pending. No release approval.


B8.5b.4 independently verified at 7d23f6ba2869554bc97859fd2f495472b46c2b8f, [run #138](https://github.com/AEnigmatrices/lively/actions/runs/49271224070), job 151589687556, artifact 16741404446 (2,187,679 bytes; SHA-256 `2b2be028f9177625c7ccd1081e6a96d920464b61680f6208a2e42e6e22106421`). Recomputed archive digest, ten embedded evidence hashes and all 18 lock hashes/lengths; lock bytes unchanged from #136. All 491 individual TRX outcomes Passed including all eight shutdown-related contracts. Four tracked-input/locked-restore flags, four central convergence and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native output records distribution denied. No native acceptance.

B8.5b.5 candidate: settings preview windows are tracked separately before Show and released only on managed Closed. Initialization errors trigger existing registry rollback; failed GetClientRect or SetWindowPos now produces a logged failure instead of leaving an untracked preview. Preserve existing native parent/style calls and class gate; native SetParent success semantics, parent destruction and HWND identity/lifetime remain B10/B11 acceptance questions, not verified by synthetic contracts. Normal full-screen stop leaves settings previews alone. Application shutdown attempts settings-preview closure before awaiting full-screen drain and preserves failures from either; input subscription removal runs even on a failed full-screen drain. Three linked synthetic tests require 494 total. No dependencies, locks, public interfaces, schema or workflow changes. Verify full CI/artifact, then consolidate B8.5b at source/build/contract scope and proceed to B8.5c RunnerService. No release approval.


B8.5b.5 independently verified at 48aaf7d1128c00b752e898786aa065cc1a100c46, [run #139](https://github.com/AEnigmatrices/lively/actions/runs/49342741797), job 151842224132, artifact 16785347516 (2,151,217 bytes; SHA-256 `0391ec3d46e93a157ab97381da25d9ee25660bb8735429c7f104b31dc876e986`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #138 (identical). All 494 individual TRX outcomes Passed including three settings-preview tests; four lock/restore flags, four central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories, 832 native records with zero approved. B8.5a/b closed at planned source/build/contract scope, not native acceptance. Native child parenting/parent destruction, WPF interactive behavior and bounded synchronous interop remain B10/B11 acceptance work.

B8.5c.1 candidate: replace RunnerService synchronous main UI standard-input writes with a per-owned-process FIFO, 32 pending commands plus at most one admitted write, single worker and existing PlayerInputStream writer lifetime. UI command strings and IRunnerService signatures unchanged. Acceptance now means queued, not delivered; full/sealed queue rejection logged. Stop seals admission/discards queued commands (logged), an admitted write may finish; after confirmed process exit seal/release the actual writer without waiting for a blocked write. Write fault logs uncertain delivery and discards queued work; never replay into replacement UI. Main process registration and stop/exit ownership gates unchanged; native launch, window placement, graceful/forced exit waits, watchdog calls, failure recovery and application shutdown drain remain later B8.5c slices. No task per command, no promise to interrupt a native pipe write. Four linked synthetic contracts require 498 total. No dependencies, lock, public interface, schema or workflow changes; CI/artifact pending; release remains blocked.


B8.5c.1 independently verified at f50369c7c1f00e9fc12ca58587972db639410aea, [run #140](https://github.com/AEnigmatrices/lively/actions/runs/49344425621), job 151848229905, artifact 16788376135 (2,199,344 bytes; SHA-256 `b2b86212505c58d34c89c1cb42bdf9d283361aa21b2d7741677aeb30b90a23fd`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #139 (identical). All 498 individual TRX outcomes Passed including four UI command queue contracts; four lock/restore flags, four central convergence, 19 isolation, 15 acquisition and eleven B4 checks true. Graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; all 832 native output records distribution denied. No native acceptance.

B8.5c.2 candidate: schedule saved-position restoration on Core dispatcher after launch; sample input idle with zero timeout and refresh handle under the existing ownership gate, then yield between samples outside the gate using one five-second elapsed budget and 25ms maximum delay. Final sample preserves best-effort placement if idle never observed. Check actual main process reference, owned membership, stop retirement, exit and HWND PID before native placement; do not touch replacement/retired process. Preserve first-launch behavior and disconnected-monitor fallback. Invalid/failed rectangle capture no longer overwrites last valid bounds. Readiness wait no longer blocks ShowUI/RestartUI for five seconds; native sampling/placement remains synchronous and cannot be guaranteed bounded, and actual window identity and interactive behavior remain acceptance work. Four synthetic polling-policy contracts require 502 tests. Native process launch, stop waits, watchdog handling and application shutdown drain remain follow-up; no packages, locks, public interfaces, schemas or workflows changed. CI/artifact pending; release blocked.


B8.5c.2 independently verified at 912ac7002a00a1be0ab94bd47ed208d57a1986c8, [run #141](https://github.com/AEnigmatrices/lively/actions/runs/49346404605), job 151855331776, artifact 16789123125 (2,142,265 bytes; SHA-256 `4898d546e5e6ee259230578a02a5b1e7d89a36eb0633dee81ad49835f1137ddf`). Recomputed archive digest, ten evidence hashes, 18 lock hashes/lengths and compared lock bytes to #140 (identical). All 502 individual TRX outcomes Passed including four window restore contracts; four lock/restore flags, four central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories; all 832 native records distribution denied. No native acceptance.

B8.5c.3 candidate: keep synchronous CloseUI/RestartUI completion semantics, but reserve the main transition under uiGate and execute geometry capture/stop waits outside it. Retire restoration and command admission before releasing gate. Concurrent requests share completion; close before replacement decision suppresses restart, duplicate restart does not schedule another replacement. Existing main remains owned until confirmed exit; Exited callback defers release during reservation; failed stop rechecks actual exit before release, no replacement on unconfirmed exit. HwndUI reports zero and show/customize/busy/save operations are refused during main transition. Disposal seals admission, joins main transition outside gate, then uses existing synchronous fallback for remaining children. Graceful native error permits forced fallback; recheck exit before kill. Preserve original graceful waits (500/3500 ms) and 2000 ms forced wait. Four linked synthetic reservation contracts require 506 tests. This removes main stop wait from ownership lock but does not yet make the public caller nonblocking; native process waits, launch/registration rollback, synchronous fallback, watchdog calls, actual native process identity and full asynchronous application shutdown drain remain follow-up. No public interface, protocol, package, lock or workflow changes. CI/artifact pending; release blocked.


B8.5c.3 independently verified at fa1e6c0c8448dba95c2686bc0f0c1234e2cc4822, [run #142](https://github.com/AEnigmatrices/lively/actions/runs/49348066391), job 151861358890, artifact 16789311794 (2,170,860 bytes; SHA-256 `822cd1e15fadf74ad5f492194bca8d540d4082ffb66bc7eb123800f9527db522`). Recomputed archive digest, ten evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #141 (identical). All 506 individual TRX outcomes Passed including four transition tests; four lock/restore flags, four convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories, all 832 native records distribution denied. No native acceptance.

B8.5c.4 candidate: atomically seal RunnerService admission at QuitApp without waiting on uiGate; in shutdown start one shared worker task, retire window restoration/commands under gate and join any admitted main transition outside it. Reserve snapshot of all remaining main/widget children against Exited callbacks, attempt force-stop outside gate and release only on confirmed exit under gate, retain failures and continue remaining children. Failed cleanup prevents dependency disposal; existing watchdog fallback retained. UI drain participates in existing 30-second combined application shutdown budget alongside screensaver, RPC/desktop and transport; successful normal provider disposal sees the completed task rather than repeating process waits. Direct disposal remains synchronous fallback. Seven synthetic contracts require 513 tests. Native launch and registration rollback, main close/restart callers, per-child watchdog exchange, native window calls, blocked pipe writer release, and interactive acceptance still require review; worker offloading does not guarantee native operation completion. No public interface, package, lock, schema or workflow changes. CI/artifact pending; release blocked.


B8.5c.4 independently verified at e0d330e41dbf763cfc9e43b9dadcbf9a3c8a4c82, [run #143](https://github.com/AEnigmatrices/lively/actions/runs/49349666999), job 151867114682, artifact 16789636066 (2,178,525 bytes; SHA-256 `a61f5ffe1098693d65f0ad3975982e6fbb50f6ffc6df80bd69887bc4e726eded`). Recomputed archive digest, ten evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #142 (identical). All 513 individual TRX outcomes Passed including seven UI shutdown contracts; four lock/restore flags, all central convergence and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native records distribution denied. No native acceptance.

B8.5c.5 candidate: prevent reentrant release of one owned UI child by claiming before HasExited and watchdog unregister; retain membership on failed unregister and allow retry. Queue Exited cleanup to a worker so synchronous Process exit notification cannot dispose an object from inside HasExited/EnableRaisingEvents. Existing transition/drain reservations still prevent premature release. Subscribe before watchdog registration, enable events on retained launch rollback failure when possible; log event enable failure without dropping ownership. Queue launch-error dialog on dispatcher rather than entering a modal loop under uiGate; suppress queued dialog if shutdown sealed. Two new Windows synthetic-child contracts require 515 tests and test registry release/retry, not actual WinUI event delivery. Native launch/registration and rollback still execute synchronously under gate; normal close/restart remains synchronous at public callers; no claim of bounded native calls or interactive acceptance. No dependencies, public interfaces, schemas, locks or workflows changed. Verify CI/artifact before further lifecycle review; release remains blocked.


B8.5c.5 independently verified at final formatting-corrected 995eac1049930e92721625c3f2c7e8379123bc0c, [run #145](https://github.com/AEnigmatrices/lively/actions/runs/49351176680), job 151872576787, artifact 16789507068 (2,178,081 bytes; SHA-256 `8fdd9a974db061b53a337e36546f1a9ae962b2ca42facf9718cf9deb1ab33cc7`). Recomputed archive digest, all ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #143 (identical). All 515 individual TRX outcomes Passed including ReentrantUiReleaseDoesNotUnregisterTwice and UiUnregisterFailureRetainsOwnershipForRetry. Four lock/restore flags, all central convergence and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories, all 832 native records distribution denied. No native acceptance.

B8.5c.6 candidate: publish shared main UI transition completion under existing ownership gate, retire command/restoration admission and schedule only one worker for the admitted stop/restart (including restart when no main process exists). Joiners receive the existing task; close suppresses pending replacement, shutdown seal prevents replacement, no caller cancellation abandons admitted cleanup. Existing IRunnerService synchronous methods wait on that shared task for compatibility; CommandsServer CloseUI/RestartUI/RestartUIWithArgs, settings restart and CLI close now await owned runner completion without synchronously waiting for native exit. Save settings before restart and release settingsWriteLock before awaiting; concurrent settings mutation/serialization itself is a B9 question. No RPC schema change, no automatic retry. Alternative IRunnerService implementations retain worker fallback. Two synthetic worker reservation contracts require 517 total. Native launch/registration and rollback still execute under uiGate and can delay admission; native waits not guaranteed interruptible, actual WinUI/desktop behavior remains B10/B11 acceptance. The plan is to consolidate B8.5 after verification, explicitly recording residual native limitations rather than claiming fully nonblocking interop. No dependencies, package locks, public interfaces or workflows changed. Release remains blocked.


B8.5c.6 independently verified at d1c3aa944145413bb562b145bb5c55b725c4b40a, [run #146](https://github.com/AEnigmatrices/lively/actions/runs/49352683242), job 151877962758, artifact 16789598242 (2,167,093 bytes; SHA-256 `d10c8c368083e0bb642868aa30ba8a165eea00a7ada5f9425c36b194f935aa56`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #145 (identical). All 517 individual TRX outcomes Passed including AdmittedWorkerRunsOnceAndJoinersShareCompletion and WorkerCompletionAllowsNewTransitionAfterRetirement; four lock/restore flags, all central convergence and eleven B4 checks true. Graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories, all 832 native output records distribution denied.

B8.5 closure: 457 to 517 contracts (+60). Screensaver start/stop dispatch, staged/fade/preview ownership and rollback, shutdown admission and UI command queue/window restoration/main transitions/exit release/failed launch observation/drain verified at planned source/build/contract scope. Keep residual synchronous native launch/watchdog registration/rollback and window calls, already-admitted pipe writes and native I/O cancellation limits explicit; B8.6 service/timer lifetimes and B10/B11 actual Windows integration/interactive acceptance remain mandatory. No release approval or performance claim. Stage B still 7/12 complete until B8.6 and B8 consolidation.

B8.6a.1 candidate: replace WinDesktopCore 30-second System.Timers.Timer async-void idle callback with a serial owned PeriodicTimer consumer using injectable TimeProvider. One worker spans stop/reconfiguration; retired timers are disposed and previous sample eligibility is rechecked after media wait and before screensaver start. Missed ticks coalesce, changed idle threshold creates a new generation, unchanged start is idempotent, stop does not abort already-admitted screensaver startup. Exclusive mode refuses idle scheduling. Desktop stop seals admission, normal asynchronous desktop shutdown joins actual idle work before dependency disposal, direct Dispose remains non-waiting fallback. Native idle/media/audio callbacks retain existing behavior, including SMTC timeout/fallback; cannot guarantee native cancellation or absence of already-admitted startup. Playback DispatcherTimer remains dispatcher-affine. Four controlled TimeProvider timer-source contracts exercise actual framework PeriodicTimer (no sleeps, not general FakeTimeProvider); 521 total required. Test-only Microsoft.Extensions.TimeProvider.Testing package deferred until explicit version/license/lock/graph evaluation, not rejected. Next review watchdog recovery, playback/session sources, detached work and writer cleanup before B8 closure. No dependencies, locks, public interfaces, schemas or workflows changed. CI/artifact pending; release blocked.


B8.6a.1 independently verified at 04027fe31bb6eb26c8f194a68fe926db2ef3b634, [run #147](https://github.com/AEnigmatrices/lively/actions/runs/49354377605), job 151884085364, artifact 16789863960 (2,179,374 bytes; SHA-256 `a8e83469354bd3a3185b31d860ec871629e1d1574ad5cbfce2b5c2b3f8853e99`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #146 (identical). All 521 individual TRX outcomes Passed including all four periodic scheduling contracts. Four lock/restore flags, central convergence and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories, all 832 native records distribution denied.

B8.6a.2 candidate: reuse PeriodicWorkLoop<bool> for watchdog five-second recovery. Schedule from first registration without resetting interval for subsequent successful adds; stop when last handle removed, cleared or pruned during replay. Recovery retains nonblocking Monitor.TryEnter and rechecks eligibility under watchdog gate; no queued overlapping callbacks. At QuitApp seal only autonomous recovery without acquiring watchdog gate, await admitted recovery as another participant in existing 30-second shutdown budget. Explicit registration, removal and Start remain available to admitted work; remote watchdog remains running and its independent handles are not cleared by this change. If recovery is sealed and watchdog subsequently fails, autonomous restart is not attempted; actual fallback depends on a healthy watchdog or explicit recovery, not guaranteed after failure. Direct Dispose seals admission and serializes cleanup with the existing gate; normal shutdown joins recovery before disposal. Four deterministic scheduler contracts and two application shutdown contracts require 527 total. Native process startup, per-registration exchange, and synchronous ownership gate contention retain their existing limits; no claims of bounded native operation or installed acceptance. No dependencies, locks, public interfaces, schemas or workflows changed. Review playback/session lifetimes and remaining detached work next. CI/artifact pending; release blocked.


B8.6a.2 independently verified at e0d13da4342694d94334375aa385f7af69d05aed, [run #148](https://github.com/AEnigmatrices/lively/actions/runs/49355987348), job 151889804798, artifact 16792842670 (2,171,955 bytes; SHA-256 `3123eb4385ec16ba3974a9c57305911ae723c55f5f36cae7ce0c868139e51839`). Recomputed archive digest, all ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #147 (identical). All 527 individual TRX outcomes Passed including six watchdog scheduling/shutdown contracts. Four lock/restore flags, all central convergence and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories, 832 native records distribution denied.

B8.6b.1 candidate: preserve WPF DispatcherTimer and existing native playback policy; replace snapshot-based deferral with a serialized requested-running/nested lease lifetime. Duplicate start/dispose is idempotent, explicit stop during deferral prevents restart, start while deferred waits until last lease, failed forced-play subscriber releases lease, reentrant tick rejected. QuitApp immediately seals admission without waiting for dispatcher; late start/deferral/tick and policy/control notifications check seal, session events ignore sealed callbacks and lock/remote flags are volatile. Normal shutdown on dispatcher stops timer and detaches tick and SystemEvents.SessionSwitch before service disposal; cleanup exception participates in combined shutdown failure handling. Already-entered synchronous callbacks cannot be canceled; cross-thread checks are not atomic with native effects; the actual dispatcher/session notification behavior and native callback reentrancy remain interactive acceptance. Five synthetic lifetime contracts and one application cleanup failure contract require 533 total. No public interface, dependencies, package locks, schemas or workflow changes. Desktop session-unlock deferred recovery and remaining detached work are separate follow-up. Release remains blocked; CI/artifact pending.


B8.6b.1 independently verified at 4b56c542edde9028370e593d80fbf132aa4e0ae4, [run #149](https://github.com/AEnigmatrices/lively/actions/runs/49463135815), job 152264918059, artifact 16843422004 (2,180,016 bytes; SHA-256 `3c1b55a26f5af37243513d250566d95bc3d87bd35a9eef72c5aeabebb6aaeedd`). Recomputed archive digest, all ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #148 (identical). All 533 individual TRX outcomes Passed including six playback lifecycle/shutdown tests. Four lock/restore flags, all central convergence and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native records distribution denied.

B8.6b.2 candidate: replace detached async-void desktop session-unlock recovery with one owned task reservation, coalescing overlapping unlocks (no extra reset queued). Preserve caller synchronization context, original conditional one-second settling delay via TimeProvider, and eligibility recheck under existing desktop mutation gate. Seal at StopDesktopSources; cancel settling/queued gate acquisition, not an admitted reset. DesktopMutationLifetime joins source drain before acquiring mutation gate so shutdown cannot wait under the same gate; ordinary shutdown budget still bounds caller wait, not native calls. Direct synchronous disposal seals but remains non-waiting fallback. Errors are logged and admission released for later attempts. Five synthetic tests require 538 total; controlled one-shot timer tests cancellation without elapsed sleeps. Actual session-event/native behavior and other detached desktop callbacks remain follow-up; no dependencies, locks, public interfaces, schemas or workflow changes. CI/artifact pending; release blocked.


B8.6b.2 independently verified at ec4a8cbc98bf1f11c631123b449e0eec7843345b, [run #150](https://github.com/AEnigmatrices/lively/actions/runs/49464215022), job 152268530709, artifact 16844691156 (2,181,917 bytes; SHA-256 `980d64667277ecaece8d0cf1eb1abda06992b59c7a411ff6aa61c8d56a19a3a9`). Recomputed archive digest, all ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #149 (identical). All 538 individual TRX outcomes Passed including five session recovery contracts. Four lock/restore flags, all central convergence and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories, all 832 native records distribution denied.

B8.6b.3 candidate: own asynchronous WorkerW destroy, wallpaper-exit refresh, display-change and Explorer restart handlers via DesktopEventLifetime. Preserve initiating synchronization context, each event's existing relevance check, synchronous wallpaper activation retirement/unsubscribe, and desktop gate ordering. Cancel queued gate waits and reject new event work on StopDesktopSources; join all admitted work and cancellation callbacks before acquiring the desktop mutation gate for cleanup, alongside session recovery. Already-admitted mutations retain gate ownership until actual completion. Log per-source errors; do not replay or automatically retry. No event coalescing or new queue bound in this slice. Existing detached Explorer warning dialog and wallpaper post-commit activation/screenshot effects remain follow-up; synchronous source callbacks and native operations are not guaranteed interruptible, direct Dispose remains non-waiting fallback. Six synthetic tests require 544 total. No dependency, package lock, schema, public interface or workflow changes. CI/artifact pending; release blocked.


B8.6b.3 independently verified at a07b27481ccdcc7c14e6e3dd90ee779baf483368, [run #151](https://github.com/AEnigmatrices/lively/actions/runs/49465189683), job 152271777291, artifact 16845136086 (2,163,480 bytes; SHA-256 `13a4d8b5cae6527ec3f32b80254bb6c12a8fc993554775dc6459a8a7b2c444c1`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #150 (identical). All 544 individual TRX outcomes Passed including six new desktop event contracts. Four lock/restore flags, all central convergence and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories, all 832 native records distribution denied.

B8.6b.4 candidate: track post-commit wallpaper activation effects with a separate DesktopEventLifetime (not the pre-cleanup desktop event drain). Preserve one claim per activation, originating synchronization context, attachment success independent of effects and ordinary removal retirement; reject new effects after shutdown seal, check eligibility and cancellation after screenshot and image calculation, cancel queued final mutation gate wait. Do not claim cancellation of entered screenshot, color or native effects. StopDesktopSources seals effects; desktop cleanup attempts player termination before joining actual effect completions outside mutation gate, since screenshot IPC may depend on player exit. Even cleanup fault joins post-cleanup drain if cleanup was entered; simultaneous faults aggregated, normal dependency disposal requires successful drain. If earlier source drain or gate acquisition fails, no successful disposal is authorized. Existing screenshot paths/retention unchanged (Windows desktop picture can reference file); no storage cleanup or native COM changes. Four synthetic contracts require 548 total. Explorer warning dialog remains separate follow-up, as do background writers/transport and native/interactive acceptance. No packages, locks, public interfaces, schemas or workflow changes. CI/artifact pending; release blocked.


B8.6b.4 independently verified at 3c47abbbee488ff2d23f788b0040afcb0423b8e3, [run #152](https://github.com/AEnigmatrices/lively/actions/runs/49466197722), job 152275129884, artifact 16843839296 (2,223,245 bytes; SHA-256 `ba53fe9cb2150c1a8ecbd005a0d42619ae0564b8b74b18fbfdf63b5b4d209d58`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #151 (identical). All 548 individual TRX outcomes Passed including four new activation/cleanup contracts. Four lock/restore flags, all central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories, all 832 native records distribution denied.

B8.6b.5 candidate: replace Explorer repeated-crash wall-clock comparison with monotonic TimeProvider timestamps. Preserve previous successful recovery PID, first-recovery behavior, inclusive configured seconds threshold and close-first/reset order. Replace detached blocking MessageBox with nonmodal existing tray balloon (4000 ms requested timeout); coalesce only pending warning dispatch, queue on WPF dispatcher via owned desktop event lifetime with cancellation and relevance recheck. Never await notification under mutation gate. This changes presentation deliberately: hidden tray or Windows notification suppression may prevent a visible warning; existing error/warning logs remain and recovery does not depend on user acknowledgment. Do not claim OS notification display or timeout. Four synthetic contracts require 552 total. Actual Explorer restart/tray notification behavior requires interactive acceptance. No dependencies, locks, public interfaces, schemas or workflows changed. Remaining background I/O/writers and timing evaluation follow; CI/artifact pending, release blocked.


B8.6b.5 independently verified at 66f1c0b2328ce7f69e7b7092c6e7110b8fef9664, [run #153](https://github.com/AEnigmatrices/lively/actions/runs/49467563159), job 152279617824, artifact 16845403180 (2,179,875 bytes; SHA-256 `bc72c7aa542607275b0bf4c801c387cb7983823165349265c7ff649fc716df3f`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #152 (identical). All 552 individual TRX outcomes Passed including the four Explorer history/warning contracts. Four lock/restore flags, all central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native records distribution denied.

B8.6c.1 candidate: retain main frontend command writer release across retired UI generations using UiWriterReleaseTracker, which discards successful completion history and retains the first release failure for fail-closed shutdown. UiCommandQueue release joins actual writer disposal and its last command pump, including late fault reporting, after confirmed exit. No change to queue capacity, command format, delivery/replay policy or ordinary restart waiting for process exit only. RunnerService tracks release under uiGate, joins after all child attempts outside that gate and preserves simultaneous child/release failures. Late exits after a failed drain remain eligible for retirement; successful drain assumes sealed admission and no remaining children. Existing combined shutdown budget bounds awaiting these tasks, not entered native writes or disposal. A historical writer release failure prevents normal dependency disposal; diagnostics remain, no automatic retry. Six synthetic contracts require 558 total. Wallpaper-player input release, watchdog exchange transport retirement, remaining I/O and timing library evaluation are follow-up, not claimed completed. No dependencies, locks, public interfaces, schemas or workflows changed. CI/artifact pending; release blocked.

B8.6c.1 independently verified at 0f93215d614de0bf40d2f561a6f0e9aff39b8ef9, [run #154](https://github.com/AEnigmatrices/lively/actions/runs/49468505028), job 152282738036, artifact 16845184276 (2,198,433 bytes; SHA-256 `592f1ef6a639b131d8056fb3566e2f036d1002cb391fb4f5d74c7489b588afd6`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #153 (identical). All 558 individual TRX outcomes Passed. Four lock/restore flags, all central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native records distribution denied.

B8.6c.2 candidate: share an application-scoped PlayerInputReleaseTracker across transient wallpaper factories; register actual acquired PlayerInputStream writer lifetimes at Attach for Cef, WebView2, external libVLC and WMF. Never-started instances do not register, successful completion history is discarded, first historical disposal failure retained. Ordinary process cleanup still seals without waiting; application shutdown joins the writer drain after owner attempts settle (including desktop/RPC and screensaver) within existing combined budget, preserving simultaneous owner and writer failures. This assumes successful owner drains prevent new player acquisitions; not a new independent admission seal. Failed or unconfirmed exit can leave a writer pending, causing timeout and skipping normal dependency disposal; no cancellation of entered writes/disposal, no retry. Factory-created paths covered; direct constructor and unowned preview/admission behavior not claimed verified. Five synthetic contracts require 563 total. Watchdog transport and other background I/O remain follow-up. No dependencies, locks, public interfaces, schemas or workflows changed. CI/artifact pending; release blocked.

B8.6c.2 independently verified at e7ce81167a14bd385c16808e8c0aa9e0d048c53d, [run #155](https://github.com/AEnigmatrices/lively/actions/runs/49469598243), job 152286325553, artifact 16846741323 (2,191,536 bytes; SHA-256 `d8677540fac7b2a64cf3285e18f78bf9951e5f7a04a49e3670f71fbe91f45b1a`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #154 (identical). All 563 individual TRX outcomes Passed including five new player-input contracts. Four lock/restore flags, all central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native records distribution denied.

B8.6c.3 candidate: own each acquired watchdog input/output transport and retain its actual exchange task after caller timeout. Reject reuse after mismatch or failure; retire both streams only after actual exchange settles, observing expected late exchange faults and retaining disposal failures across generations. Preserve existing two-second exchange/exit waits, exact owned process exit requirement before replacement and handle-based registration replay; retirement does not delay ordinary recovery after confirmed exit. At application shutdown seal transport admission under the watchdog gate off dispatcher after owner attempts settle, including recovery and explicit removals, then join retired streams concurrently with player-input drain inside the existing shutdown budget. Closing healthy pipes does not kill or clear the remote watchdog; its parent handle remains authoritative (source inspection, not installed acceptance). Failure of an owner still seals transport, so later removals cannot exchange; remote registrations remain for fallback. Pending native pipe work may exceed budget; no forced concurrent disposal or guarantee of interruptible I/O. Direct Dispose remains non-waiting fallback. Six synthetic contracts require 569 total. No dependency, lock, public interface, schema or workflow changes. Remaining background I/O and timing library evaluation follow. CI/artifact pending; release blocked.

B8.6c.3 independently verified at df797d5aed5c12ce7163f3da3b2857fe95b116c9, [run #156](https://github.com/AEnigmatrices/lively/actions/runs/49470611049), job 152289710510, artifact 16846234688 (2,215,829 bytes; SHA-256 `871aad5f2cc6bc93657cd168902c5182cc2e8223dda627a948409c8f99a79135`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #155 (identical). All 569 individual TRX outcomes Passed including six new transport contracts. Four lock/restore flags, all central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native records distribution denied.

B8.6d.1 candidate: inject optional TimeProvider into player window readiness, screenshot output and content readiness deadlines. Use framework CancellationTokenSource(timeout, provider) for positive window deadlines and WaitAsync(timeout, provider) for output/content waits, retaining TimeProvider.System defaults and existing budgets. Preserve zero-window-budget synchronous expiry and already-canceled caller precedence, terminal result selection, handler detachment and stop precedence. Five synthetic contracts use a narrow one-shot timer harness to exercise actual framework timer paths, timeout while a send is still blocked, successful timer disposal, and cancellation/stop. Existing real-clock smoke coverage retained. Expected 574 total. No claim that timeout cancels a native write or joins screenshot send workers; audit that and audio/media callbacks separately. Defer adding Microsoft.Extensions.TimeProvider.Testing for this slice: the narrow harness is sufficient and avoids changing the verified dependency graph; general FakeTimeProvider remains an evaluation option. No dependencies, locks, public interfaces, schemas or workflows changed. CI/artifact pending; release blocked.

B8.6d.1 independently verified at cea5fd4f6b11cefa470d395d9c959565a7b92df1, [run #157](https://github.com/AEnigmatrices/lively/actions/runs/49471762986), job 152293603822, artifact 16848330317 (2,179,235 bytes; SHA-256 `df6daf26486534deaaf81e5b7168eb5152e5fa28c96b336d1656c3873b39f3b7`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #156 (identical). All 574 individual TRX outcomes Passed including five new injected deadline contracts. Four lock/restore flags, all central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native records distribution denied.

B8.6d.2 candidate: reserve factory-created WebView2, Cef and external libVLC screenshot output request lifetime before subscription; retain reservation through handler detachment and actual send worker completion even after timeout, cancellation or matched response. Share the application-scoped player-input tracker and seal new request admission when its existing post-owner drain begins. Join request/send and writer releases concurrently within the existing shutdown budget. Preserve normal request deadlines, response matching, existing handler detach semantics and send exception propagation; no retry or guarantee of canceling entered writes. Already admitted requests can finish after seal; only new reservations are denied. A handler detachment exception remains a request failure, not a new shutdown error classification; unexpected worker task faults participate in the drain. This covers the three factory-created stdout screenshot paths, not mpv IPC, direct constructors without tracker, arbitrary native callbacks or audio capture. Five synthetic tests require 579 total. No dependencies, locks, public interfaces, schemas or workflows changed. CI/artifact pending; release blocked.

B8.6d.2 independently verified at 8606bd527d7b58ee1adc949da4c0d5875bf25faa, [run #158](https://github.com/AEnigmatrices/lively/actions/runs/49472807135), job 152297116270, artifact 16848371142 (2,186,079 bytes; SHA-256 `2f5445b15e29b308340ece8e2f507c1662619680dc660c782947915cc96ffb58`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #157 (identical). All 579 individual TRX outcomes Passed. Four lock/restore flags, all central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native records distribution denied.

B8.6d.3 candidate: introduce linked AudioCaptureLifetime<T> for shared NAudio browser-player visualization. Serialize requested-running/device and current generation; reject notifications before start/after stop/seal, duplicate same-device start idempotent; retain retired capture until its own RecordingStopped callback and release only once; start failure clears ownership and attempts release outside gate. Pinned NAudio 2.2.1 WasapiCapture source confirms StopRecording requests stop and RecordingStopped can post to captured synchronization context; do not synchronously join that callback on player UI close. Preserve immediate replacement on render notifications when requested (old capture may still be stopping), explicit device selection and FFT/128-value protocol; isolate smoothing history per capture, check generation before calculation and publication. Already-entered callback can race final eligibility check; no guarantee of atomic delivery, no native callback join, no change to browser dispatch, device enumerator disposal or COM callback threading in this slice. Failed native stop may retain a generation until callback/process exit; no retry. Six synthetic state/lifetime contracts require 585 total; actual audio endpoint switching/capture/close acceptance pending. No dependencies, locks, public interfaces, schemas or workflows changed. Remaining media/hardware callback audit follows. CI/artifact pending; release blocked.

B8.6d.3 independently verified at 3687063c412f5bb64fc6a23e48179b62d0b51ccf, [run #159](https://github.com/AEnigmatrices/lively/actions/runs/49473864523), job 152300590300, artifact 16848351848 (2,216,601 bytes; SHA-256 `47189d77f994ba0cf59592b1fce62df3363bc1109a3eee05716bbb6d9377f337`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #158 (identical). All 585 individual TRX outcomes Passed. All five lock/restore flags, four central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native records distribution denied.

B8.6d.4 candidate: replace hardware monitoring async-void loop with one owned single-use worker, idempotent stop and worker-owned release. Stop before Start now seals and releases constructor-acquired counters; subsequent Start remains rejected. Preserve first immediate sample and minimum one-second sample-start spacing using monotonic TimeProvider elapsed time and cancellable remainder delay, including fast failures. GPU sampling keeps one-second interval and public helper signature; internal sampling receives cancellation, releases non-selected counters and attempts all retained counter disposals. Null counters produce zero; thrown sample failures skip publication, subscriber failures reported without terminating cadence. Check cancellation before publication; an entered subscriber may still run after stop. Stop remains non-waiting for browser UI callers, no promise of interruptible native counter calls or synchronous completion before browser disposal. Five synthetic contracts require 590 total. Native counter/device behavior and browser acceptance remain unverified. No dependencies, locks, public interfaces, schemas or workflows changed. Now-playing session subscription audit next. CI/artifact pending; release blocked.

B8.6d.4 independently verified at cbdf40d8b2404b5a933974aa8536bd6ba3d5ece1, [run #160](https://github.com/AEnigmatrices/lively/actions/runs/49475203420), job 152304983195, artifact 16848826969 (2,203,349 bytes; SHA-256 `7b6f780d9c193364bf8b7d85ffb4f2b061190b798397791299737d3cfe2c5ae5`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and compared lock bytes to #159 (identical). All 590 individual TRX outcomes Passed. Five lock/restore flags, four central convergence, 19 isolation, 15 acquisition and eleven B4 checks true; graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; all 832 native records distribution denied.

B8.6d.5 candidate: own one now-playing manager subscription and one exact data source subscription per service, idempotent Start/Stop, detach previous source on refresh or missing session, reject callbacks from stopped/retired sources by identity and invalidate captured revision on session change/stop. Model updates serialized under instance gate, snapshot delivered outside gate to avoid synchronous WebView2 UI Invoke deadlock. Preserve current track payload, title/artwork change rules, null-session publication and restart capability; dispose GDI Graphics in thumbnail crop. Native source/manager disposal and event-thread semantics are not assumed; only event subscription cleanup in this slice. Same-source callbacks queued before resubscription and already-admitted publication may race stop/switch; no callback join or total order guarantee across concurrent publications. Native data reads and event registration remain synchronous; actual session switching, sender identity and browser delivery require interactive acceptance. Five synthetic contracts require 595 total. No dependencies, locks, public interfaces, schemas or workflows changed. CI/artifact pending; release blocked. B8.7 closure review follows.

## B8.7 closure checkpoint

B8.6d.5 and B8 implementation exit independently verified at 019c882da179eb3fec2101fc40b4d3a8687e2654, [run #161](https://github.com/AEnigmatrices/lively/actions/runs/49476211103), job 152308313726, artifact 16849597272 (2,189,837 bytes; SHA-256 `20c9a7ca894ed2f6a6ee0b3d8c576f7d0e0b5bbbfa9ffa1a6666fdc0c5a4bcf3`). Recomputed archive digest, all ten embedded evidence hashes, all 18 lock hashes/lengths and byte comparison with #160 (identical); all 595 individual TRX outcomes Passed including five new now-playing contracts. All five lock/restore flags, four central convergence, 19 isolation, 15 acquisition, eleven B4 and seven native-output checks true. Production graph fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged (27 graphs/1330 rows; 87 production and 46 reviewed contract package-version pairs, including B8 real transport test dependency). All 17 production projects compiled, zero observed dependency advisories; all 832 inventoried native records deny distribution. Historical schema byte checks pass. No runtime or installer approval.

B8 source/build/contract implementation complete (8/12 Stage B milestones), final verified implementation 019c882, run #161, 595/595. B8.7 documentation-only closure records remaining limitations and prepares B9; closure commit is docs-only and excluded by push path filters; #161 revalidated; B9.1a verified from #162 (603 contracts); B9.2a verified from #163 (612 contracts); B9.2b verified from #164 (618 contracts); B9.2c verified from #165 (627 contracts); B9.3a verified from #166 (636 contracts); B9.3b verified from #167 (646 contracts); B9.3c verified from #168 (654 contracts); B9.3d verified from #169 (663 contracts); B9.4a application rules ownership candidate pending CI. See [B8 closure](implementation/B08-process-reliability.md#b87--consolidated-implementation-closure--b9-entry) and [B9 entry plan](implementation/B09-storage-recovery.md). Release remains blocked.

## B9.1a — storage characterization candidate

B9.1a candidate at entry HEAD 21ea56c89dd81949c829c84bd6afa059462d8530: documentation-only B8.7 commit changed eight Markdown files only, and .github/workflows/ci.yml push path filters intentionally exclude those files; no run expected. Revalidated #161 artifact locally: archive SHA-256 20c9a7ca894ed2f6a6ee0b3d8c576f7d0e0b5bbbfa9ffa1a6666fdc0c5a4bcf3, all 595 individual Passed, ten evidence hashes, 18 lock hashes/lengths/bytes identical to #160, five positive lock/restore flags, all 19 isolation/15 acquisition/11 B4/4 central/7 native checks, zero observed advisories, 832 distribution denied. No redundant manual workflow dispatch necessary; this test commit triggers ordinary CI. Eight new characterization contracts exercise production JsonStorage and JsonUtil via existing Common project reference: UTF-8 without BOM, public fields/nulls, UTF-16 BOM, casing/defaults/unknown field input, inert type metadata, legacy LivelyScreen layout/path roundtrip, missing parent, exclusive-read sharing violation and nested token persistence. Expected 603 total. Existing settings/metadata/B4 tests retained; no production changes, package/lock/schema/workflow changes. CI pending.

See [B9 source review and remaining inventory](../implementation/B09-storage-recovery.md).

## B9.2a — atomic generic JSON writer candidate

B9.1a independently verified at 1f2cb854bf0386e4e987baf2adaeec36539d7613, [run #162](https://github.com/AEnigmatrices/lively/actions/runs/49479057214), job 152317747987, artifact 16851051123 (2,203,526 bytes; SHA-256 `e4c5bfae92af84f5d2dbe6c766e06105bc304fe35f5ae7f420c67a2548331345`). Recomputed archive digest, all ten evidence hashes, 18 lock lengths/hashes and byte comparison to #161 (identical). All 603 individual TRX outcomes Passed including eight new characterization tests; five lock flags, 19 isolation, 15 acquisition, eleven B4, four convergence and seven native checks true; production graph `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories, 832 native records distribution denied.

B9.1b focused inventory at 1f2cb85: WinDesktopCore.SaveWallpaperLayout locks list mutation and save; other model writers still need B9.4 review. UI ScreensaverLayoutViewModel writes separate layout, Core ScreensaverService reads it and falls back to blank on failure. CustomiseWallpaperViewModel.UpdatePropertyFile directly File.WriteAllText; RestoreDefault overwrites via File.Copy; AppThemeFactory copies assets before theme metadata. Existing B4 WallpaperArchiveInstaller stages under SaveData/archive-staging, validates before directory move; WallpaperFileTransfer already uses flushed unique temporary metadata and File.Replace/Move (review cleanup separately); ManagedWallpaperStorage retires entries by move, preserving customization; UI and RPC restrict library relocation to default fork root. Preserve B4 controls, no wholesale rewrite. Source review sufficient for generic writer first; repository-wide exhaustive inventory remains open and will continue when migrating respective callers.

B9.2a candidate: introduce internal AtomicFileWriter for JsonStorage<T>. StoreData retains exact Newtonsoft serializer setup, stream UTF-8 no BOM/strict encoding and formatting; writes to unique same-directory CreateNew staging file, closes writer, flushes underlying stream to disk, checks directory chain and target attributes, publishes via File.Replace (existing) or File.Move (missing) with no overwrite fallback. Reject directory/reparse/read-only targets and redirected parents; missing parent still fails, no implicit mkdir. Cleanup only this invocation's staging name on exception; surface cleanup failure alongside original. No backup yet, no read-side or recovery policy changes, no JsonUtil/customization migration. Concurrent successful replacements are last-publication-wins; simultaneous first create can fail, readers holding incompatible sharing can cause commit failure, no retries. Checks are attribute-based, not handle-relative protection against adversarial path swaps; no power-loss or arbitrary filesystem-error guarantee. Nine synthetic Windows filesystem contracts require 612 total, including serialization failure, locked/read-only target and reparse cases; CI pending. No dependencies/locks/public interfaces/schemas/workflows changed. Release blocked.

## B9.2b — token and customization text publication candidate

B9.2a independently verified at 34aca5053f59a79f56c20cabee207445243b621b, [run #163](https://github.com/AEnigmatrices/lively/actions/runs/49480955127), job 152324036644, artifact 16851527613 (2,237,978 bytes; SHA-256 `fe28f8e8d3859551731454dda09a57c959decd76f8f1f4d756636b9c3b63f53e`). Recomputed archive digest, all ten embedded evidence hashes, all 18 lock hashes/lengths and byte comparison with #162 (identical); five lock flags true. All 612 individual TRX outcomes Passed including nine atomic filesystem contracts. 19 isolation, 15 acquisition, eleven B4, four convergence and seven native checks true; production graph `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories, all 832 native records distribution denied; Release x64 build exit code 0.

B9.2b candidate: extend AtomicFileWriter with UTF-8/no-BOM text publication, migrate JsonUtil.Write (same JObject.ToString) and UI customization close-save via LivelyPropertyUtil.SaveControls (same JsonConvert.SerializeObject runtime-type/Formatting.Indented on existing unlocalized copy). No changes to readers, custom converters, default reset/copy, customization path selection, IPC dispatch, error handling or content metadata writer. Public helper SaveControls added across existing Common/UI boundary, existing signatures unchanged. Preserve same-directory flush/replace, path checks and cleanup behavior from B9.2a; no new backup/recovery or model locks. Six synthetic filesystem contracts require 618 total: exact text/UTF-8 bytes, token and control locked failure, redirected target/parent, all fixture control types and changed values roundtrip. Existing first-copy and reset File.Copy paths remain separate for B9.2c; no new dependencies/locks/schemas/workflow changes. CI pending; release blocked.

## B9.2c — customization copy and reset candidate

B9.2b independently verified at e7385cb5e3439f473b4ca2c5431c8c28a7e99d14, [run #164](https://github.com/AEnigmatrices/lively/actions/runs/49482077635), job 152327771247, artifact 16852395390 (2,199,053 bytes; SHA-256 `87865d7a1d445e849968be0b684d390506a30358d84208632881e9c9ecb26802`). Recomputed archive digest, ten embedded evidence hashes, all 18 lock hashes/lengths and byte comparison with #163 (identical); five lock flags true. All 618 individual TRX outcomes Passed including six new filesystem contracts. 19 isolation, 15 acquisition, eleven B4, four convergence and seven native checks true; production graph `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged, zero observed advisories, 832 native records distribution denied; Release x64 build exit code 0.

B9.2c candidate: share EnsureControlCopy and RestoreDefaultControls across Core LivelyPropertyFactory and UI CustomiseWallpaperViewModel. Initial copy validates destination directory chain before creating missing directories; existing regular file retained even if source absent, with non-overwriting same-directory File.Move publication if missing (competing first create may fail, never replace winner). Explicit reset uses existing atomic replacement; source opened read-only, no JSON transformation, preserves bytes/BOM/unknown members, rejects same normalized source/target and directory/reparse source or destination. Original read-only attributes/timestamps are not copied into mutable customization; no new path selection or arrangement changes, no guarantee against adversarial path swaps or hard-link aliases. Source and target sharing failures propagate via existing caller error handling. No validation of default JSON content added, no backup/recovery or startup CopyMissingDefault migration in this slice. Nine synthetic Windows contracts require 627 total. No new dependencies, locks, existing signatures, schemas or workflows changed. CI pending; release blocked. Next B9.3 recovery design and primary settings caller protection.

## B9.3a — fail-closed primary document loading candidate

B9.2c independently verified at c73909f8501559b744f791e2a18474550c9c08f1, [run #165](https://github.com/AEnigmatrices/lively/actions/runs/49483096336), job 152331171584, artifact 16853515003 (2,231,429 bytes; SHA-256 `016253999efd06233e58cd8ac59fb4a5f32a37a583d241fe43d055d4a9a3f1af`). Recomputed archive digest, ten evidence hashes, all 18 lock hashes/lengths and byte equality to #164; five lock/restore flags true. All 627 individual TRX outcomes Passed; 19 isolation, 15 acquisition, eleven B4, four convergence and seven native checks true. Production graph `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero advisories; all 832 native records distribution denied; 17 production projects compiled (exit code 0).

B9.3a candidate: introduce ProtectedJsonStorage<T> for Core settings, application rules and wallpaper layout. Per-instance gate serializes load/save calls, not external model mutations. Save admission revoked on every load attempt, reopened only after successful load or non-overwriting atomic creation of missing document; missing-file distinction uses attributes, not File.Exists, directory/reparse/unavailable/read/parse failures fail closed without defaults. Missing-file competing creation fails rather than replacing winner. Preserve valid JSON contract and initialization defaults. Failed reload blocks later saves until successful reload; constructor resolution failures caught at startup, report error and use existing QuitApp before Core/player/IPC startup. No automatic backup, repair, or defaults for corrupt files in this slice: deliberate conservative behavior until backup recovery is implemented, may prevent startup; actual UI/error and shutdown behavior remains interactive acceptance. External modification after successful load is not yet detected; no semantic validation beyond existing deserializer, and no whole-model mutation lock. Screensaver and other writers unchanged. Nine test outcomes (eight methods with one two-row test) require 636 total. No dependencies, locks, existing interfaces, schemas or workflows changed. CI pending; release blocked. Next B9.3b verified backup and recovery policy.

## B9.3b — validated backup rotation and missing-primary recovery candidate

B9.3a independently verified at 3f9e8a7b39706af09eaa6f54c9cbe3103f44419f, [run #166](https://github.com/AEnigmatrices/lively/actions/runs/49484354880), job 152335316138, artifact 16852338653 (2,221,416 bytes; SHA-256 `40669708c66611ec3ce53029e2137ccfa43fd9b73d8a0205cbd721c50e1acbd1`). Recomputed archive digest, ten evidence hashes, all 18 lock hashes/lengths and byte equality to #165; five lock flags true. All 636 individual TRX outcomes Passed. 19 isolation, 15 acquisition, eleven B4, four convergence and seven native checks true. Production graph `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; 832 native records distribution denied; Release x64 build exit code 0.

B9.3b candidate: ProtectedJsonStorage retains exact loaded bytes and rotates a single sibling .bak of the last validated primary before each successful primary publication. Serialize and deserialize-check the candidate before touching either file; compare current primary bytes with loaded snapshot before backup and again before primary publication; external modification/deletion or unreadable current file revokes save admission. Missing primary with existing backup loads/validates exact backup bytes, publishes non-overwriting and leaves backup intact. Missing both uses prior default creation; invalid/unavailable/redirected backup prevents default creation. Existing malformed primary remains fail-closed even with valid backup until B9.3c archival recovery. ReadSnapshot shares JsonStorage reader and BOM behavior; generic serializer settings unchanged. Backup publication failure blocks primary publication; primary failure may leave backup equal to prior primary and revokes admission. Two separate atomic file operations, no multi-file transaction; no guarantee against races between comparison and replacement; no whole-model locks, semantic validation or cross-process coordination. In-memory byte snapshots/serialization add memory cost for these small primary documents; no new generic storage size limit. First creation does not generate a backup until next save. Exact-byte backups retain unknown JSON members/BOM in previous primary, not a promise that model serialization retains unknown members. Ten test outcomes (nine methods, one two-row test) expect 646 total. No new dependencies, locks, existing signatures, schemas or workflow changes. CI pending; release blocked. Next B9.3c preserve damaged primary and restore validated backup with explicit diagnostics.

## B9.3c — non-destructive corrupted-primary recovery candidate

B9.3b independently verified at 40aaffbad9a0da212a79541119780ab33bb0b587, [run #167](https://github.com/AEnigmatrices/lively/actions/runs/49485385889), job 152338703945, artifact 16852659452 (2,213,705 bytes; SHA-256 `2327446fdf1b6d6ebf49df2a40152c997bf98eb20a347c112f2f8f2dac8136a3`). Recomputed archive digest, ten evidence hashes, all 18 lock hashes/lengths and byte equality to #166; five lock flags true. All 646 individual TRX outcomes Passed. 19 isolation, 15 acquisition, eleven B4, four convergence and seven native checks true. Production graph `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12` unchanged; zero observed advisories; 832 native records distribution denied; 17 projects compiled, exit code 0.

B9.3c candidate: only a JsonException or the established null-document ArgumentNullException from parsing a successfully read primary snapshot is eligible for automatic recovery. Validate exact backup snapshot first; archive damaged bytes via non-overwriting atomic publication to a unique sibling <primary>.corrupt-<GUID>; recheck primary bytes and path before atomically publishing recovered bytes. Backup stays intact, archive remains even if subsequent replacement fails, no automatic archive deletion. Missing-primary recovery and successful corrupt-primary recovery expose a diagnostic string (paths only), logged by Core UserSettingsService; no interactive notification yet. Locked/inaccessible/read errors do not enter corruption recovery; invalid/missing/redirected backup still fails closed. Retains previous B9.3a tests and explicitly supersedes B9.3b's temporary fail-closed-with-valid-backup test with two recovery cases. Eight net new test outcomes expect 654 total. Remaining constraints: no semantic validation beyond existing deserializer, no crash-atomic multi-file transaction, no adversarial path-race guarantee, no retention sweep, actual UI/startup acceptance pending. Archive may be retained even if recovery fails, by design. No dependencies, locks, existing signatures, schemas or workflows changed. CI pending; release blocked. Next review protected screensaver configuration and recovery integration before B9.4.

## B9.3d — screensaver layout ownership and recovery candidate

B9.3c independently verified at 2588e3f1d01d2a31ac5e3d95088cc7c507f6445d, [run #168](https://github.com/AEnigmatrices/lively/actions/runs/49487665991), job 152346269602, artifact 16853814285 (2,189,279 bytes; SHA-256 `cc8d0ccf622dceeb94e10d0c851a2cda9a91a74c613344d3e2825d87b9b46f21`). Recomputed archive digest, ten evidence hashes, 18 lock hashes/lengths and byte equality to #167; five lock flags true. All 654 individual TRX outcomes Passed. 19 isolation, 15 acquisition, eleven B4, four convergence and seven native checks reported true; zero observed advisories; 17 production projects compiled, exit code 0; 832 native records distribution denied.

B9.3d candidate: UI ScreensaverLayoutViewModel owns protected layout edits and archival recovery through ProtectedJsonStorage<List<ScreenSaverLayoutModel>>; opening the editor with both files missing initializes an empty document. On load/save failure disable add/remove, show non-dismissible error InfoBar (English fallback text pending localization), log and require reopening after addressing failure; unsaved in-memory edits may remain visible, explicitly not committed. Preview load failures no longer remove saved references from the editable list. Core ScreensaverService uses read-only ReadForUse: prefer primary, validated backup on parse/null failure or missing primary, empty snapshot only if both missing; never create, repair, archive, rotate or admit saves. Existing blank screensaver fallback retained for unusable data. Logs backup use without exposing JSON content. No IPC/schema changes; current UI and Core boundaries preserved. Read-only and editor operations are not cross-process transactional; existing byte checks narrow but do not eliminate races. Nine test outcomes (eight methods, one two-row test) expect 663 total; actual UI binding and interactive behavior require Windows acceptance. No dependency, lock, workflow or existing interface changes. CI pending; release blocked. Next B9.4 mutation ownership audit.

## B9.4a — application rules ownership candidate

B9.3d independently verified at 54b8f9921ba58294b7f5f21bf7978f2dd20593cb, [run #169](https://github.com/AEnigmatrices/lively/actions/runs/49488654422), job 152349552612, artifact 16853779551 (2,216,441 bytes; SHA-256 `544beef2e85c45418814b1b8b3c00129014746b2da6cbc8ffbb66340942a1cf7`). Recomputed archive digest, ten evidence hashes, all 18 lock hashes/lengths and byte equality to #168; five lock flags true. All 663 individual TRX outcomes Passed. 19 isolation, 15 acquisition, eleven B4, four convergence and seven native checks true. Production graph unchanged per convergence evidence, 87 production and 46 contract package-version pairs; zero observed advisories; 832 native records distribution denied; Release x64 build exit code 0.

B9.4a candidate: Core application rules owned by new ApplicationRulesStore, using protected JSON storage and a per-owner gate across reload/replacement/save/snapshot. Clone each mutable ApplicationRulesModel when accepting and returning a list, persist complete replacement before publishing, retain previous runtime snapshot on save/reload failure (protected storage revokes admission on failed reload). IUserSettingsService adds ReplaceAppRules and AppRules getter becomes detached snapshot; Core RPC replaces list via owner, no clear/add race or RPC-only write lock. Playback captures a single detached list per IsPauseRuleApp evaluation; existing matching/duplicate ordering and unsupported rules unchanged. Frontend client and Protobuf/JSON contracts unchanged. Focused revision-pinned review: UserSettingsServer, UserSettingsService, Playback, ApplicationRulesModel, UserSettingsClient and service interface. Remaining B9.4 work: settings model assignment before RPC save lock, other Core settings writers, wallpaper layout snapshots and mutation ownership, UI client concurrency. Not exhaustive repository-wide inventory; no performance claim (snapshot clones allocate). Six synthetic tests expect 669 total, including detached inputs/readers, failed persistence/reload and concurrent replacement. No dependencies, lock files, schemas or workflows changed. CI pending; release blocked.
