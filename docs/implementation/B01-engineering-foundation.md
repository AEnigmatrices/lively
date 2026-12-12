# B1 — Engineering foundation

Documentation established in c6c47241c5c3131194b9913dffb0ebc65deb680f. The first Windows baseline workflow, SDK pin and reusable build script are established. The original solution has compiled successfully; see evidence below.

- [Workflow](../../.github/workflows/ci.yml): push to core-separation for build-relevant paths or manual dispatch; windows-2025; 40-minute bound; contents read; diagnostic artifacts only, seven-day retention.
- [SDK pin](../../global.json): 9.0.321, exact, no prereleases. Microsoft lists this SDK at https://dotnet.microsoft.com/en-us/download/dotnet/9.0. Historical SDK chosen for existing net9/net8 targets; not a production target. No claim upstream used this SDK.
- [Build script](../../eng/scripts/Build-Baseline.ps1): runner inventory, full x64 Visual Studio MSBuild, Release x64 restore then build, nonzero exit fails job. Records text and binary logs with project imports omitted. No packaging, execution of application, or release.
- Official Actions pinned by verified release tag commit: checkout v7.0.1 (3d3c42e5aac5ba805825da76410c181273ba90b1), setup-dotnet v6.1.0 (0f4a354dd5547a28c70b7853dbd95d5b67886e73), upload-artifact v7.0.2 (cf430e030ddbb5b0abf93d22962f4752f3646cd9).

Original application baseline bbffe033a85e5b4b6f65e127bd01efef72ffa703. No source project edits in this change. Workflow authorization, run creation, toolchain suitability, restore, build and dependency inventory must be verified independently. Record actual runs and failures here or in a separate evidence record.

## First workflow execution

- Commit: a1bc88df2de034d745073451f52fb1a26efc5b53
- Workflow registered and active (ID 450974313); push run [48960332958](https://github.com/AEnigmatrices/lively/actions/runs/48960332958) completed with failure and no jobs created. No build attempted. Workflow-write authorization and Actions enablement verified.
- Source review found an invalid runner context in job-level env (GitHub context availability: https://docs.github.com/en/actions/reference/workflows-and-actions/contexts). Exact server validation annotation was not accessible. Corrected by deriving the log path from RUNNER_TEMP in the first shell step and publishing to GITHUB_ENV, with runner.temp used only in upload step inputs. Verify next run.

## First successful baseline

- Source commit: 4c7167070af08b9efc4c12ec917b81f2c412059f.
- [Run 48960467260](https://github.com/AEnigmatrices/lively/actions/runs/48960467260), job 150588258817, completed successfully on 2026-12-12. Runner image windows-2025-vs2026, version 20261207.335.1; runner 2.338.2; Windows build 26100; PowerShell 7.6.10.
- SDK 9.0.321 selected, full Visual Studio x64 MSBuild 18.12.3.55912. Windows SDK 10.0.26100.0, Framework 4.7.2 reference assemblies and CodeSharing props confirmed.
- Restore and build both exit 0. Job log contains 18 output lines for 17 distinct projects (Common.Services built twice, net9.0 and net472). VLC builds to bin/Release rather than bin/x64/Release; earlier candidate x64 compilation blocker not reproduced. Architecture and publishing remain separate checks. No application/project source correction needed.
- [Diagnostics artifact 16611271493](https://github.com/AEnigmatrices/lively/actions/runs/48960467260/artifacts/16611271493), 1,619,649 bytes, SHA-256 reported by GitHub: 543941325488ae036043bae9c0fd28fccecadccedfff4de66a589b1a6c935717. Expires 2026-12-19 10:00:45 UTC. Artifact metadata verified; ZIP contents not independently retrieved.
- Parsed job text: 970 warning-code-bearing lines, 961 distinct after removing timestamps/ANSI sequences. These are log lines, not unique defects or official compiler warning totals. Magick.NET-Q8-AnyCPU 14.9.1: 151 distinct GHSA identifiers (34 low, 97 moderate, 20 high; repeated across projects/targets). No critical NU1904 observed. WMF NU1605 Newtonsoft.Json downgrade 13.0.4 to 13.0.3; 99 distinct MVVMTK0045 lines, 41 CA1416 lines, nullable and async/obsolete warnings. Do not suppress these to obtain green CI. Security remediation required before any release.
- G0/G1/G2 verified for this historical solution configuration. No tests, runtime execution, publish, installer or release. No safe installable output.

## Inventory follow-up

Added Collect-BaselineInventory.ps1 to capture solution-mapped evaluated project properties and per-target resolved package/version and dependency graphs from project.assets.json, with raw absolute source paths/URLs excluded. It runs after successful compilation and uploads diagnostic JSON alongside the existing logs. Verified in the second successful CI run. Missing assets files are recorded, not interpreted as proof of zero dependencies. The next run and inventory coverage have been reviewed; see completion below.

## Completion — 2026-12-12

Second successful [run 48961218259](https://github.com/AEnigmatrices/lively/actions/runs/48961218259) at f345a52e8f4e872a948dc9cea61aa5ad8ca2fcf6, job 150590627769. All steps passed. Downloaded ZIP verified SHA-256 against metadata, parsed full resolved JSON and confirmed 17 projects, 15 assets files, 35 graphs, 157 IDs and 180 version pairs. See [verified inventory](../build/baseline-inventory.md) and [package union](../build/baseline-package-versions.txt). No project fixes needed. B1 complete; B2 next. No full dependency graph committed, no package locks, no release or runtime tests. Exact historical source commit remains bbffe033a85e5b4b6f65e127bd01efef72ffa703.
