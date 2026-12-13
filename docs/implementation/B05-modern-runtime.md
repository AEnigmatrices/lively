# B5 — Existing modern projects

Status: B5.1 independently verified; B5.2a utility retargeting implemented, CI evidence pending. Historical evidence: B4.6 commit 9502a42db98d37c1865be72b150458df89a977be, run 49072016699, artifact 16657753795. See [B4 closure](B04-security-hardening.md).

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
