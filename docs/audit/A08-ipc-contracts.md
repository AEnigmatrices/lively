# A8 — IPC and serialization

Historical static review, 2026-12-12. Baseline: [BASELINE](BASELINE.md).

Five services 37 RPCs, 31 unary and six server-streaming; settings principal message 74 fields. Twenty managed JSON types and nine controls; preserve numerical identifiers and JavaScript callbacks. NamedPipeServer/Channel from GrpcDotNetNamedPipes; no native transport construction detected. Verify removal by restore and tests.

## Findings

- **F094** — Five services expose 37 RPC methods.
- **F095** — Native gRPC transport instantiation not detected in examined code.
- **F096** — Settings full-snapshot updates and 74-field contract.
- **F097** — 20 implicit managed message IDs.
- **F098** — Inconsistent managed IPC encoding.
- **F099** — Unknown message handling differs.
- **F100** — Async commands may overlap.
- **F101** — Screenshot response correlation uses filenames.
- **F102** — mpv short-lived outgoing-only connections.
- **F103** — mpv communication failures may be suppressed.
- **F104** — Watchdog parser failure can terminate listener.
- **F105** — Five principal wallpaper JavaScript callbacks.
- **F106** — Nine runtime wallpaper controls.
- **F107** — Explicit JSON type mapping positive.
- **F108** — Subscription event-loss windows possible.
- **F109** — Client subscription reconnection not explicit.
- **F110** — Named-pipe security defaults unverified.
- **F111** — IPC/serialization highly testable.

## Follow-up

Proposed milestone mapping: B2/B7/B8. Revalidate source and applicable external documentation before changes. No compilation or runtime evidence was collected during Stage A. See [central register](FINDINGS.md).
