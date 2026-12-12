# A13 — Build, CI, publishing and packaging

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

Windows hosted CI feasible in principle; workflow write access and Actions enablement unknown. Use full MSBuild Release x64 historical baseline, explicit SDK, inventory and logs. Distinguish restore, build, publish, assemble, verify and installer. No CI execution.

## Findings

- **F201** — Public repository standard Windows runners available.
- **F202** — Visual Studio runner label consolidation; recheck current inventory.
- **F203** — Full MSBuild preferred for mixed solution.
- **F204** — Inventory actual runner environment.
- **F205** — Baseline commit and tree confirmed.
- **F206** — Push/admin permissions reported.
- **F207** — Workflow-write authorization unverified.
- **F208** — Actions enablement unverified.
- **F209** — Workflow diagnostics retrieval tools available.
- **F210** — Separate historical and modern toolchains.
- **F211** — Preserve original source on first compile attempt.
- **F212** — Separate build scripts from workflows.
- **F213** — Separate compilation and publishing gates.
- **F214** — Explicit distribution assembly preferred.
- **F215** — Inno Setup remains suitable.
- **F216** — Identity/security gates before install.
- **F217** — Pin workflow dependencies and external inputs.
- **F218** — Record build provenance.
- **F219** — Disciplined direct-commit policy.
- **F220** — Hosted CI cannot prove real desktop behavior.

## Follow-up

Proposed milestone mapping: B1/B11. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
