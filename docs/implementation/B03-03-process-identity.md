# B3.3 — Process and utility identity

Status: B3.3 source/contract checkpoint complete; all slices and executable output identities CI verified. Previous B3.2 checkpoint d5064ee, run 48978448056, 95/95 verified.

## Screensaver standalone launcher

- Linked Models/ForkIdentity.cs into the legacy screensaver project (no project/package dependency). Output assembly name AEnigmatrices.Lively.Screensaver; RootNamespace unchanged.
- Uses fork Core mutex, new GUID's exact x64 Inno registry key (one closing brace), expected fork Core filename. Removes Store activation and x86 registry fallback; historical COM source is retained uncompiled. Reads registry only.
- Conservative launch policy: only the standard fork root under LocalAppData/Programs (HKCU) or Program Files (HKLM), absolute local drive path, existing directory chain without reparse points, exact expected executable filename and no executable reparse point. Invalid HKCU registration does not fall through to machine registration. Launch without shell or PATH lookup; malformed preview arguments rejected.
- Custom install locations deliberately unsupported at this checkpoint; reconcile with B3.4 installer policy before release. File identity/signature and TOCTOU resistance are not established by path checks. No elevation or install security claim.
- Current Core still uses its historical executable name and installer still has historical AppId. Launcher intentionally fails closed rather than run either historical application. Never run an intermediate build.
- Seven new tests (102 expected) cover identifier contract, expected/missing executable, wrong roots, and invalid registrations. Synthetic placeholder files only; no real registry modifications or launches. Reparse/Windows path acceptance and actual screensaver behavior remain to be tested.

## Next

Watchdog slice below. Next register owned UI processes and address readiness/restart gaps; align other executable names/launchers before closing B3.3. Installer and upstream services remain release blockers.

## Screensaver CI evidence

[Run 48979168485](https://github.com/AEnigmatrices/lively/actions/runs/48979168485), commit 7d2f3f65f1bc226a07a24276c83014f014d38690, job 150647575177. Full build, 102/102 TRX outcomes Passed, zero failed/not executed. Artifact 16618418560, 1,717,585 bytes, SHA-256 `889222b7112503a70ca0e526e74a1a20e952bfda8f989db28bb7e49d48ae53f1` matches GitHub; run.txt commit matched.

## Watchdog owned-handle slice

Source commit [1ca6150](https://github.com/AEnigmatrices/lively/commit/1ca6150593a01a2a5e6547cfaa688a2d5afd6fd8), [run 48980956883](https://github.com/AEnigmatrices/lively/actions/runs/48980956883) queued at first check.

- Watchdog output and Core launch path agree on AEnigmatrices.Lively.Watchdog.exe. No framework or package changes. Core duplicates its actual process handle for parent wait (SYNCHRONIZE) and actual launched wallpaper process handles for cleanup (SYNCHRONIZE | PROCESS_TERMINATE). No PID reopen, global name scan, or desktop settings mutation. Opaque registration GUIDs are used for removal; synchronized handle collection closes on remove/clear/dispose. Private redirected stdin protocol changed in lockstep; no external wallpaper IPC format change.
- Core uses actual Process objects exposed by seven process-backed wallpaper implementations rather than numeric PID registration. Watchdog waits for transferred parent handle, drains stdin for bounded 500 ms after exit, then terminates only still-running registered handles. EOF/malformed fields do not imply ownership. Startup failures can retry; running state checks actual process state.
- Deliberate intermediate limitation: global UI killing is removed; UI crash cleanup not yet replaced. Next register exact Core-launched UI handles, separate wallpaper clear/removal from UI registrations. Wallpaper registration still occurs after readiness; a crash before that can leave a child. Watchdog crash/restart loses registrations; re-registration, graceful shutdown, acknowledgement and robust input/cleanup failure handling belong to subsequent B3.3/B8. Transferred but undelivered handles can remain until watchdog exits. Private protocol is not an authentication mechanism. Do not run/distribute intermediate binaries.
- Four new tests (106 expected), including real Windows handle duplication to test process and termination of a test-owned child only, preservation of another child, removal and clear releasing handles without termination. Test children launched explicitly with redirected input; never enumerate or terminate unrelated processes. No whole-Core/Watchdog integration launch or cross-session behavior claimed. Findings F104/F117–F121 partially addressed, remain open for runtime evidence.

## First watchdog CI attempt

[Run 48980956883](https://github.com/AEnigmatrices/lively/actions/runs/48980956883), source commit 1ca6150593a01a2a5e6547cfaa688a2d5afd6fd8, job 150653457792: identity inventory stopped at Collect-IdentityReferences.ps1:77 because the watchdog entrypoint no longer matched historical tokens. SDK installation, compilation and contract execution skipped. Expanded process-ownership patterns to include DuplicateHandle, SafeProcessHandle, WaitForSingleObject and OwnedProcessHandles; retained all six existing positive controls, adding extracted OwnedProcessHandles.cs and WatchdogHandleTransfer.cs. No production or test changes, no suppressed errors; replacement CI pending.

## Replacement watchdog CI evidence

[Run 48981180210](https://github.com/AEnigmatrices/lively/actions/runs/48981180210), commit a7fcf0ceea68c1cc660f185b0fefaa3096547fef, job 150654167867: inventory, full Release x64 build and 106/106 individual TRX outcomes Passed. Artifact 16619766381, 1,701,890 bytes, SHA-256 `9d0bf622e57c2faadc67dc8f2bba78bf7df1f03d70f301be1f57026c323a9b46` matched GitHub; run.txt commit matched. All four new watchdog tests passed.

## UI ownership slice

- RunnerService tracks actual launched main and tray-widget processes; starts watchdog before launch, registers immediately after Process.Start and stops only that child on registration failure. Registration success currently means handle transfer and pipe write succeeded, not acknowledgement. Exit cleanup uses the exact event sender; old events cannot reset a replacement main UI. Restart refuses replacement when stopping the prior main UI fails. Dispose attempts bounded stop of all owned UI children, including widgets. Window readiness wait now bounded. No global process scan.
- Wallpaper close no longer clears all registrations or removes them before requesting asynchronous close. Actual wallpaper exit releases the exact process registration. UI registration survives wallpaper changes. Historical CLR protocol and test remain for now, but Core wallpaper paths no longer call it.
- Three tests (109 expected) exercise live/untracked UI release rejection, exited-main release preserving widget registration, and independent wallpaper removal preserving UI cleanup. Controlled synthetic children only; no WinUI or desktop startup in tests.
- Pending: real RunnerService event/shutdown and tray acceptance, watchdog acknowledgement and restart/re-registration, wallpaper registration earlier than readiness, full process tree ownership. A process can exit in the registration window; failed transfer is logged and UI start fails closed. No executable name changes in this slice. No installer, runtime execution or release approved.

## UI ownership CI evidence

[Run 48981929485](https://github.com/AEnigmatrices/lively/actions/runs/48981929485), commit 04a827062973c5e03aa4f23c76bbbd013ba1f742, job 150656568051: inventory, full Release x64 build, 109/109 TRX outcomes Passed, zero failed/not executed. Artifact 16620730472, 1,703,950 bytes, SHA-256 `6c894b83e1183ddbe481df553ab9851e2364cf04ed5581a39ec54d1148a3c29b` independently matched GitHub; run.txt commit matched. All three new UI ownership cases passed.

## Wallpaper launch-time ownership slice

Source commit [80acea6](https://github.com/AEnigmatrices/lively/commit/80acea6a89c8f7a081b3a27bd39c8187233392c9), [run 48982720602](https://github.com/AEnigmatrices/lively/actions/runs/48982720602) in progress at first check.

- WallpaperPluginFactory supplies the singleton watchdog to all seven process-backed player implementations, including factory-created preview and screensaver instances. The shared launch helper checks availability before Process.Start, transfers the actual Process handle immediately after successful launch (before window or IPC readiness waits), and attempts bounded termination of only that child if registration fails. Missing watchdog fails closed. Existing player termination/error handling remains in place. No PID lookup or name fallback.
- Every process-backed player's actual exit handler unregisters its own process before disposing it. Removed late registration from WinDesktopCore and its redundant exit-time removal. No changes to non-process players or external wallpaper protocol.
- Three new tests (112 expected) check actual child registration before the helper returns, refusal to start without a watchdog, and termination of only the launched child on rejected registration. Controlled synthetic children with fake watchdog, not actual player or whole-watchdog integration. The existing Windows handle tests remain unchanged.
- Remaining: unavoidable non-atomic start/transfer window without a stronger launch primitive; explicit receipt acknowledgement, watchdog restart/re-registration and supervision, exit/registration races, full descendant ownership, actual preview/screensaver/desktop acceptance. WinDesktopCore still has an unused watchdog injection to clean up. No installable output or runtime launch authorized.

## Wallpaper launch-time CI evidence

[Run 48982720602](https://github.com/AEnigmatrices/lively/actions/runs/48982720602), commit 80acea6a89c8f7a081b3a27bd39c8187233392c9, job 150659115801: inventory and Release x64 build successful, 112/112 individual TRX outcomes Passed. Artifact 16620985285, 1,655,237 bytes, SHA-256 `8ec610dbe8f289b49f4bbf34b4ada27ad02208fe53da7d3b083c8988ffd7d98c` independently matched GitHub; run.txt commit matched. All three launch tests passed.

## Acknowledged watchdog recovery slice

Source commit [2fa095c](https://github.com/AEnigmatrices/lively/commit/2fa095c3f0732f9f8cb372de6c50c53512c5f80a), [run 48983450276](https://github.com/AEnigmatrices/lively/actions/runs/48983450276) in progress at first check.

- Private protocol v2 adds READY, exact registration/removal GUID acknowledgements and clear acknowledgement. Utility applies commands before replying and rejects invalid/closed/exited registrations. Core requires exact response and bounds each write/read exchange to two seconds; timeout, EOF or mismatch invalidates the transport. No reuse of a failed transport; Core attempts to retire only its actual launched watchdog and refuses replacement if it cannot confirm exit. No global name/PID lookup.
- Core retains independent limited-access kernel handles for accepted registrations. A five-second periodic recovery check while registrations remain restarts an unhealthy/exited watchdog and retransfers still-live handles, pruning exited entries. Recovery also runs on demand before launch/registration. Core serializes changes; timer skips busy gate, normal disposal stops recovery and preserves the watchdog's independent handles for parent-exit cleanup. No change to wallpaper content or external IPC contracts.
- Seven added contract cases (119 expected): retained-handle replay across two simulated ownership collections, command application/acknowledgement, exact acknowledgement, three missing/wrong responses, and silent reader timeout. Real Windows handles and synthetic child processes, in-process command application and simulated transport. Not a full separate watchdog process fault-injection test.
- Remaining limitations: no atomic create/transfer, full descendant ownership, real desktop acceptance, full transport fault injection, or periodic heartbeat for an alive but hung idle watchdog (detected on subsequent commands). Recovery timeout is per exchange, not an aggregate bound for an arbitrary number of registrations. Timeout-induced watchdog retirement/restart temporarily interrupts protection. Full lifecycle and failure tests remain B8/B11, and identity/installer/service gates remain open. No installable output.

## Acknowledged recovery CI evidence

[Run 48983450276](https://github.com/AEnigmatrices/lively/actions/runs/48983450276), commit 2fa095c3f0732f9f8cb372de6c50c53512c5f80a, job 150661397351: inventory, Release x64 build and 119/119 individual TRX outcomes Passed. Artifact 16620866589, 1,708,945 bytes, SHA-256 `7ddc9e58e6201167bc3ed0c5568ef2d710c5bd4ddc588c9956df12c64bce1d15` independently matched GitHub; run.txt commit matched. All seven recovery cases passed.

## Managed executable identity slice

Source commit [62bd429](https://github.com/AEnigmatrices/lively/commit/62bd429869ab85e3feacd78bd536c35959638f62), [run 48984204992](https://github.com/AEnigmatrices/lively/actions/runs/48984204992) queued at first check.

- Eight remaining managed executable projects now use explicit AssemblyName matching the existing identity contract (Core, UI, CLI, ConsoleDemo, CefSharp, WebView2, WMF, LibVLC). Prior watchdog/screensaver names retained. RootNamespace explicitly preserved wherever it had previously been implicit. No namespace, shared library assembly, resource key, project GUID, native renderer name or package version change. Reviewed Core WPF pack URIs are assembly-relative rather than old assembly-qualified references; runtime resource loading still unverified.
- Central ForkIdentity defines all ten managed executable names. Common player paths use the new names (corrects WMF mismatch), native mpv.exe/vlc.exe unchanged. RunnerService uses only the unpackaged plugins/UI path and refuses packaged launch. WinUI missing-Core message names the fork executable. WebView2 per-player cache subdirectory follows the new assembly basename under the already isolated fork root.
- Two new contracts (121 expected) check all ten names against the JSON contract and managed/native player launch paths. New Test-ExecutableIdentity.ps1 verifies actual build outputs for all ten projects, four modern apphost/dll/deps/runtimeconfig sets and managed assembly metadata without executing binaries, writes executable-identities.json. Exact historical Release x64 output directory mappings taken from verified build.txt, including LibVLC AnyCPU output. CI invokes this gate before the tests. No distribution or publish.
- Remaining: historical x64/x86 installers and MSIX manifest still reference upstream; B3.4 must exclude or replace active paths, never execute either installer. Build-output checks are not assembled distribution checks; native assets, resource loading, process launch, custom roots and interactive acceptance remain outstanding. No user-facing binaries or final branding/version approved.

## Managed executable identity CI evidence and B3.3 closure

[Run 48984204992](https://github.com/AEnigmatrices/lively/actions/runs/48984204992), commit 62bd429869ab85e3feacd78bd536c35959638f62, job 150663807789: full Release x64 build, 121/121 individual TRX outcomes Passed, zero failed/skipped. Artifact 16620339000, 1,675,689 bytes, SHA-256 `6e443ba401a87fc4a7b92acc8feded68021e46e83b10ba587f8633d5d0198629` matched GitHub; run.txt commit matched. executable-identities.json records all ten expected names and assembly metadata, including all four modern companion sets. Residual historical Lively.exe tokens in inventory confined to x64/x86 installer and Store manifest; historical assembly title/product metadata and native renderer names retained. B3.3 source/contract complete; actual application resource loading, integrated fault injection, descendant ownership and Windows interactive acceptance remain open B8/B11. Next B3.4.
