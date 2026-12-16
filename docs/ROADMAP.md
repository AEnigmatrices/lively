# Stage B roadmap

Current: B1–B9 complete at source/build/contract scope (9/12); B10 entry prepared. See [B8 evidence](implementation/B08-process-reliability.md), [B9 closure](implementation/B09-storage-recovery.md) and [B10 entry](implementation/B10-windows-integration.md). No release approval. Order is dependency-driven, not rigid: record reasons for deviations. P0 safety gates precede installable experimental releases.

| ID | Milestone | Exit evidence |
| --- | --- | --- |
| B1 | Engineering foundation and documentation | Original restore and Release x64 compilation; recorded toolchain, logs and intentional exclusions |
| B2 | Compatibility and tests | Automated tests and recorded JSON/Protobuf/wallpaper contracts |
| B3 | Independent identity | Unique installer, data, IPC, startup and process ownership; upstream updater and Gallery disabled |
| B4 | Security | Archive/path containment, limits, trusted inputs, dependency risk gates; unsafe components excluded |
| B5 | Existing modern projects | Supported modern runtime, WinUI resources and relevant tests |
| B6 | Legacy executables | Six legacy projects migrated individually, no maintained executable needs Framework 4.7.2 |
| B7 | Shared convergence | Retire transitional targets, central package versions/locks, verify native gRPC removal |
| B8 | Process and service reliability | Bounded readiness/shutdown, ownership, cancellation, monitoring and failure tests; deterministic timing evaluation in B8.6 |
| B9 | Storage and recovery | Atomic persistence, backups, staged installs, non-destructive import; compatibility-first System.Text.Json evaluation |
| B10 | Windows integration | Native signatures and ownership corrected; prioritized CsWin32 evaluation and incremental generated bindings; structural and Windows tests |
| B11 | Distribution and acceptance | Complete verified installer, final dependency and generated-artifact review, and interactive Windows 11 behavior |
| B12 | Optimization and stabilization | Measured improvements, benchmark tooling and CLI/AOT evaluations where justified; final release gates |

## Priorities

P0: CI foundation, identity, secure content, unsafe service disablement, supported dependencies, verified assets, ownership isolation. P1: runtime convergence, contract tests, lifecycle, persistence, native correctness and packaging. P2: finer reliability, permissions, migration and diagnostics. P3: optional AOT, Job Objects, persistent mpv transport, telemetry centralization, performance tuning, fork updater and Gallery restoration. See [findings](audit/FINDINGS.md).

## Modern library and platform adoption plan — 2026-12-14

The owner requested incorporating the library recommendations into the roadmap. This approves their staged evaluation, not blanket dependency installation, framework replacement, or release approval. The existing 12-milestone order and safety priorities remain unchanged. Prefer maintained platform features and smaller dependency surfaces over additional abstractions. A documented decision to retain the existing implementation after evaluation is a valid outcome; no library must be adopted solely because it is newer.

| Milestone | Candidate | Priority / disposition | Evaluation and exit evidence |
| --- | --- | --- | --- |
| B8.5 | Existing transition/ownership helpers | Continue unchanged | Finish screensaver and UI state transitions without new dependency scope. |
| B8.6 | Built-in TimeProvider and PeriodicTimer; Microsoft.Extensions.TimeProvider.Testing (FakeTimeProvider) | High; test-only package preferred | Inject time into appropriate monitoring, retry and idle-scheduling policies; test elapsed time, cancellation, bounded waits, non-overlapping ticks and stop behavior without wall-clock sleeps where feasible. Preserve dispatcher affinity and real-clock Windows integration tests. |
| B8.6 | Microsoft.Extensions.Hosting / IHostedService / BackgroundService | Conditional | Evaluate for isolated background services only. Retain explicit Core/dispatcher, RPC, player and watchdog shutdown ordering and ownership. Do not introduce Generic Host across the application without a separate justified decision. |
| B8.6 / B12 | Polly v8; Microsoft.Extensions.Http.Resilience | Conditional, as needed | Prefer existing explicit bounded lifecycle helpers when sufficient. Apply retry/backoff only to demonstrated idempotent operations or explicitly safe cases. HTTP resilience is relevant only when supported network features warrant it; do not re-enable disabled Gallery/updater. Never automatically retry uncertain mutating RPCs or interactive create/edit calls. |
| B9 | Built-in System.Text.Json and source generation | High, compatibility-first | Establish old/new serialization characterization against existing JSON fixtures and actual converters, fields, numeric IDs, null/default handling, casing, paths and legacy input. Pilot isolated internal configuration or utility types; preserve Newtonsoft.Json wherever migration would alter observable contracts. Atomic replacement, backup and non-destructive recovery are independent requirements, not provided by a serializer switch. |
| B9 | System.IO.Compression | Conditional replacement | Evaluate replacing SharpZipLib only for supported archive formats and behavior; preserve traversal/symlink/reparse, size/count limits, staged extraction and all B4 security contracts. No format support regression. |
| B10 | Microsoft.Windows.CsWin32 | Highest-priority new library evaluation; build-time generator | Pilot a small native API family against SDK metadata; verify architecture, marshalling, error semantics, callbacks, struct layout, handle ownership and lifetime before switching callers. Use LibraryImport/SafeHandle where appropriate and supported. Incrementally retire verified handwritten declarations; retain custom bindings where needed. Do not mass-replace native APIs without evidence. |
| B11 | Adopted packages and generated code | Mandatory integration review | Reconcile locked restores, graph/asset inventory, licenses, redistributables, runtime footprint, generated interop and final installer/native acceptance. Preserve all identity/security/distribution gates. |
| B12 | BenchmarkDotNet | High for measured optimization; development-only | Isolated non-distributed benchmarks with documented baseline, workload, environment, timing and allocations; prioritize metadata, image/ML paths, monitoring, serialization or IPC as profiling warrants. Real desktop performance needs representative Windows measurements, not only microbenchmarks. |
| B12 (or isolated utility earlier if justified) | System.CommandLine | Conditional replacement for CommandLineParser | Characterize exact existing command syntax, arguments, defaults, errors, automation and Windows screensaver invocation; retain compatible behavior before removing old parser. |
| B12 (or isolated utility where justified) | CliWrap | Conditional | Evaluate only for suitable isolated subprocess execution; do not replace retained-handle UI/player/watchdog ownership, renderer protocols or native readiness/cleanup without equivalent evidence. |
| B12 | Selective Native AOT and built-in allocation/diagnostic improvements | Existing optional experiments | Preserve [ADR-014](decisions/ADR-014.md); evaluate independent Watchdog/screensaver utilities after compatible serialization/interop and measure startup, memory and footprint. No unconditional AOT. |

### Existing platform capabilities

Prefer the framework-provided implementations of TimeProvider, PeriodicTimer, Channels, Pipelines, IAsyncDisposable, LibraryImport, SafeHandle, System.Buffers and System.Diagnostics.Metrics where a specific problem warrants them. Some are already in use. Pipelines and buffer pooling require framing, cancellation and ownership contracts; asynchronous disposal does not itself guarantee bounded native termination. Local metrics must be privacy-aware and must not silently add external telemetry. Avoid converting dispatcher-dependent timers or native callbacks to workers without checking thread affinity.

### Baseline and retention

At reviewed revision `e2f33f2cf2c04ff369570bf624fc4fbc4ab81f8d`, `src/Lively/Directory.Packages.props` already contains modern CommunityToolkit.Mvvm/WinUI, Windows App SDK, WinUIEx, WebView2, Google.Protobuf, GrpcDotNetNamedPipes, NLog, Win2D, ONNX Runtime, NAudio and LibVLCSharp; mpv remains a native renderer. Preserve these unless a specific demonstrated deficiency merits a separately reviewed replacement. No rewrite, new UI stack, IPC protocol migration, database or broad renderer substitution. Current `NativeMethods.cs` has 4,192 lines and 115 DllImport declarations (zero LibraryImport declarations); this makes B10 a particularly valuable generator evaluation, not a promise of deleting all those lines. Current JsonStorage<T> uses Newtonsoft.Json direct file writes; B9 must fix persistence independently of library selection.

### Dependency and verification policy

Before any addition or replacement: record a focused candidate decision, current maintenance/support, license and provenance, exact reviewed version, Windows x64/.NET/SDK compatibility, dependencies (including generator/tooling), runtime/distribution impact, and rollback strategy. Prefer test/build-only dependencies where possible; check their assets do not enter application distribution. Use central package management for production projects and exact reviewed test/tool pins. Review intentional lock and graph changes against the previous verified baseline; update the expected graph or inventory only with documented precise deltas and passing security/convergence checks, never to mask unexplained changes. Require locked restore, Release x64 compilation, all prior and new compatibility contracts, advisory and asset verification, and subsequent native/installer acceptance as applicable. Keep B3/B4/B7 gates and release blocks; no changes to dependencies, versions, code, tests or workflows are made by this roadmap update.

Reference entry points: [CsWin32](https://github.com/microsoft/CsWin32), [TimeProvider testing](https://learn.microsoft.com/en-us/dotnet/core/extensions/timeprovider-testing), [System.Text.Json](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json-overview), [System.CommandLine](https://learn.microsoft.com/en-us/dotnet/standard/commandline/), [BenchmarkDotNet](https://benchmarkdotnet.org/). Revalidate current versions and documentation at adoption time.

## Gates

G0 environment; G1 restore; G2 compile; G3 automated tests; G4 publish; G5 assembled distribution; G6 installation safety; G7 interactive behavior; G8 approved release. A green build is not a release. No public installable intermediate artifacts with known unresolved critical risks.
