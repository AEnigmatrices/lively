# A5 — NuGet compatibility and dependency health

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

52 direct identities / 59 declarations; exact resolved transitives pending restore. Historical package metadata flagged Magick.NET and unsupported WindowsAppSDK/CefSharp; recheck advisories before release. Retain Newtonsoft.Json initially; audit native gRPC, framework compatibility packages, NPSMLib and x64-specific Magick.

## Findings

- **F047** — 52 package identities inventoried.
- **F048** — Magick.NET baseline version has reported vulnerabilities; recheck advisories.
- **F049** — WindowsAppSDK 1.7 support concern.
- **F050** — CefSharp 141 Chromium support concern.
- **F051** — Grpc.Core in maintenance mode.
- **F052** — Named-pipe transport does not inherently need full native Grpc.Core.
- **F053** — NAudio 3 modern targeting requires sequencing.
- **F054** — Five compatibility package removal candidates.
- **F055** — Retain Newtonsoft.Json contracts.
- **F056** — Evaluate official Windows media-session API instead of NPSMLib.
- **F057** — Evaluate x64-specific Magick.NET package.
- **F058** — Coordinate WinUI package upgrades.
- **F059** — Native dependency security not covered by NuGet alone.
- **F060** — Automated dependency audits needed.

## Follow-up

Proposed milestone mapping: B4–B7. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
