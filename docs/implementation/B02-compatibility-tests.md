# B2 — Compatibility and test infrastructure

Status: Complete. Initial compatibility suite verified (81/81 passed). B1 historical baseline completed at 9d431213ae444fb0fff4f241bbc95af441543c2a. No application code changes.

## Initial contract suite

MSTest.Sdk 3.10.4, targeting net9.0 to match historical SDK 9.0.321. Stable release reference: https://github.com/microsoft/testfx/releases/tag/v3.10.4. Uses Microsoft.Testing.Platform executable runner via dotnet run, not .NET 10+ global.json runner selection. Package restore, test execution and report generation verified in the initial CI run.

35 expected cases: 20 numeric IDs and converter dispatches; uniqueness of baseline IDs; long HWND serialization; Unicode/escaped newline; nine wallpaper controls with derived dictionary names; real bundled mpv file and legacy slider defaults; value loading excluding buttons/labels; unsupported control rejection. References real Common and Models assemblies. No desktop access, native rendering or network activity during tests. Synthetic fixture plus linked actual mpv asset.

New source observation F265: LivelySystemInformation constructor passes MessageType.cmd_reload instead of lsp_perfcntr. Incoming ID 10 dispatch is still tested, but the incorrect outbound ID is deliberately not asserted as a compatibility contract. Investigate use and correct with regression test in a focused subsequent change. Do not claim runtime impact until traced.

CI: explicit restore/build/run, minimum 35 tests, TRX counters gate all passing, diagnostic artifact only. Test infrastructure runs after baseline solution. Initial suite passed; next extend generated Protobuf descriptors and settings/serialization characterization. G3 initial contract subset verified; broader release test gate remains pending.

## B2.2 — First execution evidence (2026-12-12)

- [Run 48970321183](https://github.com/AEnigmatrices/lively/actions/runs/48970321183), job 150619405608, commit 92bf3f6706835118d464cb2337f62e3b79138cdf. All workflow steps succeeded. All 17 production projects compiled; inventory remains 180 resolved package/version pairs (production solution only).
- Test host net9.0/x64, MSTest.Sdk 3.10.4 and Microsoft.Testing.Platform executable runner. 35 discovered/executed/passed, 0 failed/skipped/not executed. Runner reported 452 ms test duration. No harness fixes required.
- Downloaded [artifact 16615311462](https://github.com/AEnigmatrices/lively/actions/runs/48970321183/artifacts/16615311462), 1,587,912 bytes. Independently computed ZIP SHA-256 cc513cc8ffd19af76cc31330fae5075487d9dd9e7a5e00db88e68e0a4d7af5bb matches GitHub metadata. Parsed TRX SHA-256 f626cbbb108be79d406bea42b7357b1ef84865b1ee53cfcbce8bb042f90a79de; all 35 individual UnitTestResult elements Passed. Expiration 2026-12-19 11:48:54 UTC. Raw archive and machine-specific TRX not committed.
- MSTEST0039 recommends Assert.ThrowsExactly over Assert.ThrowsException in WallpaperControlContractTests. Nonblocking; replace in next test change, preserving exact exception assertion. Existing application warnings remain.
- F265 remains open: ID 10 incoming dispatch tested; incorrect constructor discriminator not asserted as required behavior. No production source modifications or runtime-impact claim.

Next B2.3: generated Protobuf descriptors for all five schemas/services, 37 RPCs and baseline field numbers/types/streaming direction. Use production Grpc.Common assembly and durable normalized fixture; do not merely compare source text. Expand settings and wallpaper metadata tests after verification. Update expected minimum case count and verify new TRX. G3 release-level coverage still incomplete.

## B2.3 — Generated Protobuf contract fixtures (2026-12-12)

Added production Grpc.Common project reference and ProtobufContractTests. Five independently captured normalized fixtures from original source bbffe033a85e5b4b6f65e127bd01efef72ffa703; compare the compiled generated descriptor records with the fixtures rather than comparing mutable source files. Inventory test checks 5 services, 37 methods (31 unary / 6 server-streaming, no client-streaming), 33 messages, 175 fields (74 settings), 26 enums and 122 enum values, 5 deprecated fields and 1 deprecated RPC. Normalization preserves names, numbers, scalar/reference types, cardinality, streaming direction, import/package/syntax and deprecation/proto3-optional flags. Unsupported nested/oneof/reservation/extension additions require review. Fixtures are strict, including compatible additions; not a complete descriptor encoding or runtime transport test.

Six new cases; CI minimum increased from 35 to 41. Replaced previous MSTEST0039 assertion with Assert.ThrowsExactly. No production schema/project/runtime edits. New suite verified below.

## B2.3 verification

[Run 48971287066](https://github.com/AEnigmatrices/lively/actions/runs/48971287066), job 150622475213, commit 102c965888c497e24112f32434848b2dbf51fbbc. All steps passed; 41/41 cases passed, zero failed/skipped, 500 ms reported. [Artifact 16615208821](https://github.com/AEnigmatrices/lively/actions/runs/48971287066/artifacts/16615208821) downloaded, ZIP SHA-256 1a8f631366cae6c6c78c8dc6d0714d27b1b19dde8d01ab0a50039135137137e9 matches metadata; TRX SHA-256 497fbc898f8ee22b63c90515771591adec0f54de4f1dc58ed9a0f3e6f633d8b6, all 41 individual outcomes Passed. Expires 2026-12-19 12:00:23 UTC. No MSTEST0039 observed. No source fixes.

## B2.4 — Settings and serialization

20 new cases: 12 selected persisted enum number contracts and eight settings/storage/app-rule cases. 86 baseline property names from original SettingsModel, partial synthetic historical-style settings fixture with nested monitor geometry and explicit nulls, omitted defaults, file roundtrip and numeric JSON, null/malformed/missing file rejection, app-rule order and values. Actual Models and JsonStorage assemblies; unique temporary directories, no production data paths or UserSettingsService construction. Do not freeze startup/identity paths or external URL defaults. This is not crash-safe persistence, service recovery, settings RPC mapping, or full historical-version compatibility verification. CI minimum 61. Initial run failed one case; see correction below.

### B2.4 first execution and fixture correction

[Run 48972036724](https://github.com/AEnigmatrices/lively/actions/runs/48972036724), job 150624825397, commit 837c41f47dc5f2d5c851aa9687015b430a07f7ad: original restore/build/inventory succeeded; test project built and executed 61 cases, 60 passed, 1 failed, 0 skipped (549 ms). HistoricalSettingsFixturePreservesExplicitValues threw Newtonsoft.Json.JsonSerializationException: System.Drawing.Rectangle requires a JSON string, not an object. Test runner exit 2; CI correctly failed. Diagnostic artifact [16616335967](https://github.com/AEnigmatrices/lively/actions/runs/48972036724/artifacts/16616335967) uploaded; evidence from job logs, archive not independently examined.

Cause: synthetic test fixture was authored with object-shaped Bounds and WorkingArea. Correct fixture to comma-separated X, Y, Width, Height strings and extend existing case to assert production writer string representation and reread geometry. No assertions removed, no tests skipped, minimum stays 61, no application change. Corrected run passed; see below. Treat format as a compatibility detail to preserve; object-form support is not a baseline requirement.

### B2.4 corrected execution

[Run 48972514078](https://github.com/AEnigmatrices/lively/actions/runs/48972514078), job 150626347859, commit 418a6ec519682260fdb2ea89215fba7ec764bed1. All workflow steps passed. CI TRX counter validation and retrieved job logs report 61/61 passed, zero failed/skipped, 574 ms. Corrected rectangle read/write/reread verified. [Artifact 16616082166](https://github.com/AEnigmatrices/lively/actions/runs/48972514078/artifacts/16616082166), 1,655,786 bytes, GitHub-reported SHA-256 bf1fca95983bbb8d6b3137b1363d570a4ed965361a7abc9551fa674289f419a6, expires 2026-12-19 12:13:43 UTC. Archive not independently unpacked for this run; evidence is job log and artifact metadata.

## B2.5 — Wallpaper metadata and layouts

20 new cases: 12 wallpaper category numeric IDs and classification contracts, eight metadata/storage/factory/layout cases. Synthetic 15-key LivelyInfo fixture, minimal defaults, portable path and preview/thumbnail behavior, explicit external reference with legacy thumbnail basename, online reference (no network access), missing metadata rejection, legacy LivelyScreen desktop layout and screensaver arrangement roundtrips. All filesystem writes to generated temporary directories; no native thumbnails, launch, archive traversal, or real desktop. Production Models, Common and factory used. CI minimum 81, verified below. No production changes. Security/path containment, transactional persistence, real IPC and native desktop testing remain later milestones.

## B2.6 — Final checkpoint (2026-12-12)

- [Run 48973197831](https://github.com/AEnigmatrices/lively/actions/runs/48973197831), job 150628525567, commit 73ae7674dbea6002aaf768ac09f0960ecd25961d: all workflow steps succeeded. 17 production projects compiled; inventory 180 distinct production package/version pairs.
- 81 discovered/executed/passed; 0 failed, skipped, not executed, timeouts or aborted. Runner reported 635 ms. Downloaded [artifact 16616820056](https://github.com/AEnigmatrices/lively/actions/runs/48973197831/artifacts/16616820056), 1,646,716 bytes. Independently computed ZIP SHA-256 eaef64e1be78ab658d79552732277f8a5c9cbec3fd314616899fcd12c3f77f81 matches metadata. Extracted TRX SHA-256 85a02be40319cf6ebf6011f7a16bcf636bf37970470f7d80dc9c0e27455d5902; checked every one of 81 UnitTestResult elements Passed, consistent with counters. Artifact expires 2026-12-19 12:20:59 UTC.
- Coverage: JSON IPC 23; wallpaper customization 12; Protobuf 6; settings/storage 20; metadata/layout 20. Five schema fixtures / 414 records; 86 baseline settings properties; 12 selected settings enum types (44 named values), 12 wallpaper categories and 15 metadata properties. No app tests suppressed or skipped.
- Compared all 786 tracked blobs in src/, assets/, resources/, schemas/ against original baseline bbffe033a85e5b4b6f65e127bd01efef72ffa703: identical. No original application modifications during B1/B2.
- One initial B2.4 test failure was corrected by matching actual Rectangle serialization and strengthening roundtrip assertions. F265 remains a source observation, not fixed. Existing dependency/compiler warnings remain; no broad release approval. G3 initial characterization subset passed; runtime IPC, ownership, archive security, service recovery, native UI/rendering, installation and performance tests are outstanding.

B2 complete (6/6 steps). Adopt MSTest.Sdk 3.10.4 / Microsoft.Testing.Platform for historical test infrastructure on evidence; revisit versions during runtime migration. Next B3 identity isolation; see [plan](B03-identity-isolation.md).
