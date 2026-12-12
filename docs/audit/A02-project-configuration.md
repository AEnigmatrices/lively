# A2 — Project configuration and build targets

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

Core net9.0-windows10.0.18362.0, WinUI net9.0-windows10.0.22621.0; WindowsAppSDK 1.7 with ResourceLoader upgrade concern. Legacy project files have explicit compile items, App.config, AssemblyInfo; preserve DPI, WPF ThemeInfo and output names. Release x64 is intended baseline; full MSBuild needed.

## Findings

- **F017** — Eight solution configurations with differing mappings.
- **F018** — VLC lacks explicit x64 property group; build failure unverified.
- **F019** — Any CPU configuration does not build WinUI.
- **F020** — Mixed compiler settings and nested Directory.Build.props.
- **F021** — Legacy startup/DPI/assembly/settings configuration needs preservation.
- **F022** — Stale WinUI XAML item path.
- **F023** — Shared project and publishing infrastructure require verification.
- **F024** — Runtime executable names differ from project outputs.

## Follow-up

Proposed milestone mapping: B1/B5/B6. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
