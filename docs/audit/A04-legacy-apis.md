# A4 — Legacy-exclusive .NET APIs

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

42 legacy C# files reviewed. No detected remoting, CAS, BinaryFormatter or Thread.Abort in scope; not semantic proof. Four generated empty settings classes appear unused. Preserve WinForms DPI/startup and process launch semantics. CefSharp modern counterpart exists; WebView2 earlier deliberately reverted for size/compatibility, so measure.

## Findings

- **F035** — No major Framework-exclusive APIs detected in reviewed legacy scope.
- **F036** — System.Deployment references appear unused.
- **F037** — Four generated settings classes appear unused.
- **F038** — Watchdog selective Native AOT candidate.
- **F039** — Screensaver COM complicates AOT.
- **F040** — Desktop-only screensaver may retire Store activation.
- **F041** — WMF uses conventional WPF MediaElement.
- **F042** — LibVLCSharp modern assets available.
- **F043** — CefSharp has modern .NET package counterpart.
- **F044** — Common.Services dual target needed during migration.
- **F045** — Process launch defaults differ across runtimes.
- **F046** — HWND model already uses long.

## Follow-up

Proposed milestone mapping: B6. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
