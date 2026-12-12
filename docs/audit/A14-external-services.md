# A14 — External services and network dependencies

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

Gallery base address configured HTTP; authenticated request construction uses it. OAuth state/PKCE protections not detected; backend and live TLS behavior unverified. Disable Gallery networking, not merely navigation. Browser wallpapers active content; explicit permissions and origins. Depth inference local, model download needs verification.

## Findings

- **F221** — Local wallpaper functionality does not inherently need backend.
- **F222** — Gallery authenticated requests configured to use HTTP.
- **F223** — Remote token exchange/refresh use same insecure base.
- **F224** — Externally owned OAuth registrations.
- **F225** — Static Google state and missing callback state validation in examined code.
- **F226** — PKCE not detected.
- **F227** — Loopback callback design positive.
- **F228** — Authentication wait lacks timeout/cancellation.
- **F229** — MainViewModel auto-initializes Gallery.
- **F230** — Token refresh and HTTP ownership need improvement.
- **F231** — Gallery download errors inconsistently propagated.
- **F232** — WebView2 local mapping permissive cross-origin access.
- **F233** — Navigation and external URI scheme policy incomplete.
- **F234** — Explicit browser permission handler not detected.
- **F235** — Wallpaper JS can receive potentially sensitive local data.
- **F236** — WebView2 private reflection scaling workaround.
- **F237** — Streaming platforms externally dependent.
- **F238** — Strengthen Shadertoy hostname validation.
- **F239** — Depth inference local.
- **F240** — Privacy policy predates online features.
- **F241** — Gallery optional subsystem opportunity.
- **F242** — Local-first feasible without backend.
- **F243** — Gallery live service/TLS behavior unverified.

## Follow-up

Proposed milestone mapping: B3/B4/B10. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
