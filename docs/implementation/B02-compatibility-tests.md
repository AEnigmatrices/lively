# B2 — Compatibility and test infrastructure

Status: initial suite introduced and verified (35/35 passed). B2 remains in progress. B1 historical baseline completed at 9d431213ae444fb0fff4f241bbc95af441543c2a. No application code changes.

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
