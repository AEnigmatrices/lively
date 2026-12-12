# A6 — Native binaries and external assets

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

Core staging Plugins/Bundle absent; standard UI/WebView2/mpv/Watchdog; optional engines separately. mpv default video/GIF/picture, WebView2 default web. Need exact approved assets and hashes, runtime/VC prerequisites, licenses. On-demand MiDaS model not installer prerequisite. Original bundle provenance open.

## Findings

- **F061** — Distribution assembly is manual.
- **F062** — Four standard plugin directories.
- **F063** — mpv is default media engine.
- **F064** — mpv launch options and IPC compatibility.
- **F065** — WebView2 Evergreen runtime dependency.
- **F066** — CefSharp and LibVLC optional packages.
- **F067** — Native assets arrive through NuGet.
- **F068** — Original wallpaper/theme archive provenance unresolved.
- **F069** — Missing bundle directories tolerated in extraction path.
- **F070** — Lexicographic bundle ordering can skip numeric versions.
- **F071** — MiDaS downloaded on demand.
- **F072** — Model archive digest unpinned.
- **F073** — Three external installer prerequisites.
- **F074** — External integrity and license inventory required.
- **F075** — Separate compilation and assembly.

## Follow-up

Proposed milestone mapping: B4/B11. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
