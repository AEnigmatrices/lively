# A3 — Internal dependency graph

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

30 project reference edges, four layers, no cycles. Models and Common affect most downstream projects. Only two legacy browser players need Common.Services. Retain transitional targets until consumers migrate; Windows-specific targets propagate to dependent projects.

## Findings

- **F025** — No project-reference cycles.
- **F026** — Four dependency layers.
- **F027** — Models high reverse dependency impact.
- **F028** — Common high reverse dependency impact.
- **F029** — Watchdog and screensaver independent.
- **F030** — Only two legacy players consume Common.Services.
- **F031** — No legacy gRPC consumers.
- **F032** — Windows TFM propagation requires coordination.
- **F033** — Overlapping direct references may be legitimate.
- **F034** — Compile graph differs from deployment graph.

## Follow-up

Proposed milestone mapping: B5–B7. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
