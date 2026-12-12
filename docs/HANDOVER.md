# Handover — 2026-12-12

Read [AGENTS](../AGENTS.md), [status](STATUS.md), [roadmap](ROADMAP.md) and [B1](implementation/B01-engineering-foundation.md). Stage A baseline bbffe033a85e5b4b6f65e127bd01efef72ffa703. Documentation checkpoint c6c47241c5c3131194b9913dffb0ebc65deb680f. Fetch actual HEAD before edits.

The initial workflow, SDK pin and baseline script are in this change. Next:
1. Verify the actual branch contains .github/workflows/ci.yml, global.json and eng/scripts/Build-Baseline.ps1.
2. Query push-triggered workflow runs for the workflow commit; inspect job status and logs. If none, check workflow enablement and permission/trigger restrictions. Request only necessary owner intervention, never local development.
3. Record run/job IDs, exact results and actual toolchain inventory. Diagnose restore/build failures using diagnostics; preserve original application behavior. No CI artifacts are intended for installation.
4. Make focused corrective commits directly on core-separation with expected HEAD, no force; verify subsequent runs.

Historical SDK 9.0.321 is selected for baseline only. No performance, native runtime or compatibility claims from compilation alone. Branding, GUID, version, signing, exact modern dependencies and proposed optional features remain pending.
