# B2 — Compatibility and test infrastructure

Status: initial suite introduced, CI verification pending. B1 historical baseline completed at 9d431213ae444fb0fff4f241bbc95af441543c2a. No application code changes.

## Initial contract suite

MSTest.Sdk 3.10.4, targeting net9.0 to match historical SDK 9.0.321. Stable release reference: https://github.com/microsoft/testfx/releases/tag/v3.10.4. Uses Microsoft.Testing.Platform executable runner via dotnet run, not .NET 10+ global.json runner selection. Exact package restore, test execution and report generation must be verified by CI.

35 expected cases: 20 numeric IDs and converter dispatches; uniqueness of baseline IDs; long HWND serialization; Unicode/escaped newline; nine wallpaper controls with derived dictionary names; real bundled mpv file and legacy slider defaults; value loading excluding buttons/labels; unsupported control rejection. References real Common and Models assemblies. No desktop access, native rendering or network activity during tests. Synthetic fixture plus linked actual mpv asset.

New source observation F265: LivelySystemInformation constructor passes MessageType.cmd_reload instead of lsp_perfcntr. Incoming ID 10 dispatch is still tested, but the incorrect outbound ID is deliberately not asserted as a compatibility contract. Investigate use and correct with regression test in a focused subsequent change. Do not claim runtime impact until traced.

CI: explicit restore/build/run, minimum 35 tests, TRX counters gate all passing, diagnostic artifact only. Test infrastructure runs after baseline solution. No test results yet. Next: verify CI, fix test harness issues (not app behavior), extend generated Protobuf descriptors and settings/serialization characterization. G3 remains pending.
