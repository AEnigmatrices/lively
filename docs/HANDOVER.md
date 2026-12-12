# Handover — 2026-12-12

Read [AGENTS](../AGENTS.md), [status](STATUS.md), [roadmap](ROADMAP.md), [B1](implementation/B01-engineering-foundation.md) and [audit](audit/README.md). The original Stage A baseline is `bbffe033a85e5b4b6f65e127bd01efef72ffa703`; fetch the current branch ref before editing.

## Completed work

A1–A16 static review and consolidated roadmap; this documentation foundation records the audit and proposed decisions. Check the actual commit to verify completion. No CI or build evidence yet.

## Exact next action

1. Fetch current HEAD and inspect .github/workflows and solution path.
2. Verify current supported GitHub action versions/full SHAs and Windows runner inventory from authoritative sources. Select a compatible pinned baseline SDK; explicitly record historical SDK uncertainty.
3. Prepare a minimal push-triggered Windows x64 baseline workflow with read-only permissions, bounded timeout, environment discovery (vswhere, MSBuild, SDKs, .NET Framework 4.7.2 references), restore/build Release x64, and always-upload diagnostic logs. No installer or release jobs.
4. Commit directly to core-separation with non-forced expected-HEAD update. If workflow authorization fails, report the exact error; do not try to bypass it.
5. Inspect the actual run and job logs. Record commit/run IDs and outcomes. Fix only evidenced baseline obstacles in focused commits.

If Actions is disabled or the connector lacks workflow write access, request only the necessary one-time owner intervention. Do not request local SDK installation. No promise of background agent work.

## Pending decisions

Final branding, installer GUID, versioning, signing, exact dependency versions, Gallery permanent disposition, Native AOT, and exact test framework versions. Do not assume proposed decisions have been implemented.
