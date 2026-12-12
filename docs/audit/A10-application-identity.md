# A10 — Application identity and updater

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

Baseline names, AppId, mutex, pipes, startup and paths match official Lively. Installer can uninstall previous matching installation; never install unchanged fork. Updater points upstream and lacks explicit artifact verification. Separate stable identity and version metadata, disable upstream updater and startup initially. Branding and GUID unassigned.

## Findings

- **F135** — Installer AppId matches upstream.
- **F136** — Installer executes previous matching uninstaller.
- **F137** — Uninstaller can delete upstream data.
- **F138** — Shared startup registry entry.
- **F139** — Shared mutex and IPC names.
- **F140** — Hardcoded upstream temp cache paths.
- **F141** — NLog paths target upstream data.
- **F142** — Screensaver hardcodes upstream and Store identities.
- **F143** — Screensaver registry path extra-brace candidate.
- **F144** — MSIX manifest original Store identity.
- **F145** — Updater targets upstream repositories.
- **F146** — Release discovery assumes first release.
- **F147** — Substring installer asset selection.
- **F148** — No explicit updater artifact integrity verification in examined path.
- **F149** — Downloader lacks explicit HTTP success validation.
- **F150** — Download cancellation can be swallowed.
- **F151** — Inconsistent version declarations.
- **F152** — Centralized identity configuration proposal.
- **F153** — Side-by-side install not simultaneous desktop control.
- **F154** — Identity isolation mandatory before installation.

## Follow-up

Proposed milestone mapping: B3/B4. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
