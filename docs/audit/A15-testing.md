# A15 — Testing infrastructure

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

No test projects; existing interfaces offer seams, but concrete native calls and paths remain. Schema eight types vs nine at runtime, mpv fixture mismatch. Proposed MSTest/MTP, isolated tests, simulated player, HTTP fake and native structural verification. Actual interactive acceptance remains necessary.

## Findings

- **F244** — No dedicated automated test infrastructure.
- **F245** — Existing interfaces provide test seams.
- **F246** — Core direct native calls/concrete message windows.
- **F247** — Settings hardcoded paths and constructor file operations.
- **F248** — Schema supports fewer controls than runtime.
- **F249** — Bundled mpv properties inconsistent with schema.
- **F250** — Slider schema/runtime defaults differ.
- **F251** — DisplayMonitor equality null handling defect.
- **F252** — DisplayMonitor equality/hash consistency concern.
- **F253** — MSTest/MTP proposed.
- **F254** — Characterization tests protect compatibility.
- **F255** — Synthetic player executable supports lifecycle tests.
- **F256** — HTTP client factory enables controlled tests.
- **F257** — Named-pipe integration tests feasible.
- **F258** — Native declaration validation partially automatable.
- **F259** — Localization resource checks automatable.
- **F260** — Measure performance claims.
- **F261** — Long-running soak tests needed.
- **F262** — Risk-based coverage policy.
- **F263** — Interactive desktop acceptance required.
- **F264** — Diagnostic export can reduce troubleshooting.

## Follow-up

Proposed milestone mapping: B2/B11. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
