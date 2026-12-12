# A7 — P/Invoke, COM and Windows integration

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

NativeMethods.cs 4,192 lines; 116 textual imports, 115 matched declarations, eight DLL families (counts need reconciliation). Existing Explorer layering detection should remain. Correct documented signatures and lifetime handling selectively; use LibraryImport/generated bindings only where appropriate. HWND 32-bit interoperability does not automatically imply x64 failure.

## Findings

- **F076** — Large central native interoperability file.
- **F077** — Multiple native signatures differ from Windows API contracts.
- **F078** — 32-bit HWND conversions not inherently x64 defects.
- **F079** — Preserve layered desktop feature detection.
- **F080** — Explorer hosting depends on undocumented behavior.
- **F081** — SetWindowLongPtr zero return handling incomplete.
- **F082** — Child enumeration may not represent immediate sibling Z-order.
- **F083** — Cross-process DPI compatibility test required.
- **F084** — Windows 7 compatibility remnants.
- **F085** — Windows CE imports remain.
- **F086** — IDesktopWallpaper interface has signature discrepancies.
- **F087** — Store activation COM signatures require correction or retirement.
- **F088** — Screen capture coordinate-space mismatch candidate.
- **F089** — Native acquisition and cleanup inconsistent.
- **F090** — DWM thumbnail HRESULT handling incomplete.
- **F091** — Low-level process APIs need lifecycle analysis.
- **F092** — Selective source-generated interop viable.
- **F093** — Real desktop tests necessary.

## Follow-up

Proposed milestone mapping: B10. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
