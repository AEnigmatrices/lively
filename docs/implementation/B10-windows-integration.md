# B10 — Windows integration

Status: entry prepared, not implemented. B1–B9 source/build/contract milestones complete (9/12). Final B9 implementation 8fa8b2d2e212077f75258459cc2cfdacfc5626d4, [run #186](https://github.com/AEnigmatrices/lively/actions/runs/49700383123), 785/785 contracts, 17 production projects, 18 locks, all 56 checks; release denied. See [B9 closure](B09-storage-recovery.md), [historical A7 audit](../audit/A07-windows-interop.md) (F076–F093) and [roadmap](../ROADMAP.md).

## Entry observations

At the exact implementation revision, Common Helpers/Pinvoke/NativeMethods.cs remains 4,192 lines, 115 matched DllImport attributes and zero LibraryImport attributes (text counts, not a repository-wide inventory). GetWindowThreadProcessId has multiple declarations; GetWindowRect returns int; inspect exact signatures/callers and documented Windows API semantics rather than assume incorrect behavior solely from types. Archive helpers introduced additional exclusive CreateDirectoryW bindings outside the central file. Prior B8 process ownership and cleanup gates, Explorer layer discovery, dispatcher/COM affinity and B9 content ownership must remain intact.

## Proposed sequence

| Slice | Work | Evidence |
| --- | --- | --- |
| B10.1 | Current inventory and characterization | Count declarations across maintained projects, map DLLs, signatures and callers, platform guards, native errors, callback and resource ownership; revalidate A7 findings |
| B10.2 | CsWin32 focused candidate | Review current supported pinned version, provenance/license, generator dependencies, SDK/TFM compatibility and precise lock/graph delta; test small family against Windows SDK metadata before caller switch |
| B10.3 | Incremental verified bindings | Select low-risk APIs first, compare marshalling, struct sizes, return/error semantics and x64 behavior; retain existing APIs when necessary; consider LibraryImport/SafeHandle where justified |
| B10.4 | Window/desktop integration | SetWindowLongPtr error handling, monitor/DPI/geometry and enumeration, preserve Explorer hosting behavior; real desktop tests required where applicable |
| B10.5 | Native ownership and COM | Audit DWM thumbnail, capture, handle lifetime, callbacks, COM interfaces and apartment/threading; preserve B8 shutdown and process ownership |
| B10.6 | Consolidated closure | All previous gates, targeted Windows contracts, precise residuals and B11 entry |

Sequence is provisional and dependency-driven. Prefer focused characterization before production changes. No mass native signature replacement, renderer rewrite, installer enablement or unconditional source generation. No package installed in this entry checkpoint. Check current external Microsoft documentation and package provenance before adoption. B11 must still establish actual payload attribution, licensing, architecture and installer/desktop acceptance; B12 measurement/stabilization remains separate.

B9 residuals relevant to native work include attribute-based directory checks and path races, exclusive directory creation declarations, and proof of renderer/process cleanup. No automatic stage sweeping or custom relocation without explicit verified ownership/recovery design. No local SDK required of owner; GitHub Windows CI only for engineering evidence, real interactive acceptance later. Release remains blocked.
