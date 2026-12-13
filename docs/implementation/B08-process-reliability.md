# B8 — Process and service reliability

Status: B8.1a WMF readiness candidate; CI pending; entry checkpoint B7 complete at ab72dd0f4e20daf007e848e5b650ff511e0a897a, [run 49101955663](https://github.com/AEnigmatrices/lively/actions/runs/49101955663), artifact 16671521723. See [B7 closure](B07-shared-convergence.md).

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
