# A11 — Configuration and persistent data

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

JSON/filesystem appropriate. Direct writes truncate files; recovery overwrites corrupt settings. Settings mutation outside write lock. Preserve portable content and customization. Secure archive/path boundary validation and staged installs; non-destructive import must copy/rebase paths, not use relocation. DPAPI entropy tied to mutex; do not import tokens.

## Findings

- **F155** — JSON and directories appropriate.
- **F156** — Recovery may overwrite damaged originals.
- **F157** — Direct non-atomic JSON writes.
- **F158** — Settings mutation outside persistence lock.
- **F159** — No independent schema migration framework identified.
- **F160** — Separate content and customization positive.
- **F161** — Portable and external references supported.
- **F162** — Monitor customization uses numerical indices.
- **F163** — Duplicated customization path logic.
- **F164** — Archive extraction containment validation missing in examined helper.
- **F165** — Archive resource limits not detected.
- **F166** — Portable metadata containment not explicit.
- **F167** — Installation not fully staged.
- **F168** — Existing relocation deletes original managed directories.
- **F169** — Saved layouts require path rebasing.
- **F170** — Gallery credentials use DPAPI.
- **F171** — Credential entropy tied to mutex identity.
- **F172** — Credential storage failures suppressed.
- **F173** — Gallery cache custom hash/direct writes.
- **F174** — Non-destructive import feasible.
- **F175** — Storage broadly automatable.

## Follow-up

Proposed milestone mapping: B4/B9. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
