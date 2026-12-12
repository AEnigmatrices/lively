# Agent instructions

Scope: entire repository unless a more specific AGENTS.md applies.

## Start every work session

1. Read [project](docs/PROJECT.md), [status](docs/STATUS.md), [handover](docs/HANDOVER.md) and relevant [decisions](docs/decisions/README.md).
2. Fetch actual `core-separation` HEAD, tree, current files and relevant CI runs. Documentation is not proof of current repository or workflow state.
3. Work on the current milestone in [roadmap](docs/ROADMAP.md). Check applicable findings in [audit register](docs/audit/FINDINGS.md).

## Owner requirements

- Develop directly on `core-separation`; no separate development branches unless the owner changes this instruction.
- Application implementation remains C# and modern .NET. Retain native third-party renderers; no Rust migration. PowerShell/YAML for engineering automation is fine.
- Preserve WPF Core and WinUI 3 frontend and process boundaries. Primary target Windows 11 x64 unpackaged desktop.
- Do not require the owner to install SDKs, compile locally, or debug development tooling. Use GitHub-hosted Windows CI; owner may perform interactive acceptance testing.
- Distinguish accepted requirements from proposed decisions. Do not silently expand scope.

## Changes and verification

- Read current source, avoid overwriting concurrent changes, use focused atomic commits and non-forced branch updates with an expected HEAD where supported.
- Do not rewrite history, change repository security settings, publish releases, or introduce credentials without appropriate authorization.
- Establish historical restore/build evidence before behavioral changes. Never distribute unsupported or unsafe baseline binaries.
- Preserve existing JSON, Protobuf, wallpaper JavaScript and content compatibility; capture characterization tests before changing contracts.
- Add regression tests for defects. Test failures must remain visible; never bypass tests to obtain green CI. Record exact commit, run/job and result. Unexecuted tests are not passing tests.
- Keep dependencies, SDKs and workflow actions pinned as appropriate. Verify external binaries, architecture, licenses and integrity. Do not execute unverified remote scripts.
- Prioritize installation isolation, process ownership, secure extraction and disabled unsafe upstream service paths before user-facing artifacts. Never delete or mutate upstream user data.
- Do not claim performance gains without measurements. Distinguish source observations, hypotheses and reproduced behavior.
- Public repository: never commit tokens, personal data, private diagnostics, signing material or exploit payloads. Use synthetic test fixtures; report upstream security issues responsibly.
- Preserve original license and attribution. Avoid wholesale reformatting or renaming unrelated code.

## Documentation

Update status, handover, relevant ADRs, findings and milestone evidence at meaningful checkpoints. Historical audit files describe the baseline; do not rewrite history to imply later fixes existed at baseline. Record superseding evidence in findings or implementation records. Keep README release status accurate. See [engineering workflow](docs/engineering/workflow.md).

A CI run can continue on GitHub, but an agent must not promise unattended future work or claim to have observed a result it has not fetched.
