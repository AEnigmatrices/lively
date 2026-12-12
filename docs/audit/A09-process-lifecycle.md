# A9 — Process lifecycle and concurrency

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

Core semaphore covers some but not all wallpaper mutations. Managed players lack bounded readiness; close then dispose can force termination immediately. Watchdog PID/name ownership and retry issues need priority. Preserve deliberate browser sharing and playback policies. Job Objects selective experiment, not established solution.

## Findings

- **F112** — Wallpaper mutation semaphore coverage incomplete.
- **F113** — Failed desktop attachment may still register wallpaper active.
- **F114** — Duplicate initialization lacks explicit rollback.
- **F115** — Managed player readiness awaits lack timeout.
- **F116** — Close then Dispose may bypass graceful exit.
- **F117** — Watchdog collection unsynchronized.
- **F118** — PID-only ownership reuse concern.
- **F119** — Watchdog terminates UI by executable name.
- **F120** — Failed Watchdog startup may prevent retry.
- **F121** — Watchdog running state not reliably maintained.
- **F122** — Registration after initialization leaves recovery gap.
- **F123** — Evaluate Windows Job Objects selectively.
- **F124** — Preserve four playback algorithms.
- **F125** — Repeated playback commands may cause excess IPC.
- **F126** — Browser suspension native results discarded.
- **F127** — Repeated debugger attachment attempts possible.
- **F128** — Preserve arrangement-dependent browser sharing initially.
- **F129** — ResetWallpaperAsync does not await restoration.
- **F130** — UI process reference lifecycle race candidate.
- **F131** — Screensaver transition guards not atomic.
- **F132** — Screensaver start failure lacks state rollback.
- **F133** — Common process supervision refactor candidate.
- **F134** — Simulated process host enables lifecycle tests.

## Follow-up

Proposed milestone mapping: B3/B8. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
