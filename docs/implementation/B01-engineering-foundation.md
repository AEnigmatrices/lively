# B1 — Engineering foundation

Documentation established in c6c47241c5c3131194b9913dffb0ebc65deb680f. This change adds the first Windows baseline workflow, SDK pin and reusable build script. Execution and outcome remain pending until verified from Actions.

- [Workflow](../../.github/workflows/ci.yml): push to core-separation for build-relevant paths or manual dispatch; windows-2025; 40-minute bound; contents read; diagnostic artifacts only, seven-day retention.
- [SDK pin](../../global.json): 9.0.321, exact, no prereleases. Microsoft lists this SDK at https://dotnet.microsoft.com/en-us/download/dotnet/9.0. Historical SDK chosen for existing net9/net8 targets; not a production target. No claim upstream used this SDK.
- [Build script](../../eng/scripts/Build-Baseline.ps1): runner inventory, full x64 Visual Studio MSBuild, Release x64 restore then build, nonzero exit fails job. Records text and binary logs with project imports omitted. No packaging, execution of application, or release.
- Official Actions pinned by verified release tag commit: checkout v7.0.1 (3d3c42e5aac5ba805825da76410c181273ba90b1), setup-dotnet v6.1.0 (0f4a354dd5547a28c70b7853dbd95d5b67886e73), upload-artifact v7.0.2 (cf430e030ddbb5b0abf93d22962f4752f3646cd9).

Original application baseline bbffe033a85e5b4b6f65e127bd01efef72ffa703. No source project edits in this change. Workflow authorization, run creation, toolchain suitability, restore, build and dependency inventory must be verified independently. Record actual runs and failures here or in a separate evidence record.

## First workflow execution

- Commit: a1bc88df2de034d745073451f52fb1a26efc5b53
- Workflow registered and active (ID 450974313); push run [48960332958](https://github.com/AEnigmatrices/lively/actions/runs/48960332958) completed with failure and no jobs created. No build attempted. Workflow-write authorization and Actions enablement verified.
- Source review found an invalid runner context in job-level env (GitHub context availability: https://docs.github.com/en/actions/reference/workflows-and-actions/contexts). Exact server validation annotation was not accessible. Corrected by deriving the log path from RUNNER_TEMP in the first shell step and publishing to GITHUB_ENV, with runner.temp used only in upload step inputs. Verify next run.
