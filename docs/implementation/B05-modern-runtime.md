# B5 — Existing modern projects

Status: B5.1 and B5.2a–c independently verified; B5.2d modern library retargeting implemented, CI pending. Historical evidence: B4.6 commit 9502a42db98d37c1865be72b150458df89a977be, run 49072016699, artifact 16657753795. See [B4 closure](B04-security-hardening.md).

## Supported runtime review (2026-12-13)

[Microsoft .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy), updated December 8, 2026: .NET 11 STS (11.0.1) and .NET 10 LTS (10.0.16) both end support November 14, 2028. .NET 9 is no longer listed as supported. [Official .NET download](https://dotnet.microsoft.com/en-us/download) lists SDK 11.0.101 (December 8). [Windows developer release overview](https://learn.microsoft.com/windows/apps/whats-new/whats-new-for-developers) identifies stable Windows App SDK 2.7.2 (December 8). These establish candidates, not compatibility. ADR-002 remains proposed until tested. Use stable SDK, exact pin, no roll-forward or prerelease. Do not equate presence on runner with patch currency.

## Evaluated historical project inventory

Derived from resolved-inventory.json in the verified B4 artifact (Release x64, 17 production projects).

| Projects | Evaluated targets | Scope |
| --- | --- | --- |
| Lively Core | net9.0-windows10.0.18362.0 | B5 |
| Lively.UI.WinUI | net9.0-windows10.0.22621.0 | B5 |
| Lively.Utility.Commandline, Lively.Utility.ConsoleDemo | net8.0 | B5 |
| Lively.Gallery.Client, Lively.ML | net8.0 | B5; keep acquisition and Gallery disabled |
| Lively.Common.Services | net9.0;net472 | B5 modern leg, preserve net472 until B6/B7 |
| Lively.Common, Lively.Models, Lively.Grpc.Common, Lively.Grpc.Client | netstandard2.0 | B7; preserve legacy consumers |
| Watchdog, Screensaver, Wmf, CefSharp, WebView2, Vlc | v4.7.2 | B6, individually |
| Contract test executable (separate from 17) | net9.0 | B5 |

Runner win25-vs2026, Visual Studio 18 x64 MSBuild, selected SDK 9.0.321, installed 11.0.100 and desktop/runtime 11.0.0; candidate 11.0.101 must be installed and selection checked in CI. Retain historical SDK evidence; no local owner tooling.

WinUI resolved Microsoft.WindowsAppSDK 1.7.250606001, BuildTools 10.0.26100.4948, CommunityToolkit.WinUI 8.2.250402, WinUIEx 2.6.0. Source explicitly documents an unpackaged ResourceLoader regression with 1.8 (https://github.com/microsoft/WindowsAppSDK/issues/5832). Do not simply bump all packages or assume fixed. Preserve existing Windows platform versions until justified. Current WinUI self-contained Windows App SDK and multi-RID declarations require coordinated review, separate from framework-dependent .NET policy. B4 reports root ARM64 Microsoft.Windows.Workloads.Resources_ec.dll; investigate package attribution/selection, never copy or delete blindly. VLC I386 with prefers-32-bit CLR flags deferred to B6.

## Ordered slices and gates

1. B5.1: change only SDK pin to 11.0.101; unchanged target frameworks; existing full Windows restore/build/contracts and B3/B4 diagnostic gates; verify actual selected SDK, MSBuild and artifact. A failed candidate is evidence, not grounds to weaken gates.
2. B5.2: modernize net8 utilities/libraries and modern leg of Common.Services, accounting for project-reference compatibility. Update exact output locations and contract test target deliberately with each relevant change. Do not break legacy consumers.
3. B5.3: Core modern target and WinUI target/SDK package convergence in focused commits, review stable package dependency graph, Windows App SDK requirements, ResourceLoader/PRI and stale XAML item references; verify compilation and resource evidence. Actual interactive resource loading remains B11.
4. B5.4: consolidate target and resolved-package evidence, verify no unintended target regressions, keep all acquisition/identity/native distribution denials; document any remaining issues. B6/B7/B11 gates remain open.

No installer compilation, application execution, publishing, public installable artifacts or release. Do not claim candidate compatibility before CI evidence. No new package approvals. No runtime or project target changes in this inventory checkpoint.

## B5.1 candidate SDK trial

Change only global.json SDK version from 9.0.321 to 11.0.101; exact selection and no prerelease preserved. Existing historical TFMs, packages, output paths, full Windows CI workflow and all B3/B4 gates unchanged. Candidate build must be verified before retargeting. Existing runner inventory contains .NET 9 and .NET 8 runtime for historical test/build dependencies. No new application execution or distribution.

## B5.1 initial failure and correction

B5.1 initial SDK trial at 2fc7709, [run 49073513663](https://github.com/AEnigmatrices/lively/actions/runs/49073513663), job 150952234695: SDK installation, full production restore/compilation, 247/247 individual TRX outcomes, 19 B3 and 15 acquisition checks passed; dependency gate failed before native/consolidated B4 checks. Downloaded artifact 16659347170 (1,812,712 bytes; SHA-256 `8b958851492864d22bd559560e0ccc55d9a8a0aa350ddddc601987d4502b5d5e`) matches uploaded digest. Compared with B4 inventory: exactly one additional production package/version pair (174 vs 173), System.Private.Uri/4.3.0, solely in Lively.Utility.Commandline net8.0/win-x64; two high and one moderate NU190x advisories. Existing WinUI and VLC graphs retain 4.3.2. Apply a project-local exact [4.3.2] transitional pin to CLI; unchanged SDK, TFMs, other packages and all checks. Verify replacement CI, package graph and diagnostics before B5.2. Reevaluate transitional pin at B7. No release approval.

## B5.1 final verified evidence

B5.1 complete: [run 49074087102](https://github.com/AEnigmatrices/lively/actions/runs/49074087102) at 623f59d77451859b1b9b39a00ae361a5c7c28861, job 150954015157, artifact 16658794764 (1,928,045 bytes; SHA-256 `40caf3a642f06486d825d337510b75dd391f90e9bd45be153c0c02993ed8920c`). Downloaded ZIP independently verified against digest; all ten internal evidence fingerprints match; 247 individual TRX Passed. Selected SDK 11.0.101; 17 production projects built; 19 B3, 15 acquisition, seven native and eleven B4 checks passed. 173 production and 97 contract package/version pairs; only patched URI 4.3.2 and Regex 4.3.1 in production, zero observed advisories/audit/resolution warnings. All 57 native package consistency comparisons across 19 packages passed; 1,252 PE records (448 x64 review, 462 neutral IL review, 340 alternate exclusion, two blocked), all unapproved. Historical TFMs unchanged in this run. Release remains blocked.

## B5.2a — Utility targets

B5.2a: retarget Commandline and ConsoleDemo from net8.0 to net11.0 together (both depend only on retained netstandard2.0 shared projects). Preserve executable names, source behavior, trimming/AOT settings and transitional URI pin. Change exact output directory expectations for these two utilities and require their emitted runtimeconfig TFM to be net11.0 and framework-dependent Microsoft.NETCore.App 11.x. Record runtime TFM in identity evidence. No other project targets, packages or existing gates changed. CI verification pending; do not launch either utility. Next after verification: coordinate Gallery/ML/Common.Services modernization with Core/UI and test consumer compatibility. Keep legacy framework leg until B6/B7.

## B5.2a syntax correction

B5.2a initial run [49074746301](https://github.com/AEnigmatrices/lively/actions/runs/49074746301) at 4994fb6, job 150956045717, failed the early engineering PowerShell syntax gate in Test-ExecutableIdentity.ps1 (unterminated string at line 59, cascading parse errors). The automated edit treated the regex end-anchor followed by a quote as a JavaScript replacement-string suffix token and duplicated the original script tail. Repaired by literal slicing/concatenation, checked single report write and intact regex. Production restore/build and tests were skipped, not passed; no evidence of utility target incompatibility yet. No changes to project targets, security policy, runtime assertions or other gates. Replacement CI pending.

## B5.2a final verified evidence

B5.2a verified at c569cc26205a0bd1643c1b42c439452d11f20ba0, [run 49074986047](https://github.com/AEnigmatrices/lively/actions/runs/49074986047), job 150956805833, artifact 16659743097, 1,962,901 bytes, SHA-256 `17233d03aadfa79b1244b2ee67daf85e0527286299500b769bb2b212624f692e`. Independently matched ZIP digest, all ten embedded evidence fingerprints and 247 individual TRX Passed outcomes. Both CLI and ConsoleDemo actual output sets preserve names and confirm net11.0, framework-dependent Microsoft.NETCore.App 11.0.0 runtimeconfig minimum; this is not the installed patch version. 17 production projects, 173 production/97 contract pairs, zero observed advisories, 19 B3/15 acquisition/seven native/11 B4 checks, all 57 package consistency comparisons across 19 packages. Independently counted 1,234 PE records (448 x64 review, 444 neutral IL review, 340 alternate exclusion, two blocked); all denied distribution. No runtime execution of application; no release approval.

## B5.2b — Core and contract runner (consumer-first)

B5.2b: advance WPF Core and contract test executable to .NET 11 before their referenced libraries. Rationale: Core can consume existing Common.Services net9.0; the tests can consume existing Gallery net8.0. Consumer-first sequencing avoids incompatible project references when the library targets are changed later. Retain Core Windows target platform 10.0.18362.0 and CETCompat setting, all package versions, source logic and legacy targets. Update actual Core output identity path and require net11.0 framework-dependent runtimeconfig with Microsoft.NETCore.App and Microsoft.WindowsDesktop.App 11.x. Retarget the unchanged 247-case harness and explicitly verify its emitted runtimeconfig before running; record it in diagnostics. Preserve all existing B3/B4 gates; no application execution. Verify full CI and artifact before further retargeting. Next: WinUI consumer target separately, then Gallery/ML and modern Common.Services leg; coordinate supported WinUI SDK packages/resource fixes after target evidence.

## B5.2b final verified evidence

B5.2b verified at 47529f80de4dbd13124c9ee564ffcb6939f0fd52, [run 49075650580](https://github.com/AEnigmatrices/lively/actions/runs/49075650580), job 150958951629, artifact 16660526013, 1,978,884 bytes, SHA-256 `b51aa01cae66f940cd561bd9b901d4b6e8d89e562b3bcadb26305e547dfa2f74`. Independent ZIP digest and all ten embedded evidence fingerprints matched; all 247 individual TRX results Passed. Contract runner runtimeconfig net11.0/Microsoft.NETCore.App 11.0.0 minimum, test log explicitly net11.0|x64, zero failed/skipped; runner inventory includes .NET 11.0.1 Core and Desktop runtimes. Core identity and actual framework-dependent net11.0 runtimeconfig with both Microsoft.NETCore.App and Microsoft.WindowsDesktop.App 11.0.0 minimum verified. CLI and ConsoleDemo still verified. 17 production projects, 173 production and 48 contract package/version pairs (previously 97 contract pairs), zero observed advisories/audit/resolution warnings. 19 B3, 15 acquisition, seven native and 11 B4 checks passed; all 57 package consistency comparisons across 19 packages. Independent PE tally 1,217 (448 x64 review, 427 neutral IL review, 340 alternate exclusion, two blocked), all unapproved. No desktop application execution or release approval.

## B5.2c — WinUI frontend target

B5.2c: retarget WinUI frontend from net9.0-windows10.0.22621.0 to net11.0-windows10.0.22621.0. Preserve minimum OS, CETCompat, unpackaged Store guard, existing RID declarations, WindowsAppSDKSelfContained=true, package versions and source behavior. Historical evaluated WinUI SelfContained=false is distinct from Windows App SDK self-containment; the new identity check requires emitted framework-dependent Microsoft.NETCore.App 11.x and net11.0 TFM at the new exact output path. Do not upgrade Windows App SDK in the same trial: historical 1.7 package is not an approved release runtime and its compile compatibility with .NET 11 must be measured, not assumed. Verify full CI and artifact before advancing. After consumer targets pass, migrate Gallery.Client, ML and modern Common.Services leg to net11.0; retain net472 for remaining legacy consumers. Then B5.3 coordinated supported Windows App SDK and resource review, including ARM64 root binary and PRI warnings. No application launch, publishing or installation; all release gates preserved.

## B5.2c runtime assertion correction

B5.2c initial run [49076168787](https://github.com/AEnigmatrices/lively/actions/runs/49076168787) at c5e8cd4, job 150960595376: SDK, syntax, restore and all 17 production projects compiled; Core identity passed, WinUI runtimeconfig assertion failed before tests. Downloaded artifact 16660710535 (1,780,674 bytes; SHA-256 `07eb13fdbd6c4a0936ed218ff3ad9185551485323703a9b981028dbb3ae73770`) independently matched digest. Resolved inventory confirms WinUI net11.0-windows10.0.22621.0, x64, SelfContained=false and WindowsAppSDKSelfContained=true; 158 production package/version pairs (previously 173); 19 selected native packages. Actual runtimeconfig absent from failure artifact, so exact emitted reference shape is not established. Correct verifier's WinUI-specific assumption to permit singular or plural framework-dependent references, requiring exactly one Microsoft.NETCore.App and at most one Microsoft.WindowsDesktop.App, both 11.x, no unrecognized or duplicate names and no includedFrameworks. Persist parsed runtimeconfig diagnostics before assertion for all retargeted executables. Core and utility assertions unchanged. Do not approve unknown framework references, change production settings, or relax B4. Replacement CI pending.

## B5.2c final verified evidence

B5.2c independently verified at f642482026a59e61bcf7dfc4416d406447e6788c, [run 49077373691](https://github.com/AEnigmatrices/lively/actions/runs/49077373691), job 150964371797, artifact 16660856309 (1,949,255 bytes; SHA-256 `fa4c25946f4c9b7208e91caa59018747985d2fa32c20b8be4e6d1224813e0f4c`). Downloaded ZIP digest and ten embedded evidence fingerprints recomputed and matched. All 247 individual TRX outcomes Passed; 11 consolidated B4 and seven native checks passed. WinUI runtime-ui.json confirms net11.0 with plural `frameworks` entries Microsoft.NETCore.App and Microsoft.WindowsDesktop.App, both 11.0.0 minimum, explaining initial assertion failure. WinUI remains framework-dependent .NET with historical self-contained Windows App SDK 1.7. All four modern production executable targets now verified. 158 production/48 contract package-version pairs, zero observed advisories/audit/resolution warnings; 1,200 PE records independently tallied (448 x64 review, 410 neutral IL review, 340 alternate exclusion, two blocked); 19 native packages selected, all output records unapproved. No application execution or release approval.

## B5.2d — Modern library targets

B5.2d: retarget Gallery.Client and ML net8.0 -> net11.0; Common.Services net9.0;net472 -> net11.0;net472. Verified project references at f642482: Gallery used by WinUI and contract runner, ML by WinUI, Common.Services by Core/WinUI plus CefSharp/WebView2 (both net472). All modern consumers already use net11.0; preserve the legacy net472 leg for B6/B7. Keep package pins, LangVersion 9.0 on Common.Services, disabled acquisition/Gallery, and all production behavior unchanged. Add a fail-closed library target/output evidence check using evaluated solution inventory and actual Release DLL paths, including Common.Services net472. No new distribution approval. Existing B3/B4 checks unchanged; full Windows CI and artifact verification pending. B5.3 supported Windows App SDK and resource review follows only after B5.2d passes.
