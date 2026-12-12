# Stage B roadmap

All milestones initially pending. Order is dependency-driven, not rigid: record reasons for deviations. P0 safety gates precede installable experimental releases.

| ID | Milestone | Exit evidence |
| --- | --- | --- |
| B1 | Engineering foundation and documentation | Original restore and Release x64 compilation; recorded toolchain, logs and intentional exclusions |
| B2 | Compatibility and tests | Automated tests and recorded JSON/Protobuf/wallpaper contracts |
| B3 | Independent identity | Unique installer, data, IPC, startup and process ownership; upstream updater and Gallery disabled |
| B4 | Security | Archive/path containment, limits, trusted inputs, dependency risk gates; unsafe components excluded |
| B5 | Existing modern projects | Supported modern runtime, WinUI resources and relevant tests |
| B6 | Legacy executables | Six legacy projects migrated individually, no maintained executable needs Framework 4.7.2 |
| B7 | Shared convergence | Retire transitional targets, central package versions/locks, verify native gRPC removal |
| B8 | Process and service reliability | Bounded readiness/shutdown, ownership, cancellation, monitoring and failure tests |
| B9 | Storage and recovery | Atomic persistence, backups, staged installs, non-destructive import |
| B10 | Windows integration | Native signatures and ownership corrected; structural and Windows tests |
| B11 | Distribution and acceptance | Complete verified installer and interactive Windows 11 behavior |
| B12 | Optimization and stabilization | Measured improvements and final release gates |

## Priorities

P0: CI foundation, identity, secure content, unsafe service disablement, supported dependencies, verified assets, ownership isolation. P1: runtime convergence, contract tests, lifecycle, persistence, native correctness and packaging. P2: finer reliability, permissions, migration and diagnostics. P3: optional AOT, Job Objects, persistent mpv transport, telemetry centralization, performance tuning, fork updater and Gallery restoration. See [findings](audit/FINDINGS.md).

## Gates

G0 environment; G1 restore; G2 compile; G3 automated tests; G4 publish; G5 assembled distribution; G6 installation safety; G7 interactive behavior; G8 approved release. A green build is not a release. No public installable intermediate artifacts with known unresolved critical risks.
