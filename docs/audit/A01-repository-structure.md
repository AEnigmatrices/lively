# A1 — Repository structure and baseline

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

Mixed modern and legacy solution, manual distribution staging, no engineering automation. 17 projects plus shared source project; native executable inputs absent. Baseline and upstream compared; preserve historical identity and source.

## Findings

- **F001** — Core/UI modern runtime targets require support review.
- **F002** — Six traditional Framework 4.7.2 projects.
- **F003** — No tracked CI workflow.
- **F004** — Distribution inputs not tracked.
- **F005** — No pinned SDK.
- **F006** — No central package management.
- **F007** — Two direct package-version inconsistencies (NLog and Newtonsoft.Json).
- **F008** — UI shared source project.
- **F009** — No dedicated tests.
- **F010** — Installer/runtime configuration discrepancies.
- **F011** — Application and installer version mismatch.
- **F012** — Multiple architecture configurations.
- **F013** — Media assets dominate repository size.
- **F014** — Fork matches upstream baseline at review.
- **F015** — Most projects already SDK-style.
- **F016** — No submodules.

## Follow-up

Proposed milestone mapping: B1. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
