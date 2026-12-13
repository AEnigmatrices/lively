# B8 — Process and service reliability

Status: B8.1a verified; B8.1b VLC candidate pending CI; entry checkpoint B7 complete at ab72dd0f4e20daf007e848e5b650ff511e0a897a, [run 49101955663](https://github.com/AEnigmatrices/lively/actions/runs/49101955663), artifact 16671521723. See [B7 closure](B07-shared-convergence.md).

## Scope and constraints

Retain Core/UI/player separation, all wallpaper formats, five Protobuf services/37 RPCs, JSON identifiers and JavaScript callbacks, same-user named-pipe identity, and existing owned-handle registration. Preserve all B3/B4/B7 gates, 18 committed locks and graph fingerprint. No package changes needed for entry. Tests must exercise production logic with bounded synthetic processes/fakes and no desktop mutation, network service, real wallpaper content or renderer launch. Actual desktop acceptance stays B11. No global name-based kill, PID-only reopen, unsafe fallback, swallowing of cancellation or unbounded waiting. Optional Job Objects, persistent mpv connection and performance experiments are not prerequisites.

## Current source observations at entry

Revalidated selected source at ab72dd0; historical A8/A9/A12 findings are leads, not current defect proof.

- VideoWmfProcess, VideoLibVlcPlayer, WebCefSharpProcess and WebWebView2 each use a startup TaskCompletionSource<Exception> in ShowAsync, then start through WallpaperProcessLifetime.Start. Content readiness in several players separately uses a timeout; inspect startup completion, stdout/error/exit handling and exception paths before changing. F115.
- WallpaperProcessLifetime already starts the Watchdog, registers actual launched process and attempts termination with bounded wait on registration failure. Preserve B3 ownership and replay guarantees; review existing tests before refactoring. F117–F122 partially superseded by B3.
- WinDesktopCore ResetWallpaperAsync schedules SetWallpaperAsync without awaiting at line 591; Close/Dispose adjacency in four removal paths around lines 917–978; mutation semaphore not universally applied. Check lock/reentrancy and arrangement semantics before changes. F112–F116, F129.
- ScreensaverService has existing bounded workstation lock wait; review other transition/rollback paths separately. F131–F132.
- Existing CA1416 and other compiler warnings are not suppressed; platform-specific correctness review stays B10. Actual runtime/ACL and distribution acceptance remain separate.

## Sequence

| Slice | Objective | Exit evidence |
| --- | --- | --- |
| B8.1 | Revalidate managed startup and introduce bounded readiness primitives | Characterization plus deterministic success/early exit/timeout/cancel/race tests; no real renderer launch; migrate one player first, then remaining consumers individually |
| B8.2 | Graceful close and owned process cleanup | Idempotent stop, bounded grace period, escalation only owned handle, event/stream cleanup, retry tests; preserve watchdog guarantees |
| B8.3 | Desktop mutation and attachment transaction | Serialized mutations without deadlock, attachment failure rollback, awaited reset, duplicate/span/per-display semantics preserved; simulated host tests |
| B8.4 | IPC calls, subscriptions and cancellation | Synthetic same-user pipe roundtrip, bounded connection/call/cancellation, restart/reconnect, no schema change; distinguish ACL/session acceptance not yet performed |
| B8.5 | UI/screensaver state transitions | Concurrent start/stop, failure rollback, no duplicate launches, owned processes only; deterministic tests |
| B8.6 | Background service lifecycle | Bounded monitoring loops and delay on failure; cancellation/disposal, audio/media callbacks, IPC stop ordering, privacy-aware diagnostics; no unrelated optimization |
| B8.7 | Consolidated closure | All new tests and previous gates pass; exact commit/run/artifact hashes, limitations and B9 entry recorded |

Start B8.1 by reading full current managed player startup paths and existing contract runner links. Capture characterization tests first; choose finite startup budget explicitly and document compatibility rationale. Use TimeProvider or deterministic fake completion signals where practical rather than long sleeps. Keep window readiness distinct from content readiness; timeout/exit/cancel must not permit a failed player to become active. Add one focused slice and verify CI before expanding. Do not assume static review establishes actual behavior. Revalidate F094–F134 and applicable F176–F200 with current source and tests; defer optimization-only findings to B12, unsafe/disabled external feature reactivation out of scope.

## Release restrictions

No installer build, distribution or desktop runtime approval. Native WinUI Workloads companion remains blocked; actual publish graph and external asset provenance remain B11. B7 evidence only covers the established Release x64 solution and contract configurations. Keep all release flags false.


## B8.1a — WMF window-readiness candidate

Revalidated all four managed player startup paths at f58ae2a059696aace176785ab216c27549f2aa47: each awaited an unbounded completion source after owned-process registration. WMF also ignored stdout EOF, used an unsynchronized initialization flag, and could overwrite the handle on a duplicate message before content load. Start with WMF only. New linked production primitive PlayerWindowReadiness uses asynchronous continuations and first-terminal-signal-wins outcomes (handle, failure, cancellation or timeout); zero handles rejected; late and duplicate handles cannot overwrite a terminal outcome. WMF signals early exit before watchdog cleanup, treats stdout EOF as failure while pending, cancels pending readiness on Terminate, rejects a process already exited at the end of ShowAsync, and retains the original owned-process launch and existing failure termination path. Null deserialized messages are ignored. Content readiness and existing Loaded event semantics are not deliberately changed; no public interface or IPC change. Proposed window-message budget: 30 seconds after successful owned start and stdout reader setup, deliberately separate from content/media load and existing watchdog registration; desktop compatibility of this budget remains unverified. Eleven linked contract tests cover readiness before/during wait, early exit before/during wait, zero/positive timeout, cancellation, invalid handle, duplicate/exit after ready, competing signals and infinite timeout rejection. No real renderer or desktop actions in these tests. Increase minimum expected test count from 247 to 258; no dependency/lock changes. CI pending; do not migrate VLC/Cef/WebView2 until this slice passes. Process death after readiness/attachment, concurrent desktop mutation, synchronous watchdog registration and graceful cleanup are separate B8 work; no runtime or distribution approval.


B8.1a independently verified at f1325532357854d0101f24d6aa039039913d092f, [run 49105046522](https://github.com/AEnigmatrices/lively/actions/runs/49105046522), job 151051622629, artifact 16671824100 (2,132,891 bytes; SHA-256 `640c7f7bf7d0aca4de84996da1191b83cf59b3d02db419a1af11cc67eaf6b7c0`). Recomputed ZIP digest, all ten embedded B4 evidence hashes and all 18 lock SHA-256 hashes/lengths. All 258 individual TRX outcomes Passed, including every one of the eleven new readiness tests. All eleven consolidated B4 checks passed; locked restores verified; 27 production graphs/1330 rows retain fingerprint `43348ce29a5aca16ce0a356ba262c498a4c5e137f55afbecf0c8c7859e356b12`; 87 production/45 contract package-version pairs, zero observed advisories; all 832 native output records deny distribution. No renderer/desktop execution or release approval.

B8.1b candidate: migrate only VideoLibVlcPlayer to the verified PlayerWindowReadiness primitive, 30-second window budget, duplicate/zero/late handle rejection and final process-alive check. Preserve owned process registration, VLC exit code 87 specialized WallpaperPluginException, content readiness delay, screenshot protocol and public interface. Signal exit before watchdog cleanup, with fallback general error if exit code unavailable. Close/Terminate cancel pending startup; ignore content notifications after terminal startup failure or observed exit. Unlike WMF, stdout EOF alone does not immediately fail VLC startup: EOF can precede the exit event and a premature generic failure would mask exit code 87; the exit event or existing finite readiness deadline resolves the wait. Graceful stop and content readiness cancellation/recovery remain B8.2/B8.6. No dependency changes or test-count reduction (258 required); existing eleven production-primitive tests reused, no new integration test or runtime proof of VLC event wiring claimed. CI pending; migrate CefSharp only after this checkpoint passes. No release approval.
