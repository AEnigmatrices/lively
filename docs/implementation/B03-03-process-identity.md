# B3.3 — Process and utility identity

Status: screensaver and watchdog slices CI verified; UI ownership slice implemented, CI pending. Previous B3.2 checkpoint d5064ee, run 48978448056, 95/95 verified.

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
