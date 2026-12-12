# A12 — Error handling and resource management

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

Targeted static audit: hardware sampling delay can be bypassed on errors; audio capture restart and media subscription lifetime; MiDaS per-pixel collection, constant normalization and model replacement; taskbar and shutdown ownership. Keep NLog, improve diagnostics and privacy. No profiling or fault injection performed.

## Findings

- **F176** — Core unobserved task logging disabled.
- **F177** — Exception source context discarded.
- **F178** — Hardware counter failure can bypass sample delay.
- **F179** — Monitoring background loop unawaitable.
- **F180** — Disposed cancellation source may remain referenced.
- **F181** — Repeated GPU counter enumeration/acquisition.
- **F182** — Unselected GPU counters not explicitly disposed.
- **F183** — Audio capture may retain disposed instance.
- **F184** — Audio endpoint callback may restart stopped capture.
- **F185** — Audio device enumerator lacks explicit disposal.
- **F186** — Repeated audio buffer allocations.
- **F187** — Previous media subscriptions not explicitly removed.
- **F188** — Media events raised under lock.
- **F189** — MiDaS per-pixel pixel collection acquisition.
- **F190** — Constant inference output normalization division by zero.
- **F191** — Failed model replacement may invalidate previous state.
- **F192** — Model download retry command restoration commented out.
- **F193** — Background service completion guarantees weak.
- **F194** — Services disposed before IPC server.
- **F195** — Taskbar timer/static event cleanup incomplete.
- **F196** — Updater single-flight coordination absent.
- **F197** — Cross-session log retention unverified.
- **F198** — Diagnostic export includes unsanitized configuration.
- **F199** — Gallery HTTP base address requires review.
- **F200** — Many failure scenarios automatable.

## Follow-up

Proposed milestone mapping: B8/B12. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
